using System.Text.Json;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("ParityHarness"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19BuiltinApiAdapterTests
{
    [TestCase("native"), TestCase("puma")]
    public void UriMetadataChecksNormalizeOnlyHostPathSpelling(string backend)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(PumaDB.SqliteParity.Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/e_uri.test");
        string original = File.ReadAllText(Path.Combine(PumaDB.SqliteParity.Oracle.Root, "vendor/sqlite/source/test/e_uri.test"));
        string modern = M19OriginalSchedule.Patch(original, source.GetProperty("patches"));
        int first = modern.IndexOf("proc m19_check_uri_metadata", StringComparison.Ordinal);
        int last = modern.IndexOf("set testprefix e_uri", first, StringComparison.Ordinal);
        string fixture = modern[first..last] + """
            set path [file join [pwd] test.db]
            set ::m19_uri_expected [list $path {name {C:/exact}}]
            set ::actual [list [file nativename $path] {name {C:/exact}}]
            set ::m19_uri_script {set ::actual}
            do_test same-path {m19_check_uri_metadata} 1
            foreach {id value} {parameters {name {C:\exact}} order {{C:/exact} name}} {
              set ::actual [list $path $value]
              do_test $id {catch {m19_check_uri_metadata}} 1
            }
            foreach {id filename} {name other.db directory ../test.db} {
              set ::actual [list [file normalize $filename] {name {C:/exact}}]
              do_test $id {catch {m19_check_uri_metadata}} 1
            }
            if {$::tcl_platform(platform) eq "windows"} {
              set drive [expr {[string index $path 0] eq "C" ? "D" : "C"}]
              set ::actual [list $drive[string range $path 1 end] {name {C:/exact}}]
              do_test drive {catch {m19_check_uri_metadata}} 1
            }
            finish_test
            """;
        Run(fixture, backend);
    }

    [TestCase("native", "UTF-8"), TestCase("puma", "UTF-8")]
    [TestCase("native", "UTF-16le"), TestCase("puma", "UTF-16le")]
    [TestCase("native", "UTF-16be"), TestCase("puma", "UTF-16be")]
    public void ScalarCallbacksReceiveUtf8ForEveryDatabaseEncoding(string backend, string encoding)
    {
        M19TclAdapterTests.Run($$"""
            db eval {PRAGMA encoding='{{encoding}}'; CREATE TABLE t(x)}
            set text "caf\u00e9\u2615"
            db eval {INSERT INTO t VALUES($text)}
            proc callback_bytes {value} {
              binary scan [encoding convertto utf-8 $value] H* bytes
              return $bytes
            }
            db function callback_bytes -argcount 1 callback_bytes
            do_execsql_test stored-bytes {SELECT callback_bytes(x) FROM t} 636166c3a9e29895
            do_test encoding { db one {PRAGMA encoding} } {{encoding}}
            finish_test
            """, backend);
    }

    [TestCase("Normal"), TestCase("Full"), Category("SqliteFast")]
    public void CompleteCloseSchedulePreservesDeferredOwnerDiagnostics(string mode)
    {
        // Keep this small full-source smoke control beside the adapter tests:
        // original native goldens and the complete owned/native trace include
        // rejection of new work while an existing statement retains its owner.
        new M19BuiltinsApiScheduleTests().CompleteOriginalScheduleRetainsIndependentManagedContracts(
            "test/close.test", "close-1.4.3", 1, mode);
    }

    [TestCase("Normal"), TestCase("Full"), Category("SqliteFast")]
    public void BusyWritesPublishZeroChangesAtResetOrFinalizeAndRemainRetryable(string mode)
    {
        const string fixture = """
            db eval {CREATE TABLE t(a);INSERT INTO t VALUES(1)}
            sqlite3 db2 test.db
            db2 eval {BEGIN IMMEDIATE}
            do_test reset-busy {
              set s [sqlite3_prepare_v2 db {INSERT INTO t VALUES(2)} -1 tail]
              set out [list [sqlite3_step $s] [db changes]]
              lappend out [sqlite3_reset $s] [db changes] [sqlite3_finalize $s]
            } {SQLITE_BUSY 1 SQLITE_BUSY 0 SQLITE_OK}
            db2 eval {ROLLBACK}
            db eval {INSERT INTO t VALUES(3)}
            db2 eval {BEGIN IMMEDIATE}
            do_test finalize-busy {
              set s [sqlite3_prepare_v2 db {INSERT INTO t VALUES(4)} -1 tail]
              set out [list [sqlite3_step $s] [db changes]]
              lappend out [sqlite3_finalize $s] [db changes]
            } {SQLITE_BUSY 1 SQLITE_BUSY 0}
            do_test retry-busy {
              set s [sqlite3_prepare_v2 db {INSERT INTO t VALUES(5)} -1 tail]
              set out [list [sqlite3_step $s] [db changes]]
              db2 eval {ROLLBACK}
              lappend out [sqlite3_step $s] [db changes] [sqlite3_reset $s] [db changes] [sqlite3_finalize $s]
            } {SQLITE_BUSY 0 SQLITE_DONE 1 SQLITE_OK 1 SQLITE_OK}
            do_execsql_test final-rows {SELECT a FROM t ORDER BY a} {1 3 5}
            db2 close
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma", durability: mode)),
            Is.EqualTo(Observations(Run(fixture, "native", durability: mode))));
    }

    [TestCase("Normal"), TestCase("Full"), Category("SqliteFast")]
    public void CorruptFileOpenHasExplicitEagerAndDeferredValidation(string mode)
    {
        const string fixture = """
            set ::SETUP_SQL {}
            db close
            forcedelete test.db
            set fd [open test.db w]
            fconfigure $fd -translation binary
            puts $fd hi!
            close $fd
            do_test main-2.0 {
              # The wrapper normally applies synchronous on open. That PRAGMA
              # would force validation before this test observes sqlite3_open.
              set mode $::env(M19_SCHEDULE_DURABILITY)
              unset ::env(M19_SCHEDULE_DURABILITY)
              set rc [catch {sqlite3 db test.db} message]
              set ::env(M19_SCHEDULE_DURABILITY) $mode
              if {$::m19_backend eq "native"} {
                if {$rc!=0} {error "Native open did not preserve deferred validation: $message"}
                set rc [catch {db eval {SELECT * FROM sqlite_master}} message]
                if {$rc!=1 || [db errorcode]!=26 || $message ne "file is not a database"} {error "Native corrupt-file read: $rc $message"}
                db close
              } else {
                if {$rc!=1 || [m19_field $::m19_last_result {$.code}]!=26 || $message ne "file is not a database"} {error "Owned eager open: $rc $message"}
              }
              file size test.db
            } 4
            finish_test
            """;
        foreach (string backend in new[] { "native", "puma" })
            Assert.That(M19OriginalSchedule.Assertions(Run(fixture, backend, durability: mode)), Has.Count.EqualTo(1));
    }

    [Test, Category("SqliteFast")]
    public void RowCallbackReturnLeavesItsCallerAndReleasesTheStatement()
    {
        const string fixture = """
            proc first {} {
              db eval {SELECT 7 AS x UNION ALL SELECT 8} {return $x}
              error {Callback RETURN was swallowed}
            }
            do_test callback-return {first} 7
            do_execsql_test after-return {CREATE TABLE t(x);INSERT INTO t VALUES(9);SELECT x FROM t} 9
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma")), Is.EqualTo(Observations(Run(fixture, "native"))));
    }

    [Test, Category("SqliteFast")]
    public void SqlTransportEscapingPreservesExactDecodedSqlAndParameters()
    {
        static JsonElement Event(string detail) => JsonSerializer.SerializeToElement(new
        {kind="sql-start",id="escaped",detail,status=""});
        const string quoted = """{"call":1,"connection":"db","sql":"SELECT \"x\",?1","parameters":[{"index":1,"value":"a"}]}""";
        const string escaped = """{"call":1,"connection":"db","sql":"SELECT \u0022x\u0022,?1","parameters":[{"index":1,"value":"\u0061"}]}""";
        Assert.That(Observation(Event(escaped)), Is.EqualTo(Observation(Event(quoted))));
        Assert.That(Observation(Event(escaped.Replace("x", "y"))), Is.Not.EqualTo(Observation(Event(quoted))));
        Assert.That(Observation(Event(escaped.Replace("0061", "0062"))), Is.Not.EqualTo(Observation(Event(quoted))));
    }

    [Test, Category("SqliteFast")]
    public void NumericOraclesAndSeededInputBytesMatchIndependently()
    {
        const string fixture = """
            load_static_extension db decimal
            sqlite3_create_function db
            m19_numeric_random db 81985529216486895
            do_test generator-bytes {
              for {set i 0} {$i<1024} {incr i} {db eval {SELECT _m19_random()}}
              db one {SELECT _m19_random_state()}
            } {1024:8187e41fd870009d}
            do_execsql_test decimal-reference {
              SELECT decimal_sub('1.2300','1.23'),decimal_sub('0.0001','0.002'),
                decimal_exp(0.5),decimal_exp(-9.88131291682493e-324) LIKE '-9.88131291682493%e-324',decimal_exp(1.23456789,5);
            } {0.0000 -0.0019 +5.0e-01 1 +1.2346e+00}
            do_test double-reference {
              foreach value {0.0 -0.0 0.1 -0.5 1.23456789012345 1.7976931348623157e308 4.9406564584124654e-324} {
                foreach precision {1 17 24 26 350} {db eval {SELECT dtostr($value,$precision)}}
              }
              db eval {SELECT decimal_exp(-9.88131291682493e-324)}
              set unused {}
            } {}
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "fpconv1.test");
        var managed = Run(fixture, "puma", sourceFileName: "fpconv1.test");
        Assert.That(Observations(managed), Is.EqualTo(Observations(native)));
    }

    [TestCase("Normal"), TestCase("Full"), Category("SqliteFast")]
    public void PayloadMetadataAvoidsOverflowIoAndFullPayloadControlMeasuresIt(string mode)
    {
        const string fixture = """
            proc measured {sql maximum minimum} {
              db close
              sqlite3 db test.db
              db eval {PRAGMA mmap_size=0; PRAGMA cache_size=10; PRAGMA shrink_memory;}
              if {$::m19_backend eq "native"} {
                sqlite3_db_status db CACHE_MISS 1
              } else {
                m19_request {{"op":"io-read-count","db":"db","reset":true}}
              }
              set result [db eval $sql]
              if {$::m19_backend eq "native"} {
                set bytes [expr {1024*[lindex [sqlite3_db_status db CACHE_MISS 0] 1]}]
                # btree.c can read overflow bytes directly, bypassing native
                # cache-miss accounting. The positive payload-read control
                # applies to the managed VFS observer's physical-byte count.
                set minimum 1
              } else {
                set bytes [m19_field [m19_request {{"op":"io-read-count","db":"db","reset":false}}] {$.value}]
              }
              if {$bytes>$maximum || $bytes<$minimum} {error "payload reads $bytes outside $minimum..$maximum"}
              return $result
            }
            do_execsql_test setup {
              CREATE TABLE t(id INTEGER PRIMARY KEY,b,empty,emptyblob,r REAL);
              INSERT INTO t VALUES(1,zeroblob(1000000),'',x'',42);
            } {}
            do_test metadata {
              measured {SELECT length(b),typeof(b) FROM t} 65536 1
            } {1000000 blob}
            do_execsql_test empty-fields {
              SELECT length(empty),empty,emptyblob,typeof(r) FROM t;
            } {0 {} {} real}
            do_test aggregate {
              measured {SELECT sum(length(b)) FROM t} 65536 1
            } 1000000
            do_test octet-aggregate {
              measured {SELECT sum(octet_length(b)) FROM t} 65536 1
            } 1000000
            do_test full-payload {
              measured {SELECT instr(b,x'01') FROM t} 2097152 900000
            } 0
            do_execsql_test old-record {
              ALTER TABLE t ADD COLUMN appended TEXT DEFAULT 'é';
              SELECT length(appended),typeof(appended) FROM t;
            } {1 text}
            do_execsql_test old-record-aggregate {SELECT sum(length(appended)) FROM t} 1
            proc replacement {value} {return 7}
            db function length -argcount 1 replacement
            do_execsql_test callback {SELECT sum(length(b)) FROM t} 7
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma", sourceFileName: "func.test", durability: mode)),
            Is.EqualTo(Observations(Run(fixture, "native", sourceFileName: "func.test", durability: mode))));
    }

    private static IEnumerable<string> Observations(JsonElement[] events)
        => events.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation);

    [Test, Category("SqliteSlow")]
    public void EveryRandomJsonSeedRetainsTheOriginalGeneratorBytes()
    {
        const string fixture = """
            load_static_extension db randomjson
            do_test generator-bytes {
              for {set seed 0} {$seed<=5000} {incr seed} {
                db eval {SELECT random_json($seed),random_json5($seed)}
              }
              set seed
            } 5001
            finish_test
            """;
        var native = Run(fixture, "native", sourceFileName: "json106.test", timeoutSeconds: 180);
        var managed = Run(fixture, "puma", sourceFileName: "json106.test", timeoutSeconds: 180);
        Assert.That(native.Count(e => e.GetProperty("kind").GetString() == "typed-row" && e.GetProperty("id").GetString() == "generator-bytes"), Is.EqualTo(5001));
        Assert.That(Observations(managed), Is.EqualTo(Observations(native)), "Compare the generator inputs themselves, before any JSON invariant");
    }

    [Test, Category("SqliteFast")]
    public void TclRealTransportPreservesNegativeBitsAndSpecialValues()
    {
        const string fixture = """
            proc identity {value} {return $value}
            db function identity identity
            do_test real-bits {
              db eval {SELECT identity(-0.75),identity(-2.2250738585072014e-308),identity(-5e-324),identity(-0.0),identity(-9e999),identity(9e999)}
              set ok 1
            } 1
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma")), Is.EqualTo(Observations(Run(fixture, "native"))));
    }

    [Test, Category("SqliteFast")]
    public void Utf16PreparationEnumerationAndOwnedBindingRetainActualRows()
    {
        const string fixture = """
            do_execsql_test setup {CREATE TABLE t(a REAL,b TEXT);INSERT INTO t VALUES(42,'é😀')} {}
            db cache flush
            do_test prepare {
              set text [encoding convertto unicode {SELECT a,b FROM t;SELECT 2;}]
              set s [sqlite3_prepare16_v2 db $text [string length $text] tail]
              list [encoding convertfrom unicode $tail] [expr {[sqlite3_next_stmt db 0] eq $s}]
            } {{SELECT 2;} 1}
            do_test step {sqlite3_step $s} SQLITE_ROW
            do_test text {sqlite3_column_text $s 1} {é😀}
            do_test copy {
              set t [sqlite3_prepare_v2 db {SELECT ?1} -1 tail]
              sqlite3_bind_value_from_select $t 1 {SELECT a FROM t}
              sqlite3_finalize $s
              sqlite3_step $t
              sqlite3_column_text $t 0
            } 42.0
            do_test finish {sqlite3_finalize $t;sqlite3_next_stmt db 0} {}
            finish_test
            """;
        Assert.That(Observations(Run(fixture, "puma")), Is.EqualTo(Observations(Run(fixture, "native"))));
    }
}
