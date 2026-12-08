using System.Text.Json;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IndexConstraintTests
{
    [TestCase("NORMAL"), TestCase("FULL")]
    public void SharedAutomaticKeysRetainExplicitConflictActionsAndTransactionState(string mode)
    {
        string fixture = "db eval {PRAGMA synchronous=" + mode + "}\n" + """
            do_execsql_test setup {
              CREATE TABLE t7(a UNIQUE PRIMARY KEY);
              CREATE TABLE t8(a UNIQUE PRIMARY KEY ON CONFLICT ROLLBACK);
              INSERT INTO t7 VALUES(1);INSERT INTO t8 VALUES(1);
            }
            do_catchsql_test default_abort {BEGIN;INSERT INTO t7 VALUES(1)} {1 {UNIQUE constraint failed: t7.a}}
            do_catchsql_test still_active {BEGIN} {1 {cannot start a transaction within a transaction}}
            do_catchsql_test merged_rollback {INSERT INTO t8 VALUES(1)} {1 {UNIQUE constraint failed: t8.a}}
            do_execsql_test rolled_back {BEGIN;COMMIT;SELECT * FROM t7;SELECT * FROM t8} {1 1}
            do_catchsql_test different_explicit {
              CREATE TABLE bad(a PRIMARY KEY ON CONFLICT FAIL,UNIQUE(a) ON CONFLICT IGNORE)
            } {1 {conflicting ON CONFLICT clauses specified}}
            do_catchsql_test explicit_abort {
              CREATE TABLE bad(a UNIQUE ON CONFLICT ABORT,UNIQUE(a) ON CONFLICT IGNORE)
            } {1 {conflicting ON CONFLICT clauses specified}}
            do_catchsql_test third_constraint {
              CREATE TABLE bad(a UNIQUE,UNIQUE(a) ON CONFLICT IGNORE,UNIQUE(a) ON CONFLICT FAIL)
            } {1 {conflicting ON CONFLICT clauses specified}}
            do_execsql_test retained_first_policy {
              CREATE TABLE u(a UNIQUE ON CONFLICT IGNORE,UNIQUE(a),UNIQUE(a) ON CONFLICT IGNORE);
              INSERT INTO u VALUES(1),(1),(2);
              SELECT a FROM u ORDER BY a;
              SELECT count(*) FROM pragma_index_list('u');
            } {1 2 1}
            do_execsql_test independent_integer_primary_key {
              CREATE TABLE ipk(a INTEGER PRIMARY KEY ON CONFLICT ROLLBACK,UNIQUE(a) ON CONFLICT IGNORE);
              SELECT count(*) FROM pragma_index_list('ipk');
            } 1
            do_execsql_test independent_collations {
              CREATE TABLE col(a TEXT UNIQUE ON CONFLICT FAIL,UNIQUE(a COLLATE NOCASE) ON CONFLICT IGNORE);
              INSERT INTO col VALUES('a'),('A');SELECT a FROM col;
              SELECT count(*) FROM pragma_index_list('col');
            } {a 2}
            do_execsql_test primary_directions {
              CREATE TABLE w(a,b,UNIQUE(a DESC,b) ON CONFLICT IGNORE,PRIMARY KEY(a,b DESC)) WITHOUT ROWID;
              INSERT INTO w VALUES(1,1),(2,1),(1,1);
              SELECT a,b FROM w ORDER BY a DESC,b;
              SELECT seqno,cid,desc FROM pragma_index_xinfo('sqlite_autoindex_w_1');
              PRAGMA integrity_check;
            } {2 1 1 1 0 0 1 1 1 0 ok}
            do_catchsql_test catalog {CREATE INDEX internal ON sqlite_master(name)} {1 {table sqlite_master may not be indexed}}
            do_catchsql_test table_name {CREATE INDEX t7 ON t8(a)} {1 {there is already a table named t7}}
            do_catchsql_test conditional_table_name {CREATE INDEX IF NOT EXISTS t7 ON t8(a)} {1 {there is already a table named t7}}
            do_catchsql_test automatic_drop {DROP INDEX sqlite_autoindex_t7_1} {1 {index associated with UNIQUE or PRIMARY KEY constraint cannot be dropped}}
            do_catchsql_test conditional_drop {DROP INDEX IF EXISTS sqlite_autoindex_t7_1} {1 {index associated with UNIQUE or PRIMARY KEY constraint cannot be dropped}}
            finish_test
            """;
        var native = Run(fixture, "native");
        var managed = Run(fixture, "puma");
        Check(native); Check(managed);
        Assert.That(managed.Select(Observation), Is.EqualTo(native.Select(Observation)));
    }

    private static void Check(JsonElement[] events)
    {
        var assertions = events.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(17));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
    }
}
