using System.Text.Json;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19StaleIndexTests
{
    [TestCase("NORMAL"), TestCase("FULL")]
    public void CompleteOriginalStaleIndexScheduleAlsoPassesEachDurability(string mode)
    {
        string original=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source/test/expridx1.test"));
        // The direct admission retains the unmodified source. This additional
        // control changes only durability at its four connection boundaries.
        string setting="\ndb eval {PRAGMA synchronous="+mode+"}\n";
        string fixture=original.Replace("set testprefix expridx1","set testprefix expridx1"+setting,StringComparison.Ordinal)
            .Replace("reset_db\n","reset_db\n"+setting,StringComparison.Ordinal);
        foreach(string backend in new[]{"native","puma"})
            Check(Run(fixture,backend,sourceFileName:"expridx1.test"),41);
    }

    [TestCase("NORMAL"), TestCase("FULL")]
    public void RecoveryRetainsStableKeysRollbackAndOrdinaryCorruptionErrors(string mode)
    {
        string fixture="db eval {PRAGMA synchronous="+mode+";PRAGMA cache_size=1}\n"+"""
            do_execsql_test setup {
              CREATE TABLE t(a INTEGER PRIMARY KEY,b REAL);
              WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<150)
              INSERT INTO t SELECT x,x*10.0 FROM n;
              CREATE INDEX i ON t((b+0.0) DESC);
            }
            set root [db one {SELECT rootpage FROM sqlite_schema WHERE name='i'}]
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 1 $root
            db eval {CREATE TABLE x1(b,rowid,PRIMARY KEY(b DESC,rowid)) WITHOUT ROWID}
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 0 0
            do_execsql_test distort {UPDATE x1 SET b=-9999.0 WHERE rowid=75}
            do_execsql_test repair {
              SAVEPOINT s;DELETE FROM t WHERE a=75;
              SELECT count(*) FROM t INDEXED BY i;
              PRAGMA integrity_check;
            } {149 ok}
            do_execsql_test rollback {
              ROLLBACK TO s;RELEASE s;
              SELECT count(*) FROM t NOT INDEXED;
              SELECT count(*) FROM t INDEXED BY i;
              DELETE FROM t WHERE a=75;
              PRAGMA integrity_check;
            } {150 150 ok}
            reset_db
            do_execsql_test generated {
              CREATE TABLE t(a INTEGER PRIMARY KEY,b,c GENERATED ALWAYS AS(b*2) VIRTUAL);
              INSERT INTO t(a,b) VALUES(1,10),(2,20);
              CREATE INDEX i ON t(c);
            }
            set root [db one {SELECT rootpage FROM sqlite_schema WHERE name='i'}]
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 1 $root
            db eval {CREATE TABLE x1(c,rowid,PRIMARY KEY(c,rowid)) WITHOUT ROWID}
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 0 0
            do_execsql_test generated_repair {
              UPDATE x1 SET c=999 WHERE rowid=2;
              UPDATE t SET b=21 WHERE a=2;
              SELECT a,c FROM t INDEXED BY i ORDER BY a;
              PRAGMA integrity_check;
            } {1 20 2 42 ok}
            reset_db
            do_execsql_test ordinary {
              CREATE TABLE t(a INTEGER PRIMARY KEY,b);
              INSERT INTO t VALUES(1,10),(2,20);
              CREATE INDEX i ON t(b);
            }
            set root [db one {SELECT rootpage FROM sqlite_schema WHERE name='i'}]
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 1 $root
            db eval {CREATE TABLE x1(b,rowid,PRIMARY KEY(b,rowid)) WITHOUT ROWID}
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 0 0
            do_execsql_test missing {DELETE FROM x1 WHERE rowid=2}
            do_catchsql_test reject {DELETE FROM t WHERE a=2} {1 {database disk image is malformed}}
            do_execsql_test retained {SELECT a,b FROM t NOT INDEXED ORDER BY a} {1 10 2 20}
            do_execsql_test writable {
              PRAGMA writable_schema=1;DELETE FROM t WHERE a=2;
              SELECT a,b FROM t NOT INDEXED ORDER BY a;
              PRAGMA integrity_check;
            } {1 10 ok}
            reset_db
            do_execsql_test stable_setup {
              CREATE TABLE t(a INTEGER PRIMARY KEY,b REAL,d);
              INSERT INTO t VALUES(1,10,1),(2,20,1);
              CREATE INDEX i ON t(d,b+0.0);
            }
            set root [db one {SELECT rootpage FROM sqlite_schema WHERE name='i'}]
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 1 $root
            db eval {CREATE TABLE x1(d,b,rowid,PRIMARY KEY(d,b,rowid)) WITHOUT ROWID}
            sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 0 0
            do_execsql_test wrong_stable_key {UPDATE x1 SET d=99 WHERE rowid=2}
            do_catchsql_test reject_stable {DELETE FROM t WHERE a=2} {1 {database disk image is malformed}}
            do_execsql_test stable_retained {
              SELECT a,b,d FROM t NOT INDEXED ORDER BY a;
              REINDEX;PRAGMA integrity_check;
            } {1 10.0 1 2 20.0 1 ok}
            finish_test
            """;
        fixture=fixture.Replace("reset_db\n","reset_db\ndb eval {PRAGMA synchronous="+mode+";PRAGMA cache_size=1}\n",StringComparison.Ordinal);
        foreach(string backend in new[]{"native","puma"})
            Check(Run(fixture,backend,sourceFileName:"expridx1.test"),15);
    }

    [Test]
    public void ImposterControlDoesNotEnableAnUnreviewedSource()
    {
        var events=Run("do_test rejected {catch {sqlite3_test_control SQLITE_TESTCTRL_IMPOSTER db main 1 2}} 1;finish_test",
            "puma",allowUnsupported:true);
        Assert.That(events.Count(e=>e.GetProperty("kind").GetString()=="unsupported"),Is.EqualTo(1));
    }

    private static void Check(JsonElement[] events,int expected)
    {
        var assertions=events.Where(e=>e.GetProperty("kind").GetString()=="assertion-end").ToArray();
        Assert.That(assertions,Has.Length.EqualTo(expected));
        Assert.That(assertions.Where(e=>e.GetProperty("status").GetString()!="passed").Select(e=>e.GetProperty("id").GetString()),Is.Empty);
    }
}
