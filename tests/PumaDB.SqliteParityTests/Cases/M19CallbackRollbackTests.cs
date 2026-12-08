using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CallbackRollbackTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void SchemaRollbackInCallbackAbortsBeforeReadingRolledBackTemporaryPages(Durability mode)
    {
        string fixture = "db eval {PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL") + "}\n" + """
            db eval {CREATE TEMP TABLE t1(x UNIQUE);INSERT INTO t1 VALUES(1);
                     CREATE TABLE t2(x,y);INSERT INTO t2 VALUES(1,2)}
            proc force_rollback {} {catch {db eval {INSERT OR ROLLBACK INTO t1 VALUES(1)}}}
            db function force_rollback force_rollback
            foreach schema {temp main} {
              foreach shape {
                {SELECT x,force_rollback(),EXISTS(SELECT 1 FROM t3 WHERE w=x) FROM t2}
                {SELECT force_rollback()+EXISTS(SELECT 1 FROM t3 WHERE w=x) FROM t2}
                {SELECT x FROM t2 WHERE force_rollback() AND EXISTS(SELECT 1 FROM t3 WHERE w=x)}
              } {
                db eval "BEGIN IMMEDIATE;CREATE TABLE $schema.t3(w,z)"
                do_test abort-$schema-$shape {catchsql $shape} {1 {abort due to ROLLBACK}}
                do_test autocommit-$schema-$shape {sqlite3_get_autocommit db} 1
                do_execsql_test recovered-$schema-$shape {SELECT * FROM t2;PRAGMA integrity_check} {1 2 ok}
              }
            }
            finish_test
            """;
        var native = Run(fixture, "native");
        Assert.That(Run(fixture, "puma").Select(Observation), Is.EqualTo(native.Select(Observation)));
    }
}
