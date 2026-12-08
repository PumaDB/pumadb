using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("ParityHarness"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TclAdapterTests
{
    [TestCase(null), TestCase(false), TestCase(true)]
    public void SchedulePowerSafeOverwriteIsExplicitAndPreservesNativeGeometry(bool? powersafe)
    {
        string fixture = """
            db close
            forcedelete test.db test.db-wal test.db-shm
            if {$::m19_backend eq "native"} {
              sqlite3 db file:test.db?psow=@PSOW@ -uri 1
            } else {
              sqlite3 db test.db
            }
            do_execsql_test setup {
              PRAGMA page_size=1024;
              PRAGMA journal_mode=WAL;
              PRAGMA wal_autocheckpoint=0;
              CREATE TABLE t(x);
            } {wal 0}
            do_test geometry {file size test.db-wal} @BYTES@
            do_execsql_test contents {SELECT count(*) FROM t; PRAGMA integrity_check} {0 ok}
            finish_test
            """.Replace("@PSOW@", powersafe == false ? "0" : "1", StringComparison.Ordinal)
                .Replace("@BYTES@", powersafe == false ? "4224" : "2128", StringComparison.Ordinal);
        foreach (string backend in new[] { "native", "puma" })
        {
            var events = Run(fixture, backend, durability: "Full",
                powerSafeOverwrite: backend == "puma" ? powersafe : null);
            Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(3));
        }
    }

    [Test]
    public void NativeSuperlockSharesManagedLockGeometryAndCannotCheckpointOnClose()
    {
        const string fixture = """
            do_test geometry {
              if {$::m19_backend eq "puma"} {
                m19_native_control_pending_byte 0
              } else {
                sqlite3_test_control_pending_byte 0
              }
            } [expr {$::m19_backend eq "puma" ? 1073741824 : 65536}]
            do_execsql_test setup {
              PRAGMA journal_mode=WAL;
              CREATE TABLE t(v);
              INSERT INTO t VALUES(42);
            } {wal}
            do_test lock {sqlite3demo_superlock unlock test.db} unlock
            do_catchsql_test blocked {SELECT * FROM t} {1 {database is locked}}
            do_test unlock {
              unlock
              list [file exists test.db-wal] [file exists test.db-shm]
            } {1 1}
            do_test recovery-header {
              hexio_read test.db-shm 0 32
            } [string repeat 0 64]
            do_execsql_test recover {SELECT * FROM t; PRAGMA integrity_check} {42 ok}
            finish_test
            """;
        foreach (string mode in new[] { "Normal", "Full" })
        foreach (string backend in new[] { "native", "puma" })
        {
            var events = Run(fixture, backend, sourceFileName: "superlock.test", durability: mode);
            Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(7), backend + "/" + mode);
        }
    }

    [Test]
    public void SpeedCompanionObserverRetainsExactRowsAcrossStatementBoundaries()
    {
        const string fixture = """
            do_test default-scope {set ::m19_speed_public_enabled} @DEFAULT@
            set ::m19_speed_public_enabled @ENABLED@
            set saved $::m19_source
            set ::m19_source [file join [file dirname $saved] eval.test]
            m19_register_fixture_functions db
            set ::m19_source $saved
            set sql {}
            for {set i 0} {$i<256} {incr i} {append sql "SELECT $i; -- separator\n"}
            do_test batch {lindex [db eval $sql] end} 255
            do_execsql_test tricky {
              CREATE TABLE t(x);
              CREATE TABLE audit(x);
              CREATE TRIGGER tr AFTER INSERT ON t BEGIN
                INSERT INTO audit VALUES('SELECT 666;');
                SELECT 666;
              END;
              INSERT INTO t VALUES(1),(2);
              SELECT x FROM audit ORDER BY rowid;
              /* SELECT 999; */ SELECT '; SELECT 888;';
              SELECT 'μ;';
              SELECT test_eval('SELECT 777');
            } [list {SELECT 666;} {SELECT 666;} {; SELECT 888;} {μ;} 777]
            do_test callback {
              set values {}
              db eval {SELECT 10 AS n UNION ALL SELECT 11} row {
                lappend values $row(n) [db eval {SELECT 12}]
              }
              set values
            } {10 12 11 12}
            sqlite3 db2 :memory:
            do_test other {db2 eval {SELECT 4; SELECT 4; SELECT 5}} {4 4 5}
            db2 close
            do_catchsql_test failed {SELECT missing} {1 {no such column: missing}}
            do_test boundaries {
              set batch {SELECT 1; /* SELECT 999; */ SELECT 'SELECT 888;'; CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 666; END; SELECT 2; SELECT 3}
              set values {}
              foreach sql {{SELECT 2;} {SELECT 1;} {SELECT 888;} {SELECT 999;} {SELECT 666;} {SELECT 3} {SELECT 3} {SELECT 404} {SELECT 2;}} {
                lappend values [m19_speed_public_statement proof $sql $batch]
              }
              unset ::m19_speed_public_state(proof)
              set values
            } {1 1 0 0 0 1 1 0 1}
            do_test cleanup {array size ::m19_speed_public_state} 0
            finish_test
            """;
        string[] sources = ["speed1.test", "speed1p.test", "speed2.test", "speed3.test", "speed4.test", "speed4p.test"];
        foreach (string source in sources)
        {
            string script = fixture.Replace("@DEFAULT@", "1", StringComparison.Ordinal);
            var baseline = Run(script.Replace("@ENABLED@", "0", StringComparison.Ordinal), "native", sourceFileName: source);
            var current = Run(script.Replace("@ENABLED@", "1", StringComparison.Ordinal), "native", sourceFileName: source);
            Assert.That(M19OriginalSchedule.Assertions(current), Has.Count.EqualTo(8));
            Assert.That(current.Select(Observation), Is.EqualTo(baseline.Select(Observation)), source);
        }
        string ordinary = fixture.Replace("@DEFAULT@", "0", StringComparison.Ordinal).Replace("@ENABLED@", "0", StringComparison.Ordinal);
        var native = Run(ordinary, "native");
        var managed = Run(ordinary, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("native"), TestCase("puma")]
    public void NumericTestNamesRetainTheirExactTextIdentity(string backend)
    {
        var events = Run("""
            foreach id {1.0 1.00 01 -0.0 9007199254740993} {
              expr {double($id)}
              do_test $id {expr {2}} 2
            }
            finish_test
            """, backend);
        Assert.That(events.All(e => e.GetProperty("id").ValueKind == JsonValueKind.String), Is.True);
        Assert.That(M19OriginalSchedule.Assertions(events).Keys,
            Is.EquivalentTo(new[] { ("1.0", 1), ("1.00", 1), ("01", 1), ("-0.0", 1), ("9007199254740993", 1) }));
    }

    [TestCase("native"), TestCase("puma")]
    public void Utf8TokenizerOptionsSurviveTheRedirectedWorkerPipe(string backend)
    {
        var events = Run("""
            do_test separators {
              sqlite3_fts5_tokenize -subst db [list unicode61 separators \u05d1] abc\u05d1def
            } {abc abc def def}
            do_test tokenchars {
              sqlite3_fts5_tokenize -subst db [list unicode61 tokenchars \u2444] \u2444abc
            } [list \u2444abc \u2444abc]
            finish_test
            """, backend);
        Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(2));
    }

    [TestCase("native"), TestCase("puma")]
    public void CapabilityBodyContinuationsRetainPhysicalSourceLines(string backend)
    {
        var events = Run("""
            ifcapable {tempdb} {
              set unused [list \
                before]
              do_test folded {expr {2}} [list \
                2]
            }
            do_test exact {m19_source_command_offset {xx target yy} target} 3
            do_test ambiguous {m19_source_command_offset {xx target target} target} -1
            do_test absent {m19_source_command_offset {xx target yy} other} -1
            source [file join $::m19_root vendor sqlite source test lock_common.tcl]
            do_multiclient_test tn {
              do_test multi-$tn {expr {2}} 2
            }
            source [file join $::m19_root vendor sqlite source ext fts5 test fts5_common.tcl]
            set ::testprefix {}
            foreach_detail_mode transformed {
              do_multiclient_test tn {
                do_test 1.$tn {expr {[string length {%DETAIL%}] > 0}} 1
                do_test 2.$tn {expr {2}} 2
              }
            }
            ifcapable {tempdb} {
              do_test repeated-true {expr {2}} 2
            } else {
              do_test repeated-true {expr {2}} 2
            }
            ifcapable {!tempdb} {
              do_test repeated-false {expr {2}} 2
            } else {
              do_test repeated-false {expr {2}} 2
            }
            ifcapable {tempdb} {
              foreach i {1 2} {
                do_test continued-loop-$i {list 1 2 3} [list 1 \
                  2 \
                  3]
                do_test after-continued-loop-$i {expr {4}} 4
              }
            }
            finish_test
            """, backend, sourceFileName: "exists.test");
        var assertions = M19OriginalSchedule.Assertions(events);
        Assert.That(assertions, Has.Count.EqualTo(24));
        Assert.That(assertions[("folded", 1)].GetProperty("line").GetInt32(), Is.EqualTo(4));
        foreach (string id in new[] { "multi-1", "multi-2" })
            Assert.That(assertions[(id, 1)].GetProperty("line").GetInt32(), Is.EqualTo(12));
        foreach (string mode in new[] { "full", "col", "none" })
        foreach (string id in new[] { "1.1", "1.2", "2.1", "2.2" })
            Assert.That(assertions[($"transformed-{mode}-{id}", 1)].GetProperty("line").GetInt32(), Is.EqualTo(16));
        Assert.That(assertions[("repeated-true", 1)].GetProperty("line").GetInt32(), Is.EqualTo(23));
        Assert.That(assertions[("repeated-false", 1)].GetProperty("line").GetInt32(), Is.EqualTo(30));
        foreach (int i in new[] { 1, 2 })
        {
            Assert.That(assertions[($"continued-loop-{i}", 1)].GetProperty("line").GetInt32(), Is.EqualTo(34));
            Assert.That(assertions[($"after-continued-loop-{i}", 1)].GetProperty("line").GetInt32(), Is.EqualTo(37));
        }
    }

    [Test]
    public void TclVariableInputPreservesOpaqueNativeValuesAndRestoresTheGrammarGuard()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] vtabJ.test]
            register_tclvar_module db
            do_execsql_test opaque {
              SELECT value FROM tclvar WHERE name='sqlite_fts3_enable_parentheses';
            } 0
            set ::m19_case direct-read
            catch {set ::sqlite_fts3_enable_parentheses}
            finish_test
            """;
        var native = Run(fixture, "native");
        var managed = Run(fixture, "puma", allowUnsupported: true);
        Assert.That(managed.Where(e => e.GetProperty("id").GetString() == "opaque").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("id").GetString() == "opaque").Select(Observation)));
        var unsupported = managed.Where(e => e.GetProperty("kind").GetString() == "unsupported").ToArray();
        Assert.That(unsupported, Has.Length.EqualTo(1));
        Assert.That(unsupported[0].GetProperty("id").GetString(), Is.EqualTo("direct-read"));
        Assert.That(unsupported[0].GetProperty("detail").GetString(),
            Does.Contain("native-linked variable sqlite_fts3_enable_parentheses"));
    }

    [TestCase("native"), TestCase("puma")]
    public void OptionalPrefixRemainsEmptyAndExplicitPrefixStopsExactlyOnce(string backend)
    {
        var full = Run("""
            do_test optional-prefix {set ::m19_until} {}
            do_test ordinary {expr {2}} 2
            finish_test
            """, backend);
        Assert.That(M19OriginalSchedule.Assertions(full), Has.Count.EqualTo(2));
        var prefix = Run("""
            do_test explicit-prefix {set ::m19_until} stop
            do_test stop {expr {2}} 2
            error {The requested source prefix was not honored}
            """, backend, until: "stop");
        Assert.That(M19OriginalSchedule.Assertions(prefix).Keys,
            Is.EquivalentTo(new[] { ("explicit-prefix", 1), ("stop", 1) }));
    }

    [TestCase("native"), TestCase("puma")]
    public void NestedCapabilityHelpersPreserveExactOriginalSourceLines(string backend)
    {
        var events = Run("""
            ifcapable {trigger} {
              do_test direct {expr {1}} 1
              ifcapable {tempdb} {
                do_test nested {expr {2}} 2
              }
              foreach value {a b} {
                do_test loop-$value {expr {3}} 3
                if {$value eq "a"} {
                  do_test branch-$value {expr {4}} 4
                }
                for {set i 0} {$i < 2} {incr i} {
                  do_test for-$value-$i {expr {5}} 5
                }
                set i 0
                while {$i < 2} {
                  do_test while-$value-$i {expr {6}} 6
                  incr i
                }
              }
            }
            finish_test
            """, backend);
        var assertions = M19OriginalSchedule.Assertions(events);
        Assert.That(assertions, Has.Count.EqualTo(13));
        Assert.That(assertions[("direct", 1)].GetProperty("line").GetInt32(), Is.EqualTo(2));
        Assert.That(assertions[("nested", 1)].GetProperty("line").GetInt32(), Is.EqualTo(4));
        Assert.That(assertions[("branch-a", 1)].GetProperty("line").GetInt32(), Is.EqualTo(9));
        foreach (string value in new[] { "a", "b" })
        {
            Assert.That(assertions[($"loop-{value}", 1)].GetProperty("line").GetInt32(), Is.EqualTo(7));
            foreach (int i in new[] { 0, 1 })
            {
                Assert.That(assertions[($"for-{value}-{i}", 1)].GetProperty("line").GetInt32(), Is.EqualTo(12));
                Assert.That(assertions[($"while-{value}-{i}", 1)].GetProperty("line").GetInt32(), Is.EqualTo(16));
            }
        }
    }

    [Test]
    public void TclBusyTimeoutRetainsHexadecimalOctalAndMaximumIntegerValues()
    {
        const string fixture = """
            foreach {value expected} {0x7fffffff 2147483647 010 8 5000 5000 -1 0 0 0} {
              do_test timeout-$value {
                db timeout $value
                db one {PRAGMA busy_timeout}
              } $expected
            }
            finish_test
            """;
        var native = Run(fixture, "native");
        var managed = Run(fixture, "puma");
        Assert.That(M19OriginalSchedule.Assertions(managed), Has.Count.EqualTo(5));
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() == "assertion-end").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() == "assertion-end").Select(Observation)));
    }

    [Test]
    public void SortFaultUtf16BinaryFixtureComparesNativeEndianCodeUnitBytes()
    {
        string fixture = $$"""
            add_test_utf16bin_collate db
            do_execsql_test endian {SELECT char(256) COLLATE utf16bin < char(255)} {{(BitConverter.IsLittleEndian ? 1 : 0)}}
            do_execsql_test prefix {SELECT 'a' COLLATE utf16bin < 'aa'} 1
            do_execsql_test empty {SELECT '' COLLATE utf16bin < 'a'} 1
            do_execsql_test supplementary {SELECT char(128512) COLLATE utf16bin < char(65535)} 1
            do_execsql_test embedded_nul {SELECT 'a'||char(0)||'b' COLLATE utf16bin < 'a'||char(0)||'c'} 1
            do_execsql_test equal {SELECT char(128512) COLLATE utf16bin = char(128512)} 1
            add_test_utf16bin_collate db
            do_execsql_test replaced {SELECT 'x' COLLATE utf16bin = 'x'} 1
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "sortfault.test");
        var managed = Run(fixture, "puma", sourceFileName: "sortfault.test", storageResourceFaults: true);
        Assert.That(managed.Count(e => e.GetProperty("kind").GetString() == "assertion-end"), Is.EqualTo(7));
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() == "assertion-end").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() == "assertion-end").Select(Observation)));
    }

    [Test]
    public void CompiledFaultFixtureRandomStringsPreserveTclBytesAndReopenStream()
    {
        const string fixture = """
            set index 0
            foreach {minimum maximum} {0 0 -1 -2 1 1 2 9 999 1000 1000 1000 400 400 4 2 0 1} {
              foreach reopen {0 1} {
                if {$reopen} {db close; sqlite3 db test.db}
                incr index
                do_test randstr-$index {
                  set before $::m19_randstr_state
                  set expected [m19_randstr $minimum $maximum]
                  set after $::m19_randstr_state
                  set ::m19_randstr_state $before
                  set actual [db one {SELECT randstr($minimum,$maximum)}]
                  set ::m19_randstr_state $after
                  expr {$actual eq $expected}
                } 1
              }
            }
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "savepointfault.test");
        var managed = Run(fixture, "puma", sourceFileName: "savepointfault.test", storageResourceFaults: true);
        Assert.That(managed.Count(e => e.GetProperty("kind").GetString() == "assertion-end"), Is.EqualTo(18));
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() == "assertion-end").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() == "assertion-end").Select(Observation)));
    }

    [Test]
    public void CorruptDiagnosticBytesAreLosslessAndMetadataStillRejectsMalformedUtf8()
    {
        const string fixture="""
            do_test corrupt_diagnostic {
              set value [m19_utf8_counted [binary format H* 61ff80c328f59080]]
              m19_json_lossless_string $value
            } {"a\udcff\udc80\udcc3(\udcf5\udc90\udc80"}
            do_test strict_metadata {
              catch {m19_json_ascii [m19_utf8_counted [binary format H* ff80]]} result
              set result
            } {Invalid UTF-8 in JSON metadata}
            do_test valid_unicode {
              m19_json_lossless_string [m19_utf8_counted [binary format H* c3a9f09f9880c080]]
            } {"\u00e9\ud83d\ude00\u0000"}
            finish_test
            """;
        Assert.That(Run(fixture,"native").Count(e=>e.GetProperty("kind").GetString()=="assertion-end"),Is.EqualTo(3));
    }

    [Test]
    public void Md5FixtureRetainsNativeBytesNullsZeroArgumentsAndEmptyInputs()
    {
        const string fixture = """
            do_execsql_test empty {SELECT md5sum(x) FROM (SELECT 1 AS x WHERE 0)} b0e641c998cc3eae6fa2f8726d98cddd
            do_execsql_test no_arguments {SELECT md5sum()} b0e641c998cc3eae6fa2f8726d98cddd
            do_execsql_test null_argument {SELECT md5sum(NULL)} d41d8cd98f00b204e9800998ecf8427e
            do_execsql_test utf8 {SELECT md5sum('abc')} 900150983cd24fb0d6963f7d28e17f72
            do_test raw_bytes {
              set expected [db one {SELECT md5sum(x'61ff00aa',NULL,42)}]
              expr {$expected eq [db one {SELECT md5sum(x'61ff',42)}]}
            } 1
            do_test grouping {
              db eval {CREATE TABLE t(k,v);INSERT INTO t VALUES(1,'ab'),(2,'x'),(1,'c'),(2,NULL)}
              expr {[db one {SELECT md5sum(v) FROM t WHERE k=1}] eq [md5 abc]}
            } 1
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "trans2.test");
        Assert.That(Run(fixture, "puma", sourceFileName: "trans2.test").Select(Observation),
            Is.EqualTo(native.Select(Observation)));
    }

    [Test]
    public void Sort4HelperFinalizesPartialResultsAndChecksTheLimitSequence()
    {
        const string fixture = """
            db close
            sqlite3_shutdown
            sqlite3_config_pmasz 10
            sqlite3_initialize
            sqlite3 db test.db
            do_execsql_test setup {
              CREATE TABLE t1(a,c1,b);
              WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000)
              INSERT INTO t1 SELECT 1000-x,zeroblob(8),1000-x FROM n;
            } {}
            do_test sort4-2.6 {
              sorter_test_sort4_helper db {SELECT a, c1, b FROM t1 WHERE rowid<=1000 ORDER BY a} 10 {SELECT a FROM t1 WHERE rowid<=1000 ORDER BY a LIMIT 10}
            } {}
            do_execsql_test change {UPDATE t1 SET a=a+2,b=b+2 WHERE a<10} {}
            do_test sort4-2.7 {
              sorter_test_sort4_helper db {SELECT a, c1, b FROM t1 WHERE rowid<=1000 ORDER BY a} 1000 {SELECT a FROM t1 WHERE rowid<=1000 ORDER BY a LIMIT 1000}
            } {}
            do_execsql_test integrity {PRAGMA integrity_check} ok
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "sort4.test");
        var managed = Run(fixture, "puma", sourceFileName: "sort4.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("adapter.test", "sort4-2.2", "SELECT a, c1, b FROM t1 WHERE rowid<=1000 ORDER BY a", 10)]
    [TestCase("sort4.test", "unreviewed", "SELECT a, c1, b FROM t1 WHERE rowid<=1000 ORDER BY a", 10)]
    [TestCase("sort4.test", "sort4-2.2", "DELETE FROM t1", 10)]
    [TestCase("sort4.test", "sort4-2.2", "SELECT a, c1, b FROM t1 WHERE rowid<=1000 ORDER BY a", 100001)]
    public void UnreviewedSort4HelperCallsRemainUnsupported(string source, string id, string sql, int limit)
    {
        var events = Run($"do_test {id} {{catch {{sorter_test_sort4_helper db {{{sql}}} {limit} {{SELECT 1}}}}}} 1;finish_test",
            "puma", allowUnsupported: true, sourceFileName: source);
        Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void SortFixtureKeepsCompleteSqlWithRealMemoryAndThreadLimits()
    {
        const string fixture = """
            db close
            sqlite3_shutdown
            sqlite3_config_pmasz 10
            sqlite3_config singlethread
            sqlite3_initialize
            sorter_test_fakeheap true
            sqlite3_soft_heap_limit 10000
            sqlite3 db test.db
            sqlite3_test_control SQLITE_TESTCTRL_SORTER_MMAP db 1000000
            do_execsql_test setup {PRAGMA threads=3;CREATE TABLE t(a,b);WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) INSERT INTO t SELECT x,printf('%0100d',1000-x) FROM n} 3
            do_execsql_test sorted {SELECT a FROM t ORDER BY b LIMIT 3} {1000 999 998}
            do_test limit {sqlite3_limit db SQLITE_LIMIT_WORKER_THREADS -1} 3
            do_execsql_test integrity {PRAGMA integrity_check} ok
            db close
            sorter_test_fakeheap false
            sqlite3_soft_heap_limit 0
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "sort.test");
        var managed = Run(fixture, "puma", sourceFileName: "sort.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Select(Observation)));
    }

    [TestCase("adapter.test", "sqlite3_config_pmasz 10")]
    [TestCase("sort.test", "sqlite3_config_pmasz 10")]
    [TestCase("sort.test", "db close;sqlite3_shutdown;sqlite3_config_pmasz 9")]
    [TestCase("sort.test", "sqlite3_config singlethread")]
    [TestCase("sort.test", "db close;sqlite3_shutdown;sqlite3_config unknown")]
    [TestCase("sort.test", "sorter_test_fakeheap 7")]
    [TestCase("adapter.test", "sorter_test_fakeheap 1")]
    [TestCase("sort.test", "sqlite3_test_control SQLITE_TESTCTRL_SORTER_MMAP db 123")]
    public void SortPrivateControlsFailClosedOutsideReviewedShapes(string source, string command)
    {
        var events = Run("catch {" + command + "};finish_test", "puma", allowUnsupported: true, sourceFileName: source);
        Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void AttachmentSoftLimitRestoresActualPublicBufferLimit()
    {
        const string fixture = """
            set old [sqlite3_soft_heap_limit 0]
            set disabled [sqlite3_soft_heap_limit 10000]
            set previous [sqlite3_soft_heap_limit $old]
            do_test values {list $disabled $previous} {0 10000}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "attach2.test");
        var managed = Run(fixture, "puma", sourceFileName: "attach2.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Select(Observation)));
    }

    [TestCase("unreviewed.test", "sqlite3_soft_heap_limit 0")]
    [TestCase("attach2.test", "sqlite3_soft_heap_limit -1")]
    [TestCase("attach2.test", "sqlite3_soft_heap_limit 67108865")]
    [TestCase("attach2.test", "do_test unreviewed {catch {sqlite3_soft_heap_limit 0}} 1")]
    public void UnreviewedSoftLimitCallsRemainUnsupported(string source, string command)
    {
        var events = Run("catch {" + command + "};finish_test", "puma", allowUnsupported: true, sourceFileName: source);
        Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void PublicSleepPreservesNegativeAndPositiveDurations()
    {
        const string fixture = """
            do_test misc1-18.1 {set n [sqlite3_sleep 100];expr {$n>=100}} 1
            do_test misc1-18.2 {sqlite3_sleep -100} 0
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "misc1.test");
        Assert.That(Run(fixture, "puma", sourceFileName: "misc1.test").Select(Observation), Is.EqualTo(native.Select(Observation)));
    }

    [TestCase("misc1.test", "sqlite3_sleep 100")]
    [TestCase("unreviewed.test", "atomic_batch_write test.db")]
    [TestCase("misc1.test", "atomic_batch_write other.db")]
    public void UnreviewedSleepAndAtomicGuardsRemainUnsupported(string source, string command)
    {
        Assert.That(Run("catch {" + command + "};finish_test", "puma", allowUnsupported: true, sourceFileName: source)
            .Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void ExtensionEvalRetainsAllStatementsNullsDepthAndDirectOnlyRules()
    {
        const string fixture = """
            load_static_extension db eval
            do_execsql_test all {SELECT eval('SELECT 1,2;SELECT 3 UNION ALL SELECT 4','|')} {1|2|3|4}
            do_execsql_test nulls {SELECT typeof(eval(NULL)),typeof(eval('SELECT 1',NULL)),typeof(eval('SELECT 1 WHERE 0')),typeof(eval('SELECT NULL'))} {null null null text}
            do_execsql_test separator {SELECT quote(eval('SELECT NULL,'''',''x'',NULL,''y''','|'))} {'x||y'}
            do_execsql_test nul-sql {SELECT eval('SELECT 7'||char(0)||';SELECT 8')} 7
            do_execsql_test nul-separator {SELECT eval('SELECT 7,8','|'||char(0)||'ignored')} {7|8}
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES('SELECT eval(x) FROM t')} {}
            do_catchsql_test depth {SELECT eval(x) FROM t} {1 {eval() nested too deep}}
            do_execsql_test recovered {SELECT eval('SELECT 9')} 9
            do_execsql_test view {CREATE VIEW v AS SELECT eval('SELECT 1')} {}
            do_catchsql_test indirect {SELECT * FROM v} {1 {unsafe use of eval()}}
            do_catchsql_test prepare-error {SELECT eval('SELECT missing')} {1 {no such column: missing}}
            do_execsql_test mutation {SELECT typeof(eval('DELETE FROM t;INSERT INTO t VALUES(''done'')'));SELECT x FROM t} {null done}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "misc8.test");
        var managed = Run(fixture, "puma", sourceFileName: "misc8.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void ExtensionEvalRemainsUnsupportedOutsideItsReviewedSource()
    {
        var events = Run("do_test rejected {catch {load_static_extension db eval}} 1;finish_test", "puma", allowUnsupported: true);
        Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "unsupported"), Is.EqualTo(1));
    }

    [Test]
    public void BlobChannelsUseRealReadWriteSeekAndForeignKeyOpenRules()
    {
        const string fixture = """
            db eval {PRAGMA foreign_keys=ON;CREATE TABLE p(a PRIMARY KEY);CREATE TABLE c(a,b REFERENCES p);
                     INSERT INTO p VALUES('hello');INSERT INTO c VALUES(1,'hello')}
            do_test rejected {catch {db incrblob c b 1} msg;set msg} {cannot open foreign key column for writing}
            do_test readonly {
              set channel [db incrblob -readonly c b 1]
              set value [read $channel 2]
              seek $channel -2 end
              lappend value [read $channel]
              close $channel
              set value
            } {he lo}
            db eval {PRAGMA foreign_keys=OFF}
            do_test writable {
              set channel [db incrblob c b 1]
              seek $channel 1 start
              puts -nonewline $channel XY
              seek $channel 0 start
              set value [read $channel]
              close $channel
              set value
            } hXYlo
            do_execsql_test persisted {SELECT b FROM c;PRAGMA integrity_check} {hXYlo ok}
            finish_test
            """;
        var native = Run(fixture, "native");
        Assert.That(Run(fixture, "puma").Select(Observation), Is.EqualTo(native.Select(Observation)));
    }

    [TestCase("adapter.test")]
    [TestCase("fkey8.test")]
    public void PrivateJournalFlagWithoutAnExactReviewRemainsUnsupported(string source)
    {
        var events = Run("do_test unreviewed {catch {uses_stmt_journal invalid}} 1;finish_test",
            "puma", allowUnsupported: true, sourceFileName: source);
        Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "unsupported"), Is.EqualTo(1));
    }

    [Test]
    public void IndexedEchoFixturePreservesRangeInputsAndBackingRowChanges()
    {
        const string fixture = """
            register_echo_module db
            do_execsql_test setup {
              CREATE TABLE t1(a,b,c);CREATE INDEX t1b ON t1(b);
              INSERT INTO t1 VALUES('one',1,1),('two',1,2),('three',1,3),('four',2,1),('five',2,2),('six',2,3),('seven',3,1);
              CREATE VIRTUAL TABLE e1 USING echo(t1);
            }
            set b [expr {2}]
            set c [expr {2}]
            do_execsql_test first {SELECT a FROM e1 WHERE (b,c)=($b,$c)} five
            set c [expr {3}]
            do_execsql_test rebound {SELECT a FROM e1 WHERE (b,c)=($b,$c)} six
            do_execsql_test range {SELECT a FROM e1 WHERE (b,c)>(2,2)} {six seven}
            do_execsql_test between {SELECT a FROM e1 WHERE (b,c) BETWEEN (1,2) AND (2,3)} {two three four five six}
            do_execsql_test membership {SELECT a FROM e1 WHERE (b,c) IN(VALUES(2,2),(1,3)) ORDER BY a} {five three}
            do_execsql_test change {SAVEPOINT s;UPDATE t1 SET a='changed' WHERE b=2 AND c=3;SELECT a FROM e1 WHERE (b,c)=($b,$c)} changed
            do_execsql_test rollback {ROLLBACK TO s;RELEASE s;SELECT a FROM e1 WHERE (b,c)=($b,$c)} six
            do_execsql_test count {SELECT count(*) FROM e1} 7
            do_execsql_test owned {SELECT b FROM e1 ORDER BY b DESC LIMIT 3} {3 2 2}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "rowvaluevtab.test");
        var managed = Run(fixture, "puma", sourceFileName: "rowvaluevtab.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void TclQueryFixtureRunsOriginalCallbacksAndPreservesReboundFilterArguments()
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/rowvalue5.test"));
        int begin = original.IndexOf("proc vtab_command", StringComparison.Ordinal);
        int end = original.IndexOf("register_tcl_module db", StringComparison.Ordinal);
        string fixture = original[begin..end] + """
            rename vtab_command original_vtab_command
            proc vtab_command {method args} {
              if {$method eq "xFilter"} {set ::filter_args [lindex $args 2]}
              return [original_vtab_command $method {*}$args]
            }
            register_tcl_module db
            do_execsql_test setup {CREATE VIRTUAL TABLE x1 USING tcl(vtab_command)}
            set v [expr {7}]
            do_execsql_test first {SELECT expr FROM x1 WHERE a=$v} {{a = 7}}
            do_test argument {set ::filter_args} 7
            set v {O'Reilly}
            do_execsql_test quoted {SELECT expr FROM x1 WHERE a=$v} {{a = 'O''Reilly'}}
            do_test rebound {set ::filter_args} O'Reilly
            set v [expr {1.25}]
            do_execsql_test real {SELECT expr FROM x1 WHERE a=$v} {{a = 1.25}}
            do_execsql_test tuple {SELECT expr FROM x1 WHERE (a,b)<('a','c')} {{a <= 'a'}}
            do_execsql_test residual {SELECT expr FROM x1 WHERE (a,b)<('a','b')} {}
            do_execsql_test unary {SELECT expr FROM x1 WHERE (+a,b)=(SELECT 'a','b')} {{b = 'b'}}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "rowvalue5.test");
        var managed = Run(fixture, "puma", sourceFileName: "rowvalue5.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void TclQueryFixtureRejectsUnmappedIndexHandleOperations()
    {
        const string fixture = """
            proc vtab_command {method args} {
              if {$method eq "xConnect"} {return {CREATE TABLE t(a)}}
              if {$method eq "xBestIndex"} {return [[lindex $args 0] unknown]}
            }
            register_tcl_module db
            do_execsql_test setup {CREATE VIRTUAL TABLE x1 USING tcl(vtab_command)}
            do_test rejected {catch {db eval {SELECT * FROM x1}}} 1
            finish_test
            """;
        var events = Run(fixture, "puma", allowUnsupported: true, sourceFileName: "rowvalue5.test");
        Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "unsupported"), Is.EqualTo(1));
    }

    [Test]
    public void ModernAlterFileFixturePublishesRealSchemaChangesAndRejectsUnreviewedFormats()
    {
        const string fixture = """
            proc set_file_format {newval} {error {unadapted legacy write}}
            proc get_file_format {{fname test.db}} {error {unadapted legacy read}}
            do_execsql_test setup {CREATE TABLE t(a);INSERT INTO t VALUES(1),(2);CREATE VIEW v AS SELECT * FROM t}
            do_test alter2-1.2 {
              sqlite3 dbat test.db
              dbat eval {PRAGMA writable_schema=1;UPDATE sqlite_master SET sql='CREATE TABLE t(a,b DEFAULT 7)' WHERE name='t';PRAGMA writable_schema=0}
              dbat close
              set_file_format 2
              set values {}
              db eval {SELECT * FROM v ORDER BY a} row {lappend values $row(a) $row(b)}
              list $values $row(*) [db changes] [db total_changes] [get_file_format]
            } {{1 7 2 7} {a b} 2 2 4}
            do_test alter2-1.9 {
              sqlite3 dbat test.db
              dbat eval {PRAGMA writable_schema=1;UPDATE sqlite_master SET sql='CREATE TABLE t(a,b DEFAULT 7,c DEFAULT 8)' WHERE name='t';PRAGMA writable_schema=0}
              dbat close
              set_file_format 2
              set calls 0
              db eval {SELECT * FROM v WHERE 0} row {incr calls}
              list $row(*) $calls
            } {{a b c} 0}
            do_test alter2-6.1 {
              db close
              set_file_format 2
              sqlite3 db test.db
              list [get_file_format] [db eval {SELECT * FROM v ORDER BY a}] [db eval {PRAGMA integrity_check}]
            } {4 {1 7 8 2 7 8} ok}
            do_test unknown-format {catch {set_file_format 3}} 1
            do_test unknown-file {catch {get_file_format other.db}} 1
            do_test preserved {list [get_file_format] [db eval {SELECT * FROM v ORDER BY a}]} {4 {1 7 8 2 7 8}}
            finish_test
            """;
        var events = Run(fixture, "puma", allowUnsupported: true, sourceFileName: "alter2.test");
        Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "unsupported"), Is.EqualTo(2));
    }

    [Test]
    public void QpsgAliasesConfigureRealBoundPlanningAndUnknownOptionsFailClosed()
    {
        const string fixture = """
            do_execsql_test setup {CREATE TABLE t(x,y);CREATE INDEX partial ON t(x) WHERE y=45}
            set y [expr 45]
            do_test stable {sqlite3_db_config db QPSG 1} 1
            do_test no-partial {regexp {INDEX partial} [db eval {EXPLAIN QUERY PLAN SELECT * FROM t WHERE y=$y ORDER BY x}]} 0
            do_test adaptive {sqlite3_db_config db ENABLE_QPSG 0} 0
            do_test uses-partial {regexp {INDEX partial} [db eval {EXPLAIN QUERY PLAN SELECT * FROM t WHERE y=$y ORDER BY x}]} 1
            do_test stable-again {sqlite3_db_config db SQLITE_DBCONFIG_ENABLE_QPSG 1} 1
            do_test no-partial-again {regexp {INDEX partial} [db eval {EXPLAIN QUERY PLAN SELECT * FROM t WHERE y=$y ORDER BY x}]} 0
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
        Run("catch {sqlite3_db_config db NOT_A_CONFIG 1};finish_test", "puma",
            expectedTransportError: "Unsupported Tcl db_config: NOT_A_CONFIG");
    }

    [Test]
    public void EmptyStreamMetadataDoesNotInventRowsOrOverwriteCallbackState()
    {
        const string fixture = """
            do_execsql_test setup {CREATE TABLE t(a,b);INSERT INTO t VALUES(1,2),(3,4)}
            do_test empty {
              set calls 0
              db eval {SELECT a,b FROM t WHERE 0} r {incr calls}
              list $r(*) $calls
            } {{a b} 0}
            do_test callback-owner {
              set seen {}
              db eval {SELECT a,b FROM t ORDER BY a} r {
                lappend seen $r(*)
                set r(*) caller
              }
              list $seen $r(*)
            } {{{a b} caller} caller}
            do_test batch {
              set calls 0
              db eval {SELECT a FROM t WHERE 0;SELECT b FROM t WHERE a=1;SELECT a+b AS s FROM t WHERE 0} r {incr calls}
              list $r(*) $calls
            } {s 1}
            do_test no-columns {
              db eval {UPDATE t SET a=a WHERE 0} r {}
              set r(*)
            } {}
            proc boom {args} {error {step failure}}
            db function boom boom
            do_test step-error {
              set calls 0
              set code [catch {db eval {SELECT boom(a) AS x FROM t} r {incr calls}} message]
              list $code $message $r(*) $calls
            } {1 {step failure} x 0}
            do_test prepare-error {
              set r(*) caller
              set code [catch {db eval {SELECT missing FROM t} r {}} message]
              list $code $message $r(*)
            } {1 {no such column: missing} caller}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("types3.test"), TestCase("whereL.test")]
    public void ValueConversionFixtureRetainsOriginalTypesBindingsAndOwnedResults(string source)
    {
        string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] types3.test]
            # Tcl 8.6 may leave format's result without an internal type. The
            # character operation explicitly creates the string representation.
            do_test text-input {set V [format %s abc];string length $V;list [tcl_variable_type V] [db one {SELECT typeof(:V)}]} {string text}
            do_test pure-text-input {set V [m19_copy_string abc];list [tcl_variable_type V] [db one {SELECT typeof(:V)}]} {{} text}
            do_test integer-input {set V [expr {123+1}];list [tcl_variable_type V] [db one {SELECT typeof(:V)}]} {int integer}
            do_test blob-input {set V [binary format H* 00ff];list [tcl_variable_type V] [db one {SELECT typeof(:V)}]} {bytearray blob}
            do_test null-output {set V [db one {SELECT NULL}];tcl_variable_type V} {}
            do_test numeric-null-display {db nullvalue 123;set V [db one {SELECT NULL}];list [tcl_variable_type V] $V} {{} 123}
            do_test unicode-null-display {db nullvalue café;set V [db one {SELECT NULL}];list [tcl_variable_type V] $V} {{} café}
            db nullvalue ""
            do_test setup {sqlite3_create_function db} SQLITE_OK
            do_execsql_test conversions {
              SELECT typeof(add_text_type(7)),add_text_type(7),typeof(add_text_type(1.25)),add_text_type(1.25),
                typeof(add_int_type('01')),add_int_type('01'),typeof(add_real_type('01.25')),add_real_type('01.25'),
                typeof(add_real_type('bad')),add_real_type('bad'),typeof(add_text_type(NULL))
            } {integer 7 real 1.25 text 01 text 01.25 text bad null}
            do_execsql_test schema {CREATE TABLE t(v TEXT PRIMARY KEY);INSERT INTO t VALUES('1'),('1.25')}
            do_execsql_test comparison {SELECT v FROM t WHERE v=add_text_type(1) OR v=add_real_type('1.25') ORDER BY v} {1 1.25}
            do_test replacement {sqlite3_create_function db} SQLITE_OK
            do_execsql_test repeated {SELECT add_int_type('0001'),add_real_type('2.500'),add_text_type(42)} {0001 2.500 42}
            finish_test
            """;
        fixture=fixture.Replace("types3.test",source,StringComparison.Ordinal);
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        Assert.That(managed.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation)));
    }

    [Test]
    public void UnreviewedValueFixtureCallsFailClosed()
    {
        Assert.That(Run("catch {sqlite3_create_function db};finish_test","puma",allowUnsupported:true)
            .Any(e=>e.GetProperty("kind").GetString()=="unsupported"),Is.True);
    }

    [Test]
    public void EvalFixturePreservesFirstCellFinalizationAndConnectionRecursionGuard()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] eval.test]
            m19_register_fixture_functions db
            do_catchsql_test null-sql {SELECT test_eval(NULL)} {1 {sqlite3_prepare_v2() error: not an error}}
            do_execsql_test empty {SELECT test_eval('')} {{}}
            do_execsql_test first {SELECT test_eval('SELECT 7,8 UNION ALL SELECT 9,10;SELECT 11')} 7
            do_execsql_test types {SELECT typeof(test_eval('SELECT 1.5')),hex(test_eval('SELECT x''0001FF'''))} {real 0001FF}
            do_execsql_test setup {CREATE TABLE t(x UNIQUE);INSERT INTO t VALUES(1)}
            do_catchsql_test prepare-error {SELECT test_eval('SELECT missing')} {1 {sqlite3_prepare_v2() error: no such column: missing}}
            do_catchsql_test step-error {SELECT test_eval('INSERT INTO t VALUES(1)')} {1 {sqlite3_prepare_v2() error: UNIQUE constraint failed: t.x}}
            sqlite3_extended_result_codes db true
            do_catchsql_test extended-error {SELECT test_eval('INSERT INTO t VALUES(1)')} {1 {sqlite3_prepare_v2() error: UNIQUE constraint failed: t.x}}
            sqlite3_extended_result_codes db false
            do_catchsql_test nested {SELECT test_eval('SELECT test_eval(''SELECT 9'')')} {1 {sqlite3_prepare_v2() error: nested test_eval()}}
            do_execsql_test recovery {SELECT test_eval('SELECT x FROM t')} 1
            do_execsql_test mutate {SELECT test_eval('INSERT INTO t VALUES(2);INSERT INTO t VALUES(3)')} {{}}
            do_execsql_test state {SELECT * FROM t ORDER BY x} {1 2}
            sqlite3 db2 :memory:
            do_test other {db2 eval {SELECT test_eval('SELECT 11')}} 11
            db2 close
            db close
            sqlite3 db test.db
            do_execsql_test reopen {SELECT test_eval('SELECT count(*) FROM t')} 2
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void CoveringScanFixtureRetainsGlobalAndConnectionLocalControls()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] coveridxscan.test]
            do_execsql_test setup {CREATE TABLE t(a,b);INSERT INTO t VALUES(3,1),(1,2),(2,3);CREATE INDEX ta ON t(a)}
            do_execsql_test initial {SELECT a FROM t} {1 2 3}
            do_test local-off {optimization_control db cover-idx-scan 0} 32
            db cache flush
            do_execsql_test local-order {SELECT a FROM t} {3 1 2}
            do_test none-off {optimization_control db none off} 0
            db cache flush
            do_execsql_test restored {SELECT a FROM t} {1 2 3}
            db close
            set shutdown [sqlite3_shutdown]
            set configured [sqlite3_config_cis 0]
            sqlite3 db test.db
            do_test configured-off {list $shutdown $configured} {SQLITE_OK SQLITE_OK}
            do_execsql_test reopened {SELECT a FROM t} {3 1 2}
            do_test all-on {optimization_control db all on} 0
            db cache flush
            do_execsql_test global-wins {SELECT a FROM t} {3 1 2}
            do_execsql_test explicit-order {SELECT a FROM t ORDER BY a} {1 2 3}
            do_execsql_test bounded {SELECT a FROM t WHERE a>1} {2 3}
            sqlite3 db2 test.db
            do_test other {db2 eval {SELECT a FROM t}} {3 1 2}
            db2 close
            db close
            set shutdown [sqlite3_shutdown]
            set configured [sqlite3_config_cis 1]
            sqlite3 db test.db
            do_test configured-on {list $shutdown $configured} {SQLITE_OK SQLITE_OK}
            do_execsql_test reenabled {SELECT a FROM t} {1 2 3}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("unreviewed.test", "sqlite3_config_cis 0", true)]
    [TestCase("coveridxscan.test", "sqlite3_config_cis 0", false)]
    [TestCase("coveridxscan.test", "sqlite3_config_cis yes", true)]
    [TestCase("unreviewed.test", "load_static_extension db wholenumber", false)]
    [TestCase("index6.test", "load_static_extension db wholenumber series", false)]
    [TestCase("index7.test", "load_static_extension db unknown", false)]
    [TestCase("unreviewed.test", "test_sqlite3_log", true)]
    [TestCase("autoindex1.test", "test_sqlite3_log {lappend ::log}", false)]
    [TestCase("autoindex1.test", "test_sqlite3_log {lappend ::other}", true)]
    [TestCase("autoindex1.test", "test_sqlite3_log {lappend ::log}", true)]
    public void UnreviewedCoveringAndWholeNumberFixtureCallsFailClosed(string file, string command, bool close)
    {
        string fixture = "set ::m19_source [file join [file dirname $::m19_source] " + file + "]\n" +
            (close ? "db close\n" : "") + "catch {" + command + "};finish_test";
        Assert.That(Run(fixture, "puma", allowUnsupported: true)
            .Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void BoundedTextFixturePreservesNativeConversionCapsAndNuls()
    {
        const string fixture = """
            sqlite3_create_function db
            do_execsql_test unicode {SELECT hex8('日本語'),hex16('日本語')} {e697a5e69cace8aa9e 00e5002c009e}
            do_execsql_test nul {SELECT hex8(char(97,0,98)),hex16(char(97,0,98))} {61 0061}
            set long [string repeat x 120]
            do_execsql_test caps {SELECT length(hex8($long)),length(hex16($long))} {196 384}
            finish_test
            """;
        var native = Run(fixture,"native",sourceFileName:"misc6.test");
        var managed = Run(fixture,"puma",sourceFileName:"misc6.test");
        Assert.That(managed.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation)));
    }

    [TestCase("sqlite3_create_function db")]
    [TestCase("sqlite_bind missing 1 {} static-nbytes")]
    public void TextFixtureHelpersRejectUnreviewedSources(string helper)
        => Assert.That(Run("catch {"+helper+"};finish_test","puma",allowUnsupported:true)
            .Any(e=>e.GetProperty("kind").GetString()=="unsupported"),Is.True);

    [Test]
    public void WholeNumberFixtureRetainsNativeBoundsCoercionsAndRowids()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] index6.test]
            load_static_extension db wholenumber
            do_execsql_test setup {CREATE VIRTUAL TABLE nums USING wholenumber}
            do_execsql_test bounds {SELECT rowid,value FROM nums WHERE value>=2 AND value<5} {2 2 3 3 4 4}
            do_execsql_test reverse {SELECT value FROM nums WHERE value>2 AND value<=5 ORDER BY value DESC} {5 4 3}
            do_execsql_test upper {SELECT value FROM nums WHERE value<=3 ORDER BY value} {1 2 3}
            do_execsql_test reset {SELECT value FROM nums WHERE value<=3 ORDER BY value} {1 2 3}
            do_execsql_test limit {SELECT value FROM nums LIMIT 3 OFFSET 2} {3 4 5}
            do_execsql_test uint-end {SELECT value FROM nums WHERE value>=4294967294} {4294967294 4294967295}
            do_execsql_test lower-real {SELECT value FROM nums WHERE value>=2.9 AND value<=4.9} {2 3 4}
            do_execsql_test lower-text {SELECT value FROM nums WHERE value>='2x' AND value<=4} {2 3 4}
            do_execsql_test lower-null {SELECT value FROM nums WHERE value>=NULL AND value<=3} {1 2 3}
            # The upstream debugging module deliberately retains these odd
            # out-of-range fallbacks. LIMIT keeps their original behavior bounded.
            do_execsql_test upper-null {SELECT value FROM nums WHERE value<=NULL LIMIT 2} {1 2}
            do_execsql_test over-uint {SELECT value FROM nums WHERE value>4294967295 LIMIT 2} {1 2}
            do_execsql_test below-start {SELECT value FROM nums WHERE value>=3 AND value<2 LIMIT 2} {3 4}
            do_execsql_test rowid {SELECT rowid,value FROM nums WHERE rowid>=2 AND rowid<=3} {2 2 3 3}
            do_execsql_test duplicated {SELECT value FROM nums WHERE value>=2 AND value>=3 AND value<=4} {3 4}
            do_execsql_test inputs {CREATE TABLE t(x);INSERT INTO t VALUES(2),(4)}
            do_execsql_test correlated {SELECT x,value FROM t CROSS JOIN nums WHERE value>=x AND value<=x+1 ORDER BY x,value} {2 2 2 3 4 4 4 5}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void WindowCallbackFixtureRetainsPartitionStateTextNullAndFinishContracts()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] window5.test]
            set ::finished 0
            proc ws {ctx val} {lappend ctx $val;return $ctx}
            proc wi {ctx val} {return [lrange $ctx 1 end]}
            proc wv {ctx} {return [join $ctx /]}
            proc wf {ctx} {incr ::finished;return [join $ctx /]}
            sqlite3_create_window_function db w ws wf wv wi
            do_execsql_test setup {CREATE TABLE t(p,x);INSERT INTO t VALUES(1,1),(1,NULL),(1,3),(2,4)}
            do_execsql_test partition {
              SELECT w(x) OVER(PARTITION BY p ORDER BY rowid ROWS 1 PRECEDING) FROM t
            } {1 1/ /3 4}
            do_test finishes {set ::finished} 2
            do_execsql_test aggregate {SELECT w(x) FROM t WHERE p=1} {1//3}
            do_execsql_test empty {SELECT w(x) FROM t WHERE 0} {{}}
            do_test more-finishes {set ::finished} 4
            do_execsql_test terminated {SELECT w(char(65,0,66)) OVER()} A
            do_execsql_test text-result {SELECT typeof(w(7) OVER())} text
            test_create_sumint db
            do_execsql_test empty-sum {SELECT sumint(x) FROM t WHERE 0} 0
            do_catchsql_test null-sum {SELECT sumint(x) FROM t} {1 {invalid argument}}
            do_execsql_test inverse-sum {
              SELECT sumint(x) OVER(ORDER BY rowid ROWS 1 PRECEDING) FROM t WHERE x IS NOT NULL
            } {1 4 7}
            test_override_sum db
            do_catchsql_test aggregate-only {SELECT sum(x) OVER() FROM t} {1 {sum() may not be used as a window function}}
            do_execsql_test replacement {SELECT sum(x) FROM t WHERE x IS NOT NULL} 8
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("step")]
    [TestCase("value")]
    [TestCase("inverse")]
    [TestCase("final")]
    public void WindowCallbackFixturePropagatesErrorsAndRecovers(string phase)
    {
        string fixture = $$$"""
            set ::m19_source [file join [file dirname $::m19_source] window5.test]
            proc ws {ctx val} {lappend ctx $val;return $ctx}
            proc wi {ctx val} {return [lrange $ctx 1 end]}
            proc wv {ctx} {return [join $ctx /]}
            proc wf {ctx} {return [join $ctx /]}
            proc failure {args} {error {callback failure}}
            set callbacks {ws wf wv wi}
            set at [dict get {step 0 final 1 value 2 inverse 3} {{{phase}}}]
            lset callbacks $at failure
            sqlite3_create_window_function db w {*}$callbacks
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)}
            do_catchsql_test error {
              SELECT w(x) OVER(ORDER BY rowid ROWS 1 PRECEDING) FROM t
            } {{{(phase == "final" ? "{0 {1 1/2 2/3}}" : "{1 {callback failure}}")}}}
            sqlite3_create_window_function db w ws wf wv wi
            do_execsql_test recovery {SELECT w(x) FROM t} {1/2/3}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("sqlite3_create_window_function db w ws wf wv wi")]
    [TestCase("test_create_sumint db")]
    [TestCase("test_override_sum db")]
    public void UnreviewedWindowHelpersRemainUnsupported(string command)
    {
        string fixture = "catch {" + command + "};finish_test";
        Assert.That(Run(fixture, "puma", allowUnsupported: true)
            .Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [TestCase("ROWS 1 PRECEDING", "", "w(x) OVER win", false)]
    [TestCase("RANGE 1 PRECEDING", "", "w(x) OVER win", false)]
    [TestCase("GROUPS 1 PRECEDING", "", "w(x) OVER win", false)]
    [TestCase("ROWS 1 PRECEDING", "ORDER BY x DESC", "w(x) OVER win", false)]
    [TestCase("ROWS 1 PRECEDING", "LIMIT 2", "w(x) OVER win", true)]
    [TestCase("ROWS 1 PRECEDING", "", "w(x) OVER win,w(x) OVER win", false)]
    [TestCase("RANGE 1 PRECEDING", "", "w(x) OVER win,w(x) OVER win", false)]
    [TestCase("GROUPS 1 PRECEDING", "", "w(x) OVER win,w(x) OVER win", false)]
    public void WindowCallbackErrorsRetainRowsAndLimitConsumption(string frame, string tail, string projection, bool limited)
    {
        string fixture = $$$"""
            set ::m19_source [file join [file dirname $::m19_source] window5.test]
            set ::finished 0
            proc ws {ctx val} {lappend ctx $val;return $ctx}
            proc wi {ctx val} {error {inverse failure}}
            proc wv {ctx} {return [join $ctx /]}
            proc wf {ctx} {incr ::finished;return [join $ctx /]}
            sqlite3_create_window_function db w ws wf wv wi
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3),(4)}
            do_catchsql_test rows {
              SELECT {{{projection}}} FROM t WINDOW win AS(ORDER BY x {{{frame}}}) {{{tail}}}
            } {{{(limited ? "{0 {1 1/2}}" : "{1 {inverse failure}}")}}}
            do_test cleanup {expr {$::finished>0}} 1
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("ROWS 1 PRECEDING")]
    [TestCase("RANGE 1 PRECEDING")]
    [TestCase("GROUPS 1 PRECEDING")]
    public void CompatibleWindowCallbacksRetainNativePhaseOrder(string frame)
    {
        string fixture = $$"""
            set ::m19_source [file join [file dirname $::m19_source] window5.test]
            set ::calls {}
            proc ws {name ctx val} {lappend ::calls $name-s$val;lappend ctx $val;return $ctx}
            proc wi {name ctx val} {lappend ::calls $name-i$val;return [lrange $ctx 1 end]}
            proc wv {name ctx} {lappend ::calls $name-v;return [join $ctx /]}
            proc wf {name ctx} {lappend ::calls $name-f;return [join $ctx /]}
            sqlite3_create_window_function db one {ws one} {wf one} {wv one} {wi one}
            sqlite3_create_window_function db two {ws two} {wf two} {wv two} {wi two}
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)}
            do_execsql_test rows {
              SELECT one(x) OVER win,two(x) OVER win FROM t
              WINDOW win AS(ORDER BY x {{frame}})
            } {1 1 1/2 1/2 2/3 2/3}
            do_test callbacks {set ::calls} {two-s1 one-s1 two-v one-v two-s2 one-s2 two-v one-v two-i1 one-i1 two-s3 one-s3 two-v one-v two-f one-f}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("RANGE 1 PRECEDING")]
    [TestCase("GROUPS 1 PRECEDING")]
    public void WindowValueCallbacksRunOncePerPeerGroup(string frame)
    {
        string fixture = $$"""
            set ::m19_source [file join [file dirname $::m19_source] window5.test]
            set ::values 0
            proc ws {ctx val} {return 0}
            proc wi {ctx val} {return 0}
            proc wv {ctx} {incr ::values}
            proc wf {ctx} {return 0}
            sqlite3_create_window_function db w ws wf wv wi
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(1),(1),(2),(2),(3)}
            do_execsql_test rows {SELECT w(x) OVER(ORDER BY x {{frame}}) FROM t} {1 1 2 2 3}
            do_test values {set ::values} 3
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void RawBtreeFixtureReadsOverflowPayloadsAndReleasesItsWriter()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] types.test]
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(NULL),(127),(128),(zeroblob(500000))}
            set root [db one {SELECT rootpage FROM sqlite_schema WHERE name='t'}]
            set bt [btree_open test.db 10]
            btree_begin_transaction $bt
            set c [btree_cursor $bt $root 0]
            do_test first {btree_first $c} 0
            do_test sizes {
              set result [list [btree_payload_size $c]]
              while {![btree_next $c]} {lappend result [btree_payload_size $c]}
              set result
            } {2 3 4 500004}
            btree_close_cursor $c
            btree_close $bt
            do_execsql_test next-writer {INSERT INTO t VALUES(999);SELECT count(*) FROM t} 5
            do_execsql_test emptied {DELETE FROM t}
            set bt [btree_open test.db 10]
            btree_begin_transaction $bt
            set c [btree_cursor $bt $root 0]
            do_test empty {btree_first $c} 1
            btree_close_cursor $c
            btree_close $bt
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("unreviewed.test", "btree_open test.db 10")]
    [TestCase("types.test", "btree_open test.db 99")]
    [TestCase("types.test", "btree_cursor unknown 2 1")]
    public void UnreviewedRawBtreeCallsFailClosed(string source, string command)
    {
        string fixture = "set ::m19_source [file join [file dirname $::m19_source] " + source + "]\n" +
            "catch {" + command + "};finish_test";
        Assert.That(Run(fixture, "puma", allowUnsupported: true).Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void RawBtreeFixtureRejectsPathsOutsideItsOwnedRoot()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] types.test]
            do_test boundary {catch {btree_open ../outside.db 10} message;set message} {/M19 transport:.*B-tree path escapes the owned fixture/}
            finish_test
            """;
        Run(fixture, "puma", expectedTransportError: "B-tree path escapes the owned fixture");
    }

    [Test]
    public void LiteralExecPrintfPreservesBatchResultsNullsAndErrors()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] laststmtchanges.test]
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)}
            do_test batch {sqlite3_exec_printf db {UPDATE t SET x=x+10;SELECT x,NULL AS n FROM t ORDER BY x;SELECT 'tail' AS other} {}} {0 {x n 11 NULL 12 NULL tail}}
            do_test empty {sqlite3_exec_printf db {SELECT x FROM t WHERE 0} {}} {0 {}}
            do_test error {sqlite3_exec_printf db {INSERT INTO t VALUES(30);SELECT * FROM absent} {}} {1 {no such table: absent}}
            do_execsql_test preserved {SELECT x FROM t ORDER BY x} {11 12 30}
            do_test null-setting {db nullvalue} {}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void EmptyRekeyPreludeRetainsTheUnencryptedDatabase()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] types.test]
            db eval {CREATE TABLE t(x);INSERT INTO t VALUES(7)}
            sqlite3_rekey [sqlite3_connection_pointer db] {}
            do_execsql_test retained {SELECT x FROM t} 7
            db close
            sqlite3 db test.db
            do_execsql_test reopened {SELECT x FROM t} 7
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("types.test", "sqlite3_rekey db secret")]
    [TestCase("unreviewed.test", "sqlite3_rekey db {}")]
    [TestCase("laststmtchanges.test", "sqlite3_exec_printf db {SELECT '%s'} {}")]
    [TestCase("unreviewed.test", "sqlite3_exec_printf db {SELECT 1} {}")]
    public void UnreviewedRekeyAndPrintfCallsFailClosed(string source, string command)
    {
        string fixture = "set ::m19_source [file join [file dirname $::m19_source] " + source + "]\n" +
            "catch {" + command + "};finish_test";
        Assert.That(Run(fixture, "puma", allowUnsupported: true).Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void UriOpenPreservesEscapingModesAndLiteralFilenames()
    {
        const string fixture = """
            sqlite3 uri {file:space%20name.db?mode=rwc&cache=private} -uri 1
            do_test create {uri eval {CREATE TABLE t(x);INSERT INTO t VALUES(7);SELECT * FROM t}} 7
            uri close
            sqlite3 uri {file:space%20name.db?mode=ro&cache=private} -uri true
            do_test reopen {uri eval {SELECT x FROM t}} 7
            uri close
            sqlite3 mem {file:memory-name?mode=memory} -uri 1
            do_test memory {mem eval {CREATE TABLE t(x);INSERT INTO t VALUES(9);SELECT * FROM t}} 9
            mem close
            sqlite3 literal {file:literal.db} -uri 0
            do_test literal {literal eval {CREATE TABLE t(x);INSERT INTO t VALUES(11);SELECT * FROM t}} 11
            literal close
            finish_test
            """;
        Assert.That(Run(fixture,"puma").Select(Observation),Is.EqualTo(Run(fixture,"native").Select(Observation)));
    }

    [TestCase("file:", false), TestCase("file:", true)]
    [TestCase("file://", false), TestCase("file://", true)]
    [TestCase("file://localhost", false), TestCase("file://localhost", true)]
    public void AbsoluteUriOpenKeepsTheOwnedDriveAndFilename(string prefix, bool raw)
    {
        string fixture = $$"""
            db close
            sqlite3_shutdown
            if {$::m19_backend eq "native"} {sqlite3_config_uri 1}
            set filename [file join [pwd] uri-owned.db]
            set path $filename
            if {$::tcl_platform(platform) eq "windows"} {set path /$path}
            set uri {{prefix}}$path
            do_test owned-open {
              if { {{(raw ? 1 : 0)}} } {
                set handle [sqlite3_open $uri]
                set message [sqlite3_errmsg $handle]
                sqlite3_close $handle
                if {$message ne "not an error"} {error $message}
              } else {
                # tclsqlite.c's default Tcl_TranslateFileName collapses URI
                # authority slashes. Send the original URI to both APIs.
                set options {-uri 1}
                if {$::m19_backend eq "native"} {lappend options -translatefilename 0}
                sqlite3 opened $uri {*}$options
                opened eval {CREATE TABLE t(x);INSERT INTO t VALUES(9)}
                opened close
              }
              file exists $filename
            } 1
            finish_test
            """;
        foreach (string backend in new[] { "native", "puma" }) Run(fixture, backend, sourceFileName: "uri.test");
    }

    [TestCase("file:%2e%2e/outside.db?mode=rwc")]
    [TestCase("file:/tmp/outside.db?mode=rwc")]
    public void RawUriOpenChecksDecodedFixtureOwnership(string filename)
    {
        string fixture = "do_test boundary {catch {sqlite3_open {" + filename + "}} message;set message} " +
            "{/M19 transport:.*Raw open path escapes the owned fixture/};finish_test";
        Run(fixture, "puma", expectedTransportError: "Raw open path escapes the owned fixture", sourceFileName: "uri.test");
    }

    [TestCase("file:%2e%2e/outside.db?mode=rwc")]
    [TestCase("file:/tmp/outside.db?mode=rwc")]
    public void UriOpenChecksDecodedFixtureOwnership(string filename)
    {
        string fixture = "do_test boundary {catch {sqlite3 escaped {" + filename + "} -uri 1} message;set message} " +
            "{/M19 transport:.*Database path escapes the owned fixture/};finish_test";
        Run(fixture,"puma",expectedTransportError:"Database path escapes the owned fixture");
    }

    [Test]
    public void ColumnAffinityFixtureObservesSchemaMetadataInsteadOfRuntimeTypes()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] returning1.test]
            do_catchsql_test before {SELECT affinity(1)} {1 {no such function: affinity}}
            sqlite3_test_control SQLITE_TESTCTRL_INTERNAL_FUNCTIONS db
            do_execsql_test setup {CREATE TABLE t(a INTEGER,b REAL,c TEXT,d BLOB,e NUMERIC);INSERT INTO t VALUES('text',NULL,7,8,'text')}
            do_execsql_test metadata {SELECT affinity(a),affinity(b),affinity(c),affinity(d),affinity(e) FROM t} {integer real text blob numeric}
            do_execsql_test returning {UPDATE t SET b=5 RETURNING b,affinity(b)} {5.0 real}
            do_execsql_test derived {WITH c AS (SELECT b FROM t) SELECT affinity(b) FROM c} real
            reset_db
            do_catchsql_test reset {SELECT affinity(1)} {1 {no such function: affinity}}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void ClosedEngineLifecyclePreservesDatabaseStateAcrossReinitialization()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] triggerE.test]
            do_execsql_test setup {CREATE TABLE t(a);INSERT INTO t VALUES(7)}
            db close
            do_test shutdown {sqlite3_shutdown} SQLITE_OK
            sqlite3_config_lookaside 0 0
            do_test initialize {sqlite3_initialize} SQLITE_OK
            sqlite3 db test.db
            do_execsql_test reopen {SELECT a FROM t} 7
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("triggerE.test", "sqlite3_config_lookaside 64 10", true)]
    [TestCase("unreviewed.test", "sqlite3_config_lookaside 0 0", true)]
    [TestCase("triggerE.test", "sqlite3_shutdown", false)]
    [TestCase("unreviewed.test", "sqlite3_initialize", true)]
    public void UnreviewedLifecycleAndAllocatorSettingsRemainUnsupported(string file, string command, bool close)
    {
        string fixture = "set ::m19_source [file join [file dirname $::m19_source] " + file + "]\n" +
            (close ? "db close\n" : "") + "catch {" + command + "};finish_test";
        Assert.That(Run(fixture, "puma", allowUnsupported: true).Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void ReviewedWhereLookasideDisableKeepsTheReopenedConnectionAndSql()
    {
        const string fixture = """
            db eval {CREATE TABLE t(a);INSERT INTO t VALUES(7)}
            do_test where8-5.1 {
              db close
              sqlite3 db test.db
              sqlite3_db_config_lookaside db 0 0 0
              db eval {SELECT a FROM t}
            } 7
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "where8.test");
        var managed = Run(fixture, "puma", sourceFileName: "where8.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("where8.test", "unreviewed", "db 0 0 0", 1)]
    [TestCase("unreviewed.test", "where8-5.1", "db 0 0 0", 1)]
    [TestCase("where8.test", "where8-5.1", "db 0 64 10", 1)]
    [TestCase("where8.test", "where8-5.1", "missing 0 0 0", 1)]
    [TestCase("where8.test", "where8-5.1", "db 0 0 0", 2)]
    public void OtherLookasideCallsRemainUnsupported(string source, string id, string arguments, int occurrence)
    {
        string fixture = "set ::m19_case " + id + "\nset ::m19_occurrences(" + id + ") " + occurrence +
            "\ncatch {sqlite3_db_config_lookaside " + arguments + "}\nfinish_test\n";
        Assert.That(Run(fixture, "puma", allowUnsupported: true, sourceFileName: source)
            .Any(e => e.GetProperty("kind").GetString() == "unsupported"), Is.True);
    }

    [Test]
    public void CountAggregateFixtureRetainsOverloadsNullsAndStepAndFinishErrors()
    {
        const string fixture = """
            do_test registration {sqlite3_create_aggregate db} SQLITE_OK
            do_execsql_test empty {CREATE TABLE t(x);SELECT x_count(),x_count(x),legacy_count() FROM t} {0 0 0}
            do_execsql_test nonempty {INSERT INTO t VALUES(NULL),(1),(2);SELECT x_count(),x_count(x),legacy_count() FROM t} {3 2 3}
            do_catchsql_test step40 {SELECT x_count(40)} {1 {value of 40 handed to x_count}}
            do_catchsql_test step41 {SELECT x_count(41)} {1 abc}
            do_catchsql_test finish42 {
              WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<42) SELECT x_count() FROM n
            } {1 {x_count totals to 42}}
            do_catchsql_test window {SELECT x_count(x) OVER() FROM t} {1 {x_count() may not be used as a window function}}
            do_execsql_test recover {SELECT x_count(x) FROM t} {2}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Select(Observation), Is.EqualTo(native.Select(Observation)));
    }

    [TestCase("with6.test"), TestCase("eqp.test")]
    public void DisabledOrderInferenceRetainsTwoRealSortsAndTheOriginalRows(string source)
    {
        string fixture = "set ::m19_source [file join [file dirname $::m19_source] " + source + "]\n" + """
            optimization_control db order-by-subquery off
            do_execsql_test setup {CREATE TABLE t(a);INSERT INTO t VALUES(3),(1),(2)}
            do_test work {
              set ::sqlite_sort_count 0
              set rows [db eval {WITH c AS MATERIALIZED(SELECT a FROM t ORDER BY a) SELECT a FROM c ORDER BY a}]
              list $rows $::sqlite_sort_count
            } {{1 2 3} 2}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [TestCase("with6.test", "order-by-subquery", "on")]
    [TestCase("with6.test", "all", "off")]
    [TestCase("unreviewed.test", "order-by-subquery", "off")]
    [TestCase("eqp.test", "order-by-subquery", "on")]
    [TestCase("eqp.test", "all", "off")]
    [TestCase("selectD.test", "query-flattener", "on")]
    [TestCase("windowpushd.test", "unknown-option", "off")]
    public void UnreviewedOptimizerControlsRemainUnsupported(string file, string optimization, string enabled)
    {
        string fixture = "set ::m19_source [file join [file dirname $::m19_source] " + file + "]\n" +
            "catch {optimization_control db " + optimization + " " + enabled + "};finish_test";
        var events = Run(fixture, "puma", allowUnsupported: true);
        Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "unsupported" &&
            e.GetProperty("detail").GetString()!.Contains("optimization-control")), Is.True);
    }

    [Test]
    public void SupportedOptimizerPermutationsChangeRealPlansAndReplaceTheMask()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] join2.test]
            do_execsql_test setup {CREATE TABLE t(a INTEGER PRIMARY KEY);CREATE TABLE u(b INTEGER UNIQUE);INSERT INTO t VALUES(1),(2);INSERT INTO u VALUES(1)}
            do_test omitted {regexp {SEARCH u} [db eval {EXPLAIN QUERY PLAN SELECT a FROM t LEFT JOIN u ON b=a}]} 0
            optimization_control db all 0
            db cache flush
            do_test retained {regexp {SEARCH u} [db eval {EXPLAIN QUERY PLAN SELECT a FROM t LEFT JOIN u ON b=a}]} 1
            do_execsql_test rows {SELECT a FROM t LEFT JOIN u ON b=a ORDER BY a} {1 2}
            optimization_control db all 1
            db cache flush
            do_test restored {regexp {SEARCH u} [db eval {EXPLAIN QUERY PLAN SELECT a FROM t LEFT JOIN u ON b=a}]} 0
            set ::m19_source [file join [file dirname $::m19_source] selectB.test]
            optimization_control db query-flattener on
            db cache flush
            do_test single-on {regexp {SEARCH u} [db eval {EXPLAIN QUERY PLAN SELECT a FROM (SELECT a FROM t) LEFT JOIN u ON b=a}]} 1
            do_execsql_test same-rows {SELECT a FROM (SELECT a FROM t) LEFT JOIN u ON b=a ORDER BY a} {1 2}
            optimization_control db all 1
            db cache flush
            do_test all-on {regexp {SEARCH u} [db eval {EXPLAIN QUERY PLAN SELECT a FROM (SELECT a FROM t) LEFT JOIN u ON b=a}]} 0
            finish_test
            """;
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        Assert.That(managed.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation)));
    }

    [Test]
    public void JoinOrderControlChangesActualSortingAndRestoresIt()
    {
        const string fixture = """
            do_execsql_test setup {CREATE TABLE t(a INTEGER PRIMARY KEY,b TEXT UNIQUE,c CHAR(100));INSERT INTO t(a,b) VALUES(1,'one'),(4,'four')}
            proc ordered_join {} {
              set rows [db eval {SELECT x.a||'/'||y.a FROM t x,t y ORDER BY x.a,y.b DESC}]
              concat $rows [db status sort]
            }
            do_test enabled {ordered_join} {1/1 1/4 4/1 4/4 0}
            do_test disable {optimization_control db order-by-idx-join 0} 64
            db cache flush
            do_test sorting {ordered_join} {1/1 1/4 4/1 4/4 1}
            do_test restore {optimization_control db all 1} 0
            db cache flush
            do_test enabled-again {ordered_join} {1/1 1/4 4/1 4/4 0}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "orderby1.test");
        var managed = Run(fixture, "puma", sourceFileName: "orderby1.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void OptimizerMaskReplacesStateAndStaysWithItsConnection()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] selectD.test]
            do_execsql_test setup {CREATE TABLE t(a,b);INSERT INTO t VALUES(3,4),(1,5),(2,6);CREATE INDEX ta ON t(a)}
            do_test disable {optimization_control db cover-idx-scan 0} 32
            do_execsql_test rowid-order {SELECT a FROM t WHERE length(a)>0} {3 1 2}
            sqlite3 db2 test.db
            do_test other-connection {db2 eval {SELECT a FROM t WHERE length(a)>0}} {1 2 3}
            do_test replace-mask {optimization_control db query-flattener,push-down off} 4097
            db cache flush
            do_execsql_test index-order {SELECT a FROM t WHERE length(a)>0} {1 2 3}
            do_test reenable {optimization_control db all on} 0
            db cache flush
            do_execsql_test default-order {SELECT a FROM t WHERE length(a)>0} {1 2 3}
            db2 close
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void SeriesFixtureRetainsHiddenInputsSignedBoundsAndCorrelatedRows()
    {
        const string fixture="""
            set ::m19_source [file join [file dirname $::m19_source] with2.test]
            load_static_extension db series
            do_execsql_test series-1 {SELECT rowid,value,start,stop,step FROM generate_series(2,6,2)} {2 2 2 6 2 4 4 2 6 2 6 6 2 6 2}
            do_execsql_test series-2 {SELECT value FROM generate_series(6,1,-2)} {6 4 2}
            do_execsql_test series-3 {SELECT value FROM generate_series(6,1,-2) ORDER BY value} {2 4 6}
            do_execsql_test series-4 {SELECT value FROM generate_series(1,3,0) ORDER BY value DESC} {}
            do_execsql_test series-5 {SELECT value FROM generate_series(NULL,5)} {}
            do_execsql_test series-6 {SELECT value FROM generate_series(5,1)} {}
            do_execsql_test series-7 {SELECT value FROM generate_series(9223372036854775806,9223372036854775807)} {9223372036854775806 9223372036854775807}
            do_execsql_test series-8 {SELECT value FROM generate_series(-9223372036854775807,-9223372036854775808,-1)} {-9223372036854775807 -9223372036854775808}
            do_execsql_test series-9 {CREATE TABLE t(x);INSERT INTO t VALUES(2),(4);SELECT x,value FROM t,generate_series(x,x+1) ORDER BY x,value} {2 2 2 3 4 4 4 5}
            do_execsql_test series-10 {SELECT x,value FROM t,generate_series(1) WHERE stop=x AND value>1 ORDER BY x,value} {2 2 4 2 4 3 4 4}
            do_execsql_test series-11 {CREATE TABLE u(y,z);INSERT INTO u VALUES(2,20);SELECT x,value,z FROM generate_series(1),t LEFT JOIN u ON y=x WHERE stop=x AND value>1 ORDER BY x,value} {2 2 20 4 2 {} 4 3 {} 4 4 {}}
            do_execsql_test series-12 {SELECT x,value,z FROM generate_series(1) INNER JOIN t ON stop=x LEFT JOIN u ON y=x WHERE value>1 AND z IS NULL ORDER BY x,value} {4 2 {} 4 3 {} 4 4 {}}
            do_execsql_test series-13 {SELECT x,value,z FROM generate_series(1),t LEFT JOIN u ON y=x WHERE stop=x AND value>1 AND z=20 ORDER BY x,value} {2 2 20}
            do_execsql_test series-14 {SELECT x,value,z FROM generate_series(1),t LEFT JOIN u ON y=x WHERE stop=x AND value>1 ORDER BY x,value LIMIT 2 OFFSET 1} {4 2 {} 4 3 {}}
            finish_test
            """;
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        Assert.That(managed.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation)));
    }

    [Test]
    public void ReviewedTransferCounterInspectionNeverFabricatesAManagedCounter()
    {
        const string fixture="""
            set ::m19_source [file join [file dirname $::m19_source] with2.test]
            dict set ::m19_exclusions with2-5.2 1
            dict set ::m19_execute_exclusions with2-5.2 1
            dict set ::m19_body_errors with2-5.2 1 {can't read "::sqlite3_xferopt_count": native transfer counter is unavailable in PumaDB}
            do_execsql_test setup {CREATE TABLE t1(a,b);CREATE TABLE t2(a,b);INSERT INTO t2 VALUES(1,2)}
            proc do_xfer_test {tn bXfer sql} {
              set ::sqlite3_xferopt_count 0
              uplevel [list do_test $tn [subst -nocommands {
                set dres [db eval {$sql}]
                list [set ::sqlite3_xferopt_count] [set dres]
              }] [list $bXfer {}]]
            }
            do_xfer_test with2-5.2 1 {INSERT INTO t1 SELECT * FROM t2}
            do_execsql_test rows {SELECT * FROM t1} {1 2}
            do_execsql_test counters {SELECT changes(),total_changes(),last_insert_rowid()} {1 2 1}
            finish_test
            """;
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        Assert.That(managed.Single(e=>e.GetProperty("kind").GetString()=="assertion-end" && e.GetProperty("id").GetString()=="with2-5.2")
            .GetProperty("status").GetString(),Is.EqualTo("excluded"));
        Assert.That(managed.Where(e=>e.GetProperty("id").GetString() is "rows" or "counters").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("id").GetString() is "rows" or "counters").Select(Observation)));
    }

    [TestCase("set ::sqlite3_xferopt_count")]
    [TestCase("set ::sqlite3_xferopt_count 0")]
    [TestCase("proc do_xfer_test {} {set ::sqlite3_xferopt_count 1};do_xfer_test")]
    public void UnreviewedTransferCounterOperationsRemainUnsupported(string operation)
    {
        string fixture="set ::m19_source [file join [file dirname $::m19_source] with2.test]\ncatch {"+operation+"};finish_test";
        var events=Run(fixture,"puma",allowUnsupported:true);
        Assert.That(events.Any(e=>e.GetProperty("kind").GetString()=="unsupported" &&
            e.GetProperty("detail").GetString()!.Contains("native-linked variable sqlite3_xferopt_count")),Is.True);
    }

    [TestCase("select2.test", "select2-3.2d")]
    [TestCase("intpkey.test", "intpkey-3.2")]
    [TestCase("rowid.test", "rowid-4.5")]
    public void ReviewedSearchCounterRunsTheSqlAndRejectsTheCounterRead(string source, string id)
    {
        string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] select2.test]
            dict set ::m19_exclusions select2-3.2d 1
            dict set ::m19_execute_exclusions select2-3.2d 1
            dict set ::m19_body_errors select2-3.2d 1 {can't read "sqlite_search_count": native search counter is unavailable in PumaDB}
            do_execsql_test setup {CREATE TABLE tbl2(f1,f2,f3);INSERT INTO tbl2 VALUES(1,2,3),(500,1000,1500),(501,1002,1503);CREATE INDEX idx1 ON tbl2(f2)}
            do_test select2-3.2d {
              set sqlite_search_count 0
              execsql {SELECT * FROM tbl2 WHERE 1000=f2}
              set sqlite_search_count
            } 3
            do_execsql_test after {SELECT * FROM tbl2 WHERE f2=1000} {500 1000 1500}
            finish_test
            """;
        fixture = fixture.Replace("select2.test", source, StringComparison.Ordinal).Replace("select2-3.2d", id, StringComparison.Ordinal);
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Single(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == id).GetProperty("status").GetString(), Is.EqualTo("excluded"));
        Assert.That(managed.Where(e => e.GetProperty("id").GetString() == id &&
            e.GetProperty("kind").GetString()!.StartsWith("sql-", StringComparison.Ordinal)).Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("id").GetString() == id &&
                e.GetProperty("kind").GetString()!.StartsWith("sql-", StringComparison.Ordinal)).Select(Observation)));
        Assert.That(managed.Where(e => e.GetProperty("id").GetString() == "after").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("id").GetString() == "after").Select(Observation)));
    }

    [Test]
    public void MinMaxCounterResetRetainsItsSqlWithoutInventingACounterRead()
    {
        const string fixture = """
            set ::m19_source [file join [file dirname $::m19_source] minmax2.test]
            do_execsql_test setup {CREATE TABLE t(x);INSERT INTO t VALUES(3),(1),(2)}
            do_test minmax2-1.1 {set sqlite_search_count 0;execsql {SELECT min(x) FROM t}} 1
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Where(e => e.GetProperty("id").GetString() == "minmax2-1.1").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("id").GetString() == "minmax2-1.1").Select(Observation)));
    }

    [TestCase("unreviewed.test", "select2-3.2d", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("select2.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("select2.test", "select2-3.2d", 2, true, "set ::sqlite_search_count 0")]
    [TestCase("select2.test", "select2-3.2d", 1, false, "set ::sqlite_search_count 0")]
    [TestCase("select2.test", "select2-3.2d", 1, true, "set ::sqlite_search_count 1")]
    [TestCase("select2.test", "unreviewed", 1, true, "set ::sqlite_search_count")]
    [TestCase("intpkey.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("rowid.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("rowid.test", "rowid-4.5", 2, true, "set ::sqlite_search_count 0")]
    [TestCase("rowid.test", "rowid-4.5", 1, false, "set ::sqlite_search_count 0")]
    [TestCase("rowid.test", "rowid-4.5", 1, true, "set ::sqlite_search_count 1")]
    [TestCase("intpkey.test", "intpkey-3.2", 2, true, "set ::sqlite_search_count 0")]
    [TestCase("intpkey.test", "intpkey-3.2", 1, false, "set ::sqlite_search_count 0")]
    [TestCase("intpkey.test", "intpkey-3.2", 1, true, "set ::sqlite_search_count 1")]
    [TestCase("minmax2.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("minmax2.test", "minmax2-1.1", 2, true, "set ::sqlite_search_count 0")]
    [TestCase("minmax2.test", "minmax2-1.1", 1, true, "set ::sqlite_search_count 1")]
    [TestCase("minmax2.test", "minmax2-1.1", 1, true, "set ::sqlite_search_count")]
    [TestCase("where.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("whereD.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    [TestCase("where8.test", "unreviewed", 1, true, "set ::sqlite_search_count 0")]
    public void UnreviewedSearchCounterOperationsFailClosed(string source, string id, int occurrence, bool executes, string operation)
    {
        string reviewed = source == "intpkey.test" ? "intpkey-3.2" : source == "rowid.test" ? "rowid-4.5" : "select2-3.2d";
        string fixture = $$"""
            set ::m19_source [file join [file dirname $::m19_source] {{source}}]
            dict set ::m19_exclusions {{reviewed}} 1
            {{(executes ? "dict set ::m19_execute_exclusions " + reviewed + " 1" : "")}}
            set ::m19_case {{id}}
            set ::m19_occurrences({{id}}) {{occurrence}}
            catch { {{operation}} }
            finish_test
            """;
        Assert.That(Run(fixture, "puma", allowUnsupported: true).Any(e =>
            e.GetProperty("kind").GetString() == "unsupported" &&
            e.GetProperty("detail").GetString()!.Contains("native-linked variable sqlite_search_count")), Is.True);
    }

    [Test]
    public void BufferedEvalObservesEachRowBeforeTheNextNestedMutation()
    {
        const string fixture = """
            proc addrow {n} {db eval {INSERT INTO t VALUES($n,$n*$n)};return [db last_insert_rowid]}
            db function addrow addrow
            do_execsql_test original {
              CREATE TABLE t(id INTEGER PRIMARY KEY,x);
              INSERT INTO t VALUES(1234,5);
              SELECT id,x,addrow(id+1000),'|' FROM t LIMIT 3;
              SELECT last_insert_rowid();
            } {1234 5 2234 | 2234 4990756 3234 | 3234 10458756 4234 | 4234}
            finish_test
            """;
        var native = Run(fixture, "native"); var managed = Run(fixture, "puma");
        Assert.That(managed.Select(Observation), Is.EqualTo(native.Select(Observation)));
        Assert.That(managed.Count(e => e.GetProperty("kind").GetString() == "typed-row" && e.GetProperty("id").GetString() == "original"), Is.EqualTo(4));
    }

    [Test]
    public void OriginalRowidCollisionLoopUsesRealEntropyRestorationAndInsertFailures()
    {
        var lines = File.ReadAllLines(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/rowid.test"));
        string fixture = string.Join('\n', lines[697..733]) + "\nfinish_test\n";
        var native = Run(fixture, "native", sourceFileName: "rowid.test");
        var managed = Run(fixture, "puma", sourceFileName: "rowid.test");
        foreach (var events in new[] { native, managed })
        {
            var assertions = events.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
            Assert.That(assertions.Length, Is.EqualTo(102));
            Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
            var last = events.Single(e => e.GetProperty("kind").GetString() == "observation" && e.GetProperty("id").GetString() == "rowid-12.4");
            using var detail = JsonDocument.Parse(last.GetProperty("detail").GetString()!);
            Assert.That(detail.RootElement.GetProperty("value").GetString(), Is.EqualTo("1 {database or disk is full}"));
        }
    }

    [TestCase("unreviewed.test", "rowid-12.2", "save_prng_state")]
    [TestCase("rowid.test", "rowid-12.1", "save_prng_state")]
    [TestCase("rowid.test", "rowid-12.3.100", "restore_prng_state")]
    [TestCase("rowid.test", "rowid-12.3.0", "restore_prng_state")]
    public void UnreviewedRowidEntropyControlsFailClosed(string source, string id, string command)
    {
        string fixture = "set ::m19_case " + id + "\ncatch {" + command + "};finish_test";
        Assert.That(Run(fixture, "puma", sourceFileName: source, allowUnsupported: true).Any(e =>
            e.GetProperty("kind").GetString() == "unsupported" &&
            e.GetProperty("detail").GetString()!.Contains("outside reviewed rowid collision fixture", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public void FailedRegistrationChangesRetainOwnersUntilDeletionCanBeRetried()
    {
        const string fixture="""
            proc first_value {args} {return 41}
            proc ascending {a b} {string compare $a $b}
            proc descending {a b} {string compare $b $a}
            db function value first_value
            db collate custom ascending
            do_execsql_test adapter-1 {
              CREATE TABLE t(x);INSERT INTO t VALUES('b'),('a');
            }
            do_test adapter-2 {
              set s [sqlite3_prepare_v2 db {SELECT x FROM t} -1]
              sqlite3_step $s
            } {SQLITE_ROW}
            do_test adapter-3 {sqlite_delete_function db value} {SQLITE_BUSY}
            do_test adapter-4 {
              list [catch {db function value first_value} message] $message
            } {1 {unable to delete/modify user-function due to active statements}}
            do_test adapter-5 {sqlite_delete_collation db custom} {SQLITE_BUSY}
            do_test adapter-6 {
              list [catch {db collate custom descending} message] $message
            } {1 {unable to delete/modify collation sequence due to active statements}}
            do_test adapter-7 {sqlite3_finalize $s} {SQLITE_OK}
            do_execsql_test adapter-8 {SELECT value(),x FROM t ORDER BY x COLLATE custom} {41 a 41 b}
            do_test adapter-9 {sqlite_delete_function db value} {SQLITE_OK}
            do_test adapter-10 {sqlite_delete_collation db custom} {SQLITE_OK}
            do_catchsql_test adapter-11 {SELECT value()} {1 {no such function: value}}
            do_catchsql_test adapter-12 {SELECT x FROM t ORDER BY x COLLATE custom} {1 {no such collation sequence: custom}}
            finish_test
            """;
        var native=Run(fixture,"native");
        Assert.That(Run(fixture,"puma").Select(Observation),Is.EqualTo(native.Select(Observation)));
    }

    [Test]
    public void ExcludedOpcodeBodyPreservesSqlAndItsReviewedInspectionError()
    {
        const string fixture="""
            do_execsql_test adapter-setup {CREATE TABLE t(a INTEGER PRIMARY KEY,b,c);CREATE INDEX tc ON t(b,c);INSERT INTO t VALUES(1,'a',2)}
            dict set ::m19_exclusions adapter-plan 1
            dict set ::m19_execute_exclusions adapter-plan 1
            dict set ::m19_body_errors adapter-plan 1 {can't read "A(NotExists)": no such element in array}
            do_test adapter-plan {
              catch {array unset A}
              db eval {EXPLAIN UPDATE t SET c=3 WHERE b='a'} {incr A($opcode)}
              set A(NotExists)
            } 1
            do_execsql_test adapter-counters {SELECT changes(),total_changes(),last_insert_rowid()} {0 1 1}
            do_execsql_test adapter-rows {SELECT * FROM t} {1 a 2}
            finish_test
            """;
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        Assert.That(managed.Single(e=>e.GetProperty("kind").GetString()=="assertion-end" && e.GetProperty("id").GetString()=="adapter-plan")
            .GetProperty("status").GetString(),Is.EqualTo("excluded"));
        Assert.That(managed.Single(e=>e.GetProperty("kind").GetString()=="adaptation" && e.GetProperty("id").GetString()=="adapter-plan")
            .GetProperty("detail").GetString(),Is.EqualTo("Reviewed excluded body error: can't read \"A(NotExists)\": no such element in array"));
        Assert.That(managed.Where(e=>e.GetProperty("id").GetString() is "adapter-counters" or "adapter-rows").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("id").GetString() is "adapter-counters" or "adapter-rows").Select(Observation)));
    }

    [Test]
    public void RepeatedPlanExclusionsPreserveBodyAndDoNotExcludeOtherOccurrences()
    {
        const string fixture="""
            dict set ::m19_exclusions adapter-plan {1 3}
            dict set ::m19_execute_exclusions adapter-plan {1 3}
            do_test adapter-plan {
              db eval {CREATE TABLE t(x);INSERT INTO t VALUES(1)}
              set result [db one {SELECT count(*) FROM t}]
            } 1
            do_execsql_test adapter-plan {SELECT x FROM t} 1
            do_test adapter-plan {
              db eval {INSERT INTO t VALUES(2)}
              db one {SELECT count(*) FROM t}
            } 2
            do_execsql_test adapter-rows {SELECT x FROM t ORDER BY x} {1 2}
            do_execsql_test adapter-counters {SELECT changes(),total_changes(),last_insert_rowid()} {1 2 2}
            finish_test
            """;
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        var endings=managed.Where(e=>e.GetProperty("kind").GetString()=="assertion-end" && e.GetProperty("id").GetString()=="adapter-plan");
        Assert.That(endings.Select(e=>e.GetProperty("status").GetString()),Is.EqualTo(new[]{"excluded","passed","excluded"}));
        var sqlKinds=new[]{"sql-start","typed-row","sql-end"};
        Assert.That(managed.Where(e=>sqlKinds.Contains(e.GetProperty("kind").GetString())).Select(Observation),
            Is.EqualTo(native.Where(e=>sqlKinds.Contains(e.GetProperty("kind").GetString())).Select(Observation)));
    }

    [Test]
    public void ExactPlanTextExclusionPreservesRealExplainSideEffects()
    {
        const string fixture="""
            do_execsql_test adapter-1 {CREATE TABLE t(x);INSERT INTO t VALUES(1),(2)}
            dict set ::m19_exclusions adapter-plan 1
            do_eqp_test adapter-plan {INSERT INTO t VALUES(3),(4),(5)} {
              QUERY PLAN
              `--SCAN 3-ROW VALUES CLAUSE
            }
            do_execsql_test adapter-2 {SELECT changes(),total_changes(),last_insert_rowid()} {0 2 2}
            do_execsql_test adapter-3 {SELECT x FROM t ORDER BY x} {1 2}
            finish_test
            """;
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        Assert.That(native.Single(e=>e.GetProperty("kind").GetString()=="assertion-end" && e.GetProperty("id").GetString()=="adapter-plan").GetProperty("status").GetString(),Is.EqualTo("passed"));
        Assert.That(managed.Single(e=>e.GetProperty("kind").GetString()=="assertion-end" && e.GetProperty("id").GetString()=="adapter-plan").GetProperty("status").GetString(),Is.EqualTo("excluded"));
        Assert.That(managed.Count(e=>e.GetProperty("id").GetString()=="adapter-plan" && e.GetProperty("kind").GetString()=="sql-start"),Is.EqualTo(1));
        Assert.That(managed.Where(e=>e.GetProperty("id").GetString() is "adapter-2" or "adapter-3").Select(Observation),
            Is.EqualTo(native.Where(e=>e.GetProperty("id").GetString() is "adapter-2" or "adapter-3").Select(Observation)));
    }

    [Test]
    public void ExecHelperPreservesBytesCallbackTextErrorsAndMutationCounters()
    {
        const string fixture="""
            do_test adapter-1 {
              sqlite3_exec db {SELECT 1 AS x,2.5 AS y,NULL AS n,x'6162' AS b UNION ALL SELECT 2,3.5,NULL,x'6364'}
            } {0 {x y n b 1 2.5 NULL ab 2 3.5 NULL cd}}
            do_test adapter-2 {
              sqlite3_exec db {SELECT 3.0 AS first;SELECT 4 AS second}
            } {0 {first 3.0 4}}
            do_test adapter-3 {
              sqlite3_exec db {CREATE TABLE t("%81%82%83");INSERT INTO t VALUES(6);ALTER TABLE t RENAME COLUMN "%81%82%83" TO x;SELECT x FROM t}
            } {0 {x 6}}
            do_test adapter-4 {
              sqlite3_exec db {INSERT INTO t VALUES(7);SELECT absent FROM t;INSERT INTO t VALUES(8)}
            } {1 {no such column: absent}}
            do_execsql_test adapter-5 {SELECT x FROM t ORDER BY x} {6 7}
            do_test adapter-6 {sqlite3_exec db {SELECT 5 AS x;%00SELECT 99}} {0 {x 5}}
            finish_test
            """;
        var native=Run(fixture,"native");
        var managed=Run(fixture,"puma");
        Assert.That(native.Count(e=>e.GetProperty("kind").GetString()=="typed-row" && e.GetProperty("id").GetString()!.StartsWith("adapter-",StringComparison.Ordinal)),Is.EqualTo(8));
        Assert.That(managed.Select(Observation),Is.EqualTo(native.Select(Observation)),"Every original golden, typed row, SQL byte identity and connection counter must match");
    }

    [Test]
    public void UnsupportedExecEscapesCannotSilentlyQualify()
    {
        var events=Run("catch {sqlite3_exec db {SELECT %zz}};finish_test","puma",allowUnsupported:true);
        Assert.That(events.Count(e=>e.GetProperty("kind").GetString()=="unsupported"),Is.EqualTo(1));
        Assert.That(events.Any(e=>e.GetProperty("kind").GetString()=="sql-start" && e.GetProperty("detail").GetString()!.Contains("%zz",StringComparison.Ordinal)),Is.False);
    }

    [Test]
    public void ExplicitPrepareByteExtentRetainsTerminalNulInTail()
    {
        const string fixture = """
            foreach api {sqlite3_prepare sqlite3_prepare_v2 sqlite3_prepare_v3} {
              foreach extent {-1 18 19} {
                do_test $api-$extent {
                  set sql {SELECT 1; SELECT 2}
                  set args [list db $sql $extent]
                  if {$api eq "sqlite3_prepare_v3"} {lappend args 0}
                  set s [$api {*}$args tail]
                  binary scan [encoding convertto utf-8 $tail] H* bytes
                  set expected 2053454c4543542032
                  if {$extent==19 && $api ne "sqlite3_prepare"} {append expected 00}
                  if {$bytes ne $expected} {error "Tail bytes $bytes; expected $expected"}
                  list [sqlite3_step $s] [sqlite3_column_int $s 0] [sqlite3_finalize $s]
                } {SQLITE_ROW 1 SQLITE_OK}
              }
            }
            finish_test
            """;
        Assert.That(Run(fixture,"puma").Select(Observation), Is.EqualTo(Run(fixture,"native").Select(Observation)));
    }

    [Test]
    public void PrepareV3PreservesFlagsTailAndConnectionLocalErrorCodeMode()
    {
        const string fixture="""
            do_test adapter-1 {
              set s [sqlite3_prepare_v3 db {SELECT 7;SELECT 8} -1 3 tail]
              set result [list $tail [sqlite3_step $s] [sqlite3_column_int $s 0] [sqlite3_step $s]]
              lappend result [sqlite3_finalize $s]
            } {{SELECT 8} SQLITE_ROW 7 SQLITE_DONE SQLITE_OK}
            proc mysort {a b} {string compare $a $b}
            db collate mysort mysort
            do_execsql_test adapter-2 {
              CREATE TABLE t(a PRIMARY KEY COLLATE mysort) WITHOUT ROWID;
              INSERT INTO t VALUES(1);
            }
            db close
            sqlite3 db test.db
            do_test adapter-3 {
              list [catch {sqlite3_prepare_v3 db {SELECT a FROM t WHERE a=1} -1 16} msg] $msg
            } {1 {(1) no such collation sequence: mysort}}
            do_test adapter-4 {sqlite3_extended_errcode db} {SQLITE_ERROR_MISSING_COLLSEQ}
            sqlite3_extended_result_codes db true
            do_test adapter-5 {
              list [catch {sqlite3_prepare_v3 db {SELECT a FROM t WHERE a=1} -1 0} msg] $msg
            } {1 {(257) no such collation sequence: mysort}}
            do_test adapter-6 {sqlite3_extended_errcode db} {SQLITE_ERROR_MISSING_COLLSEQ}
            sqlite3_extended_result_codes db false
            do_test adapter-7 {
              list [catch {sqlite3_prepare_v2 db {SELECT a FROM t WHERE a=1} -1} msg] $msg
            } {1 {(1) no such collation sequence: mysort}}
            finish_test
            """;
        var native=Run(fixture,"native");
        Assert.That(Run(fixture,"puma").Select(Observation),Is.EqualTo(native.Select(Observation)));
    }

    [Test]
    public void ForeignKeyTraceKeepsActualInvocationsAndTypedRowObservation()
    {
        const string fixture="""
            do_execsql_test adapter-1 {
              PRAGMA foreign_keys=ON;
              CREATE TABLE t(a PRIMARY KEY,b REFERENCES t ON DELETE CASCADE);
              INSERT INTO t VALUES(1,NULL),(2,1),(3,2);
            }
            proc observe_sql {sql} {lappend ::observed $sql}
            db trace observe_sql
            do_test adapter-2 {
              set observed {}
              catch {db eval {INSERT OR REPLACE INTO t VALUES(2,3);}}
              set observed
            } {{INSERT OR REPLACE INTO t VALUES(2,3);} {INSERT OR REPLACE INTO t VALUES(2,3);} {INSERT OR REPLACE INTO t VALUES(2,3);}}
            do_execsql_test adapter-3 {SELECT a FROM t ORDER BY a} {1 2 3}
            do_test adapter-4 {
              set observed {}
              set x 7
              db eval {SELECT $x AS value;}
              set observed
            } {{SELECT '7' AS value;}}
            db trace {}
            do_execsql_test adapter-5 {SELECT count(*) FROM t} {3}
            finish_test
            """;
        var native=Run(fixture,"native");
        Assert.That(native.Count(e=>e.GetProperty("kind").GetString()=="typed-row" && e.GetProperty("id").GetString()=="adapter-3"),Is.EqualTo(3));
        Assert.That(Run(fixture,"puma").Select(Observation),Is.EqualTo(native.Select(Observation)));
    }

    [Test]
    public void WhereLegacyMutationKeepsTheFollowingConnectionCounters()
    {
        const string fixture = """
            dict set ::m19_exclusions where7-1.1.1 1
            dict set ::m19_execute_exclusions where7-1.1.1 1
            do_execsql_test where7-1.1.1 {
              CREATE TABLE t(a);CREATE INDEX ta ON t(a);
              INSERT INTO t VALUES(1),(2);
              SELECT * FROM t ORDER BY a;
              SELECT * FROM t WHERE a<2 OR a<3 ORDER BY a;
              PRAGMA count_changes=ON;
              DELETE FROM t WHERE a<2 OR a<3;
              SELECT * FROM t;
              PRAGMA count_changes=OFF;
              DROP TABLE t;
            } {1 2 1 2 2}
            do_execsql_test adapter-counters {SELECT changes(),total_changes(),last_insert_rowid()} {2 4 2}
            do_execsql_test adapter-schema {SELECT count(*) FROM sqlite_schema WHERE name IN('t','ta')} {0}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "where7.test");
        var managed = Run(fixture, "puma", sourceFileName: "where7.test");
        Assert.That(managed.Where(e => e.GetProperty("id").GetString()!.StartsWith("adapter-", StringComparison.Ordinal)).Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("id").GetString()!.StartsWith("adapter-", StringComparison.Ordinal)).Select(Observation)));
    }

    [Test]
    public void BusyCloseRetainsNativeTraceObserverAndManagedStatementOwner()
    {
        const string fixture = """
            proc observe_close args {incr ::closes}
            set closes 0
            db trace_v2 observe_close close
            do_test adapter-1 {
              set stmt [sqlite3_prepare_v2 db {SELECT 42 AS answer} -1 tail]
              sqlite3_close db
            } {SQLITE_BUSY}
            do_test adapter-2 {
              set expected [expr {$::m19_backend eq "native" ? 1 : 0}]
              if {$closes!=$expected} {error "Close attempt events: $closes; expected $expected"}
              list [sqlite3_step $stmt] [sqlite3_column_int $stmt 0]
            } {SQLITE_ROW 42}
            do_test adapter-3 {sqlite3_finalize $stmt} {SQLITE_OK}
            do_execsql_test adapter-4 {SELECT 99 AS still_observed} {99}
            db close
            sqlite3 db :memory:
            do_execsql_test adapter-5 {SELECT 17 AS new_connection} {17}
            finish_test
            """;
        var native = Run(fixture, "native");
        var managed = Run(fixture, "puma");
        Assert.That(native.Count(e => e.GetProperty("kind").GetString() == "typed-row" &&
            e.GetProperty("id").GetString()!.StartsWith("adapter-",StringComparison.Ordinal)), Is.EqualTo(3));
        Assert.That(managed.Select(Observation), Is.EqualTo(native.Select(Observation)));
    }

    [TestCase(false), TestCase(true)]
    public void RawCloseRetiresAddressMappingsWithoutLosingLiveStatementRows(bool deferred)
    {
        string fixture = "set deferred " + (deferred ? "1" : "0") + "\n" + """
            for {set i 0} {$i<12} {incr i} {
              do_test adapter-close-$i {
                set handle [sqlite3_open :memory: {}]
                set stmt [sqlite3_prepare_v2 $handle {SELECT 7 UNION ALL SELECT 8} -1 tail]
                if {[sqlite3_step $stmt] ne "SQLITE_ROW"} {error first-row}
                if {$deferred} {
                  set close [sqlite3_close_v2 $handle]
                } else {
                  if {[sqlite3_close $handle] ne "SQLITE_BUSY"} {error busy-close}
                  if {$::m19_backend eq "native" && ![info exists ::m19_raw_names($handle)]} {error lost-live-owner}
                }
                if {[sqlite3_step $stmt] ne "SQLITE_ROW" || [sqlite3_column_int $stmt 0]!=8} {error second-row}
                if {[sqlite3_finalize $stmt] ne "SQLITE_OK"} {error finalize}
                if {!$deferred} {set close [sqlite3_close $handle]}
                if {$close ne "SQLITE_OK"} {error close}
                if {$::m19_backend eq "native" && [info exists ::m19_raw_names($handle)]} {error stale-address-owner}
                set ok 1
              } {1}
              sqlite3 db2 :memory:
              do_test adapter-reopen-$i {
                set pointer [sqlite3_connection_pointer db2]
                if {[m19_statement_db $pointer] ne "db2"} {error wrong-reopened-owner}
                set stmt [sqlite3_prepare_v2 $pointer {SELECT 9} -1 tail]
                set result [list [sqlite3_step $stmt] [sqlite3_column_int $stmt 0]]
                sqlite3_finalize $stmt
                set result
              } {SQLITE_ROW 9}
              db2 close
            }
            finish_test
            """;
        var native = Run(fixture, "native");
        var managed = Run(fixture, "puma");
        foreach (var events in new[] { native, managed })
            Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "typed-row" &&
                e.GetProperty("id").GetString()!.StartsWith("adapter-", StringComparison.Ordinal)), Is.EqualTo(36));
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    [Test]
    public void RawDeferredCloseResolvesNativeMisuseOnlyWhileAStatementOwnsTheConnection()
    {
        const string fixture = """
            do_test adapter-zombie {
              set handle [sqlite3_open :memory: {}]
              set stmt [sqlite3_prepare_v2 $handle {SELECT 7 UNION ALL SELECT 8} -1 tail]
              if {[sqlite3_step $stmt] ne "SQLITE_ROW"} {error first-row}
              set owner [m19_statement_db $handle]
              if {[sqlite3_close_v2 $handle] ne "SQLITE_OK"} {error deferred-close}
              if {[info exists ::m19_raw_names($handle)]} {error stale-active-mapping}
              if {[m19_statement_db $handle] ne $owner} {error lost-statement-owner}
              foreach prepare {sqlite3_prepare sqlite3_prepare_v2} {
                set code [catch {$prepare $handle {SELECT 99} -1 tail} message]
                if {$code!=1 || $message ne "(21) bad parameter or other API misuse"} {
                  error "wrong native closed-owner result: $code $message"
                }
              }
              if {[sqlite3_step $stmt] ne "SQLITE_ROW" || [sqlite3_column_int $stmt 0]!=8} {error live-row}
              if {[sqlite3_finalize $stmt] ne "SQLITE_OK"} {error finalize}
              # Inspect bookkeeping without passing the freed pointer to an API.
              if {[info exists ::m19_statements($stmt)] || [info exists ::m19_raw_names($handle)]} {error freed-owner-retained}
              foreach active [array names ::m19_statements] {
                if {[dict get $::m19_statements($active) db] eq $owner} {error stale-statement-owner}
              }
              set ok 1
            } {1}
            finish_test
            """;
        var events = Run(fixture, "native");
        Assert.That(events.Count(e => e.GetProperty("kind").GetString() == "typed-row" &&
            e.GetProperty("id").GetString() == "adapter-zombie"), Is.EqualTo(2));
    }

    internal static string Observation(JsonElement e)
    {
        string detail=e.GetProperty("detail").ToString();
        if(e.GetProperty("kind").GetString()=="typed-row")
        {
            var row=JsonNode.Parse(detail)!;
            // Cell.Bytes is only a managed transport-budget estimate, never
            // an SQL value. Preserve Type/Value and every SQL observation.
            foreach(var cell in row["row"]!.AsArray())cell!.AsObject().Remove("Bytes");
            detail=row.ToJsonString();
        }
        else if(e.GetProperty("kind").GetString()=="sql-end")
        {
            var end=JsonNode.Parse(detail)!;
            end["extended"]=int.Parse(end["extended"]!.ToString(),System.Globalization.CultureInfo.InvariantCulture);
            detail=end.ToJsonString();
        }
        else if (e.GetProperty("kind").GetString() == "sql-start")
        {
            // Equivalent JSON escapes are transport spelling, not SQL bytes.
            // Keep the decoded SQL, every binding and the call identity exact.
            detail = JsonNode.Parse(detail)!.ToJsonString();
        }
        return string.Join("|",e.GetProperty("kind").ToString(),e.GetProperty("id").ToString(),detail,e.GetProperty("status").ToString());
    }

    internal static JsonElement[] Run(string body,string backend,bool allowUnsupported=false,string? expectedTransportError=null,string sourceFileName="adapter.test",int timeoutSeconds=30,string until="",string? durability=null,string? nativeProfile=null,bool ownedResourceFaults=false,bool storageResourceFaults=false,bool retainSqlTrace=true,bool enableOsExhaustion=false,string? campaign=null,bool? powerSafeOverwrite=null)
    {
        M19Host.RequireSource(sourceFileName);
        string folder=Path.Combine(Oracle.Root,"artifacts/m19-implementation/adapter-controls",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string upstream=Path.Combine(Oracle.Root,"vendor/sqlite/source/test");
        // The wrapper locates tester.tcl beside its input. This forwarding
        // file preserves the original helper's own directory and dependencies.
        File.WriteAllText(Path.Combine(folder,"tester.tcl"),$"set testdir {{{upstream}}}\nsource $testdir/tester.tcl\n");
        if(sourceFileName.StartsWith("fts5",StringComparison.Ordinal))
            File.WriteAllText(Path.Combine(folder,"fts5_common.tcl"),
                $"source {{{Path.Combine(Oracle.Root,"vendor/sqlite/source/ext/fts5/test/fts5_common.tcl")}}}\n");
        Assert.That(Path.GetFileName(sourceFileName), Is.EqualTo(sourceFileName));
        string source=Path.Combine(folder,sourceFileName),output=Path.Combine(folder,"events.jsonl");
        File.WriteAllText(source,body);
        #if DEBUG
        const string configuration="Debug";
        #else
        const string configuration="Release";
        #endif
        // Long complete-source runs can pin their worker and Tcl helpers while
        // a separately isolated diagnostic build investigates another source.
        string? frozen = Environment.GetEnvironmentVariable("PUMADB_M19_FROZEN_HARNESS");
        if (frozen is not null)
        {
            frozen = Path.GetFullPath(frozen, Oracle.Root);
            Assert.That(frozen, Does.StartWith(Path.Combine(Oracle.Root, "artifacts") + Path.DirectorySeparatorChar));
            Assert.That(Directory.Exists(frozen), Is.True);
        }
        string nativeFolder = frozen ?? Path.Combine(Oracle.Root, "artifacts/native/m19-testfixture");
        string helperFolder = frozen ?? Path.Combine(Oracle.Root, "tools/m19");
        string workerFolder = frozen is null ? Path.Combine(Oracle.Root, $"tests/PumaDB.SqliteParityTests/Worker/bin/{configuration}/net10.0") : Path.Combine(frozen, "worker");
        var start=new ProcessStartInfo(Path.Combine(nativeFolder,"testfixture"))
            {WorkingDirectory=folder,RedirectStandardOutput=true,RedirectStandardError=true};
        M19Host.ConfigureTcl(start, nativeFolder);
        if(durability is not null)start.Environment["M19_SCHEDULE_DURABILITY"]=durability;
        start.Environment.Remove("M19_SCHEDULE_PSOW");
        if(powerSafeOverwrite.HasValue)
        {
            Assert.That(backend, Is.EqualTo("puma"), "Native device controls remain in the original Tcl fixture.");
            start.Environment["M19_SCHEDULE_PSOW"]=powerSafeOverwrite.Value ? "1" : "0";
        }
        if(campaign is not null)start.Environment["M19_CAMPAIGN_CHILD"]=campaign;
        if(nativeProfile is not null)start.Environment["M19_NATIVE_ORIGINAL"]=nativeProfile;
        if (enableOsExhaustion)
        {
            Assert.That(sourceFileName, Is.EqualTo("oserror.test"));
            Assert.That(backend, Is.EqualTo("native"));
            // test1.c gates this complete, isolated descriptor loop behind
            // ENABLE_MISUSE even when the binary is not sanitizer-instrumented.
            start.Environment["ENABLE_MISUSE"] = "1";
        }
        if(ownedResourceFaults)start.Environment["M19_FTS_FAULT_MODEL"]="owned-resource";
        if(storageResourceFaults)start.Environment["M19_STORAGE_FAULT_MODEL"]="owned-resource";
        if(sourceFileName is "fpconv1.test" or "fptest01.test")start.Environment["M19_SQL_SECONDS"]="600";
        // The original prefix-boundary fixture updates all 131,072 documents in
        // one statement and explicitly warns of a roughly 30-second workload.
        // Keep its full source deadline while allowing that statement in Debug.
        if(sourceFileName == "fts3an.test")start.Environment["M19_SQL_SECONDS"]="60";
        // Both full transaction fixtures grow to 37,849 rows. Their last calls
        // delete and repopulate most rows before rollback; Debug on a loaded VM
        // needs more than the small-control budget without reducing that work.
        if(sourceFileName is "trans.test" or "avtrans.test")start.Environment["M19_SQL_SECONDS"]="60";
        // Secure deletion visits every original row while each VM progress
        // callback crosses the Tcl worker pipe. Keep all callbacks and rows
        // within the existing source deadline on the qualification VM.
        if(sourceFileName == "fts5secure6.test")start.Environment["M19_SQL_SECONDS"]="60";
        // The original rowid fixture inserts all 10,000 documents through
        // 20,000 Tcl callbacks. Debug on the qualification VM exceeds the
        // small-control SQL limit; keep its full source deadline and workload.
        if(sourceFileName == "fts5rowid.test")start.Environment["M19_SQL_SECONDS"]="60";
        foreach(string argument in new[]{Path.Combine(helperFolder,"runner.tcl"),Oracle.Root,source,backend,output,
            Path.Combine(workerFolder,"PumaDB.SqliteParityWorker.dll"),
            Path.Combine(nativeFolder,"m19observer.dylib")})start.ArgumentList.Add(argument);
        if (until.Length != 0) start.ArgumentList.Add(until);
        using var process=Process.Start(start)!;
        var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        try
        {
            Assert.That(process.WaitForExit(checked(timeoutSeconds*1000)),Is.True,"Tcl adapter control exceeded its deadline");
            Assert.That(process.ExitCode,Is.Zero,stdout.GetAwaiter().GetResult()+stderr.GetAwaiter().GetResult());
        }
        finally{if(!process.HasExited){process.Kill(true);process.WaitForExit(5000);}}
        List<JsonElement> retained=[];int sequence=0;bool complete=false;
        var sqlDetails = new M19SqlDetailEvidence();
        foreach(string line in File.ReadLines(output))
        {
            using var d=JsonDocument.Parse(line);var e=d.RootElement;
            Assert.That(e.GetProperty("sequence").GetInt32(),Is.EqualTo(++sequence));
            Assert.That(complete,Is.False,"Event after completion");
            string kind=e.GetProperty("kind").GetString()!;complete=kind=="complete";
            if (storageResourceFaults) sqlDetails.Observe(e);
            // Resource faults have independent allocation positions. Their
            // validator consumes every assertion and fault transition, while
            // the complete SQL trace stays on disk without duplicating large
            // original document bindings for every injected failure in RAM.
            if((ownedResourceFaults || storageResourceFaults) && kind is "sql-start" or "sql-end" or "typed-row" or "observation")continue;
            // Storage schedules validate the source's own complete goldens.
            // Keep every assertion and observation, with the full SQL trace
            // on disk, without retaining multi-gigabyte model scans in RAM.
            if (!retainSqlTrace && kind is "sql-start" or "sql-end" or "typed-row") continue;
            retained.Add(e.Clone());
        }
        var events=retained.ToArray();
        if (OperatingSystem.IsWindows() && backend == "native" && nativeProfile is null &&
            sourceFileName is "savepoint4.test" or "crash4.test" or "crash2.test" or "crash3.test" or
                "crash6.test" or "crash7.test" or "walcrash.test" or "pagerfault.test" or "crash8.test" or "crash.test")
        {
            var proof = events.Single(e => e.GetProperty("kind").GetString() == "storage-native-host-helper");
            using var helper = JsonDocument.Parse(proof.GetProperty("detail").GetString()!);
            string binary = frozen is null ? Path.Combine(Oracle.Root, "artifacts/native/m19-crash-helper/testfixture")
                : Path.Combine(frozen, "testfixture-empty-crash-list");
            string receiptPath = frozen is null ? Path.Combine(Path.GetDirectoryName(binary)!, "receipt.json")
                : Path.Combine(frozen, "empty-crash-list-receipt.json");
            using var receipt = JsonDocument.Parse(File.ReadAllText(receiptPath));
            Assert.That(Path.GetFullPath(helper.RootElement.GetProperty("path").GetString()!), Is.EqualTo(Path.GetFullPath(binary)));
            Assert.That(helper.RootElement.GetProperty("md5").GetString(), Is.EqualTo(Convert.ToHexStringLower(
                System.Security.Cryptography.MD5.HashData(File.ReadAllBytes(binary)))));
            Assert.That(receipt.RootElement.GetProperty("windowsReservedLockRepair").GetBoolean(), Is.True);
            Assert.That(M19OriginalSchedule.FileHash(binary), Is.EqualTo(receipt.RootElement.GetProperty("binarySha256").GetString()));
            Assert.That(M19OriginalSchedule.FileHash(Path.Combine(nativeFolder, "testfixture")),
                Is.EqualTo(receipt.RootElement.GetProperty("originalBinarySha256").GetString()));
            Assert.That(M19OriginalSchedule.FileHash(Path.Combine(Oracle.Root, "vendor/sqlite/source/src/test6.c")),
                Is.EqualTo(receipt.RootElement.GetProperty("sourceSha256").GetString()));
        }
        Assert.That(events[^1].GetProperty("kind").GetString(),Is.EqualTo("complete"));
        Assert.That(events[^1].GetProperty("status").GetString(),Is.EqualTo("passed"));
        Assert.That(events.Any(e=>e.GetProperty("kind").GetString()=="source-error"),Is.False);
        var transport=events.Where(e=>e.GetProperty("kind").GetString()=="transport-error").ToArray();
        if(expectedTransportError is null)Assert.That(transport,Is.Empty);
        else
        {
            Assert.That(transport,Has.Length.EqualTo(1));
            Assert.That(transport[0].GetProperty("detail").GetString(),Does.Contain(expectedTransportError));
        }
        if(!allowUnsupported)Assert.That(events.Any(e=>e.GetProperty("kind").GetString()=="unsupported"),Is.False);
        return events;
    }
}
