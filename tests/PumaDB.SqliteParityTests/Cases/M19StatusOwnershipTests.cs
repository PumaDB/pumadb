using System.Text.RegularExpressions;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19StatusOwnershipTests
{
    [TestCase("Normal"), TestCase("Full")]
    public void EveryOriginalSchemaAndStatementFixtureReleasesItsOwnedResources(string mode)
    {
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/dbstatus.test"));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo("a80ecac7667fb1eb8c00ebce25ca3fc6fca9fba8d61da44278ebd3f0fa8a158a"));
        string List(string fields) => Regex.Match(source, @"foreach \{" + fields + @"\} \{(.*?)\n  \} \{", RegexOptions.Singleline).Groups[1].Value;
        string schemas = List("tn schema"), statements = List("tn schema statements");
        Assert.That(schemas, Is.Not.Empty);
        Assert.That(statements, Is.Not.Empty);
        // Keep every original SQL fixture. Native malloc/lookaside bytes are
        // deliberately separate from actual managed schema/statement owners.
        string fixture = """
            set ::SETUP_SQL {PRAGMA journal_mode=WAL}
            proc owned_count {category} {
              return [m19_field [m19_request [__m19_json one {SELECT json_object('op','typed-status','db','db','status',$category)}]] {$.current}]
            }
            foreach {tn schema} {SCHEMAS} {
              reset_db
              db cache size 0
              register_echo_module db
              for {set cycle 0} {$cycle<2} {incr cycle} {
                do_test schema-$tn-$cycle {
                  db eval $schema
                  set before [db eval {SELECT type,name,tbl_name,sql FROM sqlite_master ORDER BY type,name}]
                  set count [db one {SELECT count(*) FROM sqlite_master}]
                  if {$::m19_backend eq "puma" && [owned_count SchemaObjects]!=$count} {error {Schema owner count differs from the actual catalog}}
                  drop_all_tables
                  set after [db eval {SELECT type,name,tbl_name,sql FROM sqlite_master ORDER BY type,name}]
                  set count [db one {SELECT count(*) FROM sqlite_master}]
                  if {$::m19_backend eq "puma" && [owned_count SchemaObjects]!=$count} {error {Dropped schema owners were retained}}
                  if {$cycle==0} {set previous [list $before $after]}
                  expr {$previous eq [list $before $after]}
                } 1
              }
            }
            foreach {tn schema statements} {STATEMENTS} {
              reset_db
              db cache size 0
              register_echo_module db
              db eval $schema
              for {set cycle 0} {$cycle<2} {incr cycle} {
                do_test statement-$tn-$cycle {
                  set handles {}
                  set sql $statements
                  while {[string trim $sql] ne ""} {
                    set handle [sqlite3_prepare_v2 db $sql -1 tail]
                    if {$handle ne ""} {lappend handles $handle}
                    set sql $tail
                  }
                  if {$::m19_backend eq "puma" && [owned_count PreparedStatements]!=[llength $handles]} {error {Prepared owner count differs}}
                  for {set pass 0} {$pass<2} {incr pass} {
                    foreach handle $handles {
                      while {[set rc [sqlite3_step $handle]] eq "SQLITE_ROW"} {}
                      if {$rc ne "SQLITE_DONE" || [sqlite3_reset $handle] ne "SQLITE_OK"} {error "Statement execution failed: $rc"}
                    }
                  }
                  foreach handle $handles {
                    if {[sqlite3_finalize $handle] ne "SQLITE_OK"} {error {Statement finalization failed}}
                  }
                  if {$::m19_backend eq "puma" && [owned_count PreparedStatements]!=0} {error {Finalized statement owners were retained}}
                  db one {PRAGMA integrity_check}
                } ok
              }
            }
            finish_test
            """.Replace("SCHEMAS", schemas, StringComparison.Ordinal).Replace("STATEMENTS", statements, StringComparison.Ordinal);
        var native = Run(fixture, "native", sourceFileName: "dbstatus.test", durability: mode);
        var owned = Run(fixture, "puma", sourceFileName: "dbstatus.test", durability: mode);
        Assert.That(M19OriginalSchedule.Assertions(native), Has.Count.EqualTo(26));
        Assert.That(M19OriginalSchedule.Assertions(owned), Has.Count.EqualTo(26));
        M19OriginalSchedule.CompareTrace(native, owned, "test/dbstatus.test", mode);
    }
}
