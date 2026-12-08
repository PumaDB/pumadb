extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19LeftViewFlattenTests
{
    [TestCase(Durability.Normal, TestName = "M19Equivalent[join2-12.2.1:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[join2-12.2.1:Full]")]
    public void OriginalViewUsesPrimaryKeyWithoutMaterializingAnAutomaticIndex(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INTEGER PRIMARY KEY);" +
                "WITH RECURSIVE c(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM c WHERE n<100) INSERT INTO t1 SELECT n FROM c;" +
                "CREATE VIEW t2(b) AS SELECT a FROM t1");
            const string sql = "SELECT * FROM t1 LEFT JOIN t2 ON a=b LIMIT 10 OFFSET 98";
            string[] original = ["SCAN t1", "SEARCH t1 USING INTEGER PRIMARY KEY (rowid=?) LEFT-JOIN"];
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Is.EqualTo(original));
            Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var nativeStatement), Is.EqualTo(raw.SQLITE_OK));
            using (nativeStatement)
            {
                foreach (long value in new[] { 99L, 100L })
                {
                    Assert.That(raw.sqlite3_step(nativeStatement), Is.EqualTo(raw.SQLITE_ROW));
                    Assert.That(raw.sqlite3_column_int64(nativeStatement, 0), Is.EqualTo(value));
                    Assert.That(raw.sqlite3_column_int64(nativeStatement, 1), Is.EqualTo(value));
                }
                Assert.That(raw.sqlite3_step(nativeStatement), Is.EqualTo(raw.SQLITE_DONE));
                Assert.That(raw.sqlite3_stmt_status(nativeStatement, raw.SQLITE_STMTSTATUS_VM_STEP, 0), Is.LessThanOrEqualTo(2000), "Original native instruction bound");
            }
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Is.EqualTo(original), "Original join2-12.3 graph");
            Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(new[] { "a", "b" }));
            for (int repeat = 0; repeat < 3; repeat++)
            {
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero, "Reuse the physical key");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(101));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (repeat == 0) Both("SAVEPOINT s;INSERT INTO t1 VALUES(101)");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            db.DisableTestOptimizations(Database.TestOptimizations.QueryFlattener);
            using var unflattened = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(unflattened), "ordered");
            Assert.That(unflattened.GetStatus(StatementStatus.AutomaticIndexRows), Is.GreaterThan(0), "The disabled control executes the original materialized path");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        string[] sql =
        [
            "SELECT o.a,v.b,v.c FROM t o LEFT JOIN v ON o.a=v.b ORDER BY o.a",
            "SELECT t.a,v.b,v.c FROM t LEFT JOIN v ON t.a=v.b ORDER BY t.a",
            "SELECT t.a,v.b,v.c FROM t LEFT JOIN v ON t.a=v.b WHERE v.c IS NULL ORDER BY t.a",
            "SELECT t.a,v.b,v.c FROM t LEFT JOIN v ON t.a=v.b AND v.c IS NOT NULL ORDER BY t.a",
            "SELECT t.a,q.b FROM t LEFT JOIN (SELECT a AS b FROM t WHERE c IS NULL) q ON t.a=q.b ORDER BY t.a",
            "SELECT t.a,q.b FROM t LEFT JOIN (SELECT a AS b FROM t WHERE a<3) q USING(b) ORDER BY t.a",
            "SELECT t.a,v.c,w.c FROM t LEFT JOIN v ON t.a=v.b LEFT JOIN v AS w ON t.a=w.b ORDER BY t.a",
            "SELECT t.a,q.a,q.g FROM t LEFT JOIN (SELECT a,g FROM generated WHERE a<3) q ON t.a=q.a ORDER BY t.a",
            "SELECT t.a,q.r FROM t LEFT JOIN (SELECT rowid AS r FROM shadow) q ON t.a=q.r ORDER BY t.a,q.r",
            // Expressions, constants and join/limit boundaries need their original NULL-extension owner.
            "SELECT t.a,q.b,q.c FROM t LEFT JOIN (SELECT a AS b,coalesce(c,'fallback') AS c FROM t WHERE a<3) q ON t.a=q.b ORDER BY t.a",
            "SELECT t.a,q.b,q.k FROM t LEFT JOIN (SELECT a AS b,1 AS k FROM t WHERE a<3) q ON t.a=q.b ORDER BY t.a",
            "SELECT t.a,q.b FROM t LEFT JOIN (SELECT a AS b FROM t LIMIT 1) q ON t.a=q.b ORDER BY t.a",
            "SELECT t.a,q.b FROM t LEFT JOIN (SELECT x.a AS b FROM t x JOIN t y ON x.a=y.a WHERE x.a<3) q ON t.a=q.b ORDER BY t.a",
            "SELECT DISTINCT t.a,v.c FROM t LEFT JOIN v ON t.a=v.b ORDER BY t.a",
            "SELECT t.a,v.b FROM t RIGHT JOIN v ON t.a=v.b ORDER BY t.a,v.b",
            "SELECT t.a,v.b FROM t FULL JOIN v ON t.a=v.b ORDER BY t.a,v.b"
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        for (int i = 0; i < sql.Length; i++)
            yield return new TestCaseData(sql[i], mode).SetName($"M19LeftView[{i}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void NullExtensionFiltersAliasesAndFallbackBoundariesMatchSQLite(string sql, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a INTEGER PRIMARY KEY,b,c TEXT COLLATE nocase);INSERT INTO t VALUES(1,1,'a'),(2,2,NULL),(3,3,'B'),(4,4,NULL);" +
                "CREATE VIEW v(b,c) AS SELECT a,c FROM t WHERE a<3;" +
                "CREATE TABLE generated(a INTEGER PRIMARY KEY,g AS(coalesce(a,0)+10));INSERT INTO generated(a) VALUES(1),(3);" +
                "CREATE TABLE shadow(a INTEGER PRIMARY KEY,rowid);INSERT INTO shadow VALUES(1,3),(2,3)");
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (repeat == 0) Both("SAVEPOINT s;UPDATE t SET c='changed' WHERE a=2;DELETE FROM generated WHERE a=1");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
