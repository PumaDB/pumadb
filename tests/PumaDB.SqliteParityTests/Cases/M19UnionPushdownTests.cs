extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UnionPushdownTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/pushdown.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalCompoundGraphsRetainTheirNativeGoldenAndManagedWork(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!, sql = item.GetProperty("sql").GetString()!;
        WithDatabases(mode, (db, native) =>
        {
            string setup = item.GetProperty("setupSql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 0; pass != 2; pass++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                string[] plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                if (id == "pushdown-3.8")
                {
                    Assert.That(plan.Count(p => p.StartsWith("COUNT B-TREE CELLS", StringComparison.Ordinal)), Is.EqualTo(2));
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                }
                else
                {
                    string bounds = id == "pushdown-3.6" ? "PRIMARY KEY (a=? AND b=?)" : "(w=? AND x=? AND y>? AND y<?)";
                    Assert.That(plan.Count(p => p.StartsWith("SEARCH t", StringComparison.Ordinal) && p.Contains(bounds, StringComparison.Ordinal)), Is.EqualTo(2));
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.EqualTo(id == "pushdown-3.6" ? 2 : 3),
                        "Only the two output rows or one three-row membership input are scanned; the IN input is shared across arms");
                }
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            foreach (string check in new[] { "PRAGMA integrity_check", "SELECT changes(),total_changes(),last_insert_rowid()" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
        // The original membership fixture is empty. Preserve it above, then
        // run the separately labelled populated/reset/rollback companion.
        if (id == "pushdown-3.6") UnusedCompoundAffinitiesDoNotPreventCompositeKeyPushdown(mode);
        else if (id == "pushdown-3.8") CountOfUnionUsesPageCountsAndPreservesDistinctLimitAndMaterializationFences(mode);
        else PureMembershipPushesAllCompositeIndexFieldsAndResetsItsInputs(id.EndsWith(".1", StringComparison.Ordinal) ? "cte" : id.EndsWith(".2", StringComparison.Ordinal) ? "view" : "table", mode);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void UnusedCompoundAffinitiesDoNotPreventCompositeKeyPushdown(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INT,b INT,c TEXT,PRIMARY KEY(a,b)) WITHOUT ROWID;" +
                "CREATE TABLE t2(a INT,b INT,c TEXT,PRIMARY KEY(a,b)) WITHOUT ROWID;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                "INSERT INTO t1 SELECT x,x*100,printf('value-%d',x) FROM n;INSERT INTO t2 SELECT * FROM t1;" +
                "CREATE VIEW v3 AS SELECT a,b,c FROM t1 UNION ALL SELECT a,b,'xyz' FROM t2");
            const string sql = "SELECT * FROM v3 WHERE a=?1 AND b=?1*100";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long key in new long[] { 2, 2048, 3000, 1, 2 })
            {
                statement.Bind(1, key);
                string[] searches = statement.GetQueryPlan().Where(p => p.Detail.StartsWith("SEARCH t", StringComparison.Ordinal)).Select(p => p.Detail).ToArray();
                Assert.That(searches, Has.Length.EqualTo(2));
                Assert.That(searches.All(p => p.Contains("PRIMARY KEY (a=? AND b=?)", StringComparison.Ordinal)), Is.True);
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = key }), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(2));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            // Filtering the incompatible output still needs the compound's
            // original affinity, even when a different term can be pushed.
            foreach (string predicate in new[] { "a=2 AND c=0", "a=2 AND c='xyz'", "a=2 AND c='value-2'", "c IS NULL" })
                Check("SELECT * FROM v3 WHERE " + predicate);
            Both("SAVEPOINT s;DELETE FROM t1 WHERE a=2");
            Check("SELECT * FROM v3 WHERE a=2 AND b=200");
            Both("ROLLBACK TO s;RELEASE s");
            Check("SELECT * FROM v3 WHERE a=2 AND b=200");
            Check("PRAGMA integrity_check");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase("table", Durability.Normal), TestCase("table", Durability.Full)]
    [TestCase("view", Durability.Normal), TestCase("view", Durability.Full)]
    [TestCase("cte", Durability.Normal), TestCase("cte", Durability.Full)]
    public void PureMembershipPushesAllCompositeIndexFieldsAndResetsItsInputs(string kind, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t01(w,x,y,z);CREATE TABLE t02(w,x,y,z);" +
                "CREATE VIEW t0(w,x,y,z) AS SELECT w,x,y,z FROM t01 UNION ALL SELECT w,x,y,z FROM t02;" +
                "CREATE INDEX t01x ON t01(w,x,y);CREATE INDEX t02x ON t02(w,x,y);" +
                "CREATE VIEW v1(k) AS VALUES(77),(88),(99);CREATE TABLE k1(k);INSERT INTO k1 SELECT * FROM v1");
            string sql = (kind == "cte" ? "WITH k(n) AS(VALUES(77),(88),(99)) " : "") +
                "SELECT max(z) FROM t0 WHERE w=?1 AND x IN " + (kind == "cte" ? "k" : kind == "view" ? "v1" : "k1") + " AND y BETWEEN 44 AND 55";
            using var statement = db.Prepare(sql).Statement!;
            Run(123);
            Both("SAVEPOINT s;WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<8192) " +
                "INSERT INTO t01 SELECT 123,x%128,x%100,x FROM n;INSERT INTO t02 SELECT w,x,y,-z FROM t01;" +
                "INSERT INTO t01 VALUES(123,77,44,NULL),(123,NULL,44,9000),(123,77,NULL,9001),(124,77,44,9999)");
            foreach (long key in new long[] { 123, 124, 999, 123 }) Run(key);
            if (kind == "table")
            {
                Both("DELETE FROM k1;INSERT INTO k1 VALUES(77),(77),(NULL)"); Run(123);
                Both("DELETE FROM k1"); Run(123);
            }
            Both("ROLLBACK TO s;RELEASE s"); Run(123);
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Run(long key)
            {
                statement.Bind(1, key);
                var searches = statement.GetQueryPlan().Where(p => p.Detail.StartsWith("SEARCH t0", StringComparison.Ordinal)).ToArray();
                Assert.That(searches, Has.Length.EqualTo(2));
                Assert.That(searches.All(p => p.Detail.Contains("(w=? AND x=? AND y>? AND y<?)", StringComparison.Ordinal)), Is.True,
                    string.Join('\n', searches.Select(p => p.Detail)));
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = key }), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThan(200), "Only bounded matches reach the outer aggregate");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CountOfUnionUsesPageCountsAndPreservesDistinctLimitAndMaterializationFences(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INTEGER PRIMARY KEY,b);CREATE TABLE t2(a INT PRIMARY KEY,b) WITHOUT ROWID;" +
                "CREATE VIEW v AS SELECT a,b FROM t1 UNION ALL SELECT a,'constant' FROM t2;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096) INSERT INTO t1 SELECT x,zeroblob(512) FROM n;" +
                "INSERT INTO t2 SELECT * FROM t1");
            using var statement = db.Prepare("SELECT count(*) FROM v").Statement!;
            Run(); Both("SAVEPOINT s;DELETE FROM t1 WHERE a>2048;INSERT INTO t2 VALUES(9999,NULL)"); Run();
            Both("ROLLBACK TO s;RELEASE s"); Run();
            foreach (string sql in new[]
            {
                "SELECT count(*) FROM (SELECT DISTINCT b FROM t1 UNION ALL SELECT b FROM t2)",
                "SELECT count(*) FROM (SELECT a FROM t1 UNION SELECT a FROM t2)",
                "SELECT count(*) FROM (SELECT a FROM t1 UNION ALL SELECT a FROM t2 LIMIT 3 OFFSET 2)",
                "SELECT count(*) FROM (SELECT a FROM t1 WHERE a<3 UNION ALL SELECT a FROM t2)",
                "SELECT count(*) FROM (SELECT count(*) FROM t1 UNION ALL SELECT count(*) FROM t2)",
                "SELECT count(b) FROM v", "SELECT count(*) FROM v WHERE a=1",
                "WITH c AS MATERIALIZED(SELECT a FROM t1 UNION ALL SELECT a FROM t2) SELECT count(*) FROM c"
            }) Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("seen", (long value) => { nativeCalls++; return value; });
            using var function = db.RegisterScalar("seen", 1, (context, arguments) => { managedCalls++; context.SetResult(arguments[0]); });
            foreach (string sql in new[]
            {
                "SELECT count(*) FROM (SELECT seen(a) FROM t1 UNION ALL SELECT seen(a) FROM t2)",
                "WITH c AS MATERIALIZED(SELECT seen(a) FROM t1 UNION ALL SELECT seen(a) FROM t2) SELECT count(*) FROM c"
            })
            {
                nativeCalls = managedCalls = 0;
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                Assert.That(nativeCalls, Is.EqualTo(sql.StartsWith("WITH", StringComparison.Ordinal) ? 8192 : 0));
            }
            void Run()
            {
                Assert.That(statement.GetQueryPlan().Count(p => p.Detail.StartsWith("COUNT B-TREE CELLS", StringComparison.Ordinal)), Is.EqualTo(2));
                int ticks = 0;
                db.SetProgressHandler(1, () => { ticks++; return false; });
                try { Compare.Rows(Query(native, "SELECT count(*) FROM v"), Read(statement), "ordered"); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(ticks, Is.LessThan(8192), "Page counting must not enumerate every input row");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void MembershipWithCallbacksOrOuterReferencesKeepsItsEvaluationBoundary(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a,b);CREATE TABLE t2(a,b);CREATE TABLE k(k);" +
                "INSERT INTO t1 VALUES(1,'a'),(2,'b'),(NULL,'c');INSERT INTO t2 VALUES(2,'d'),(3,'e');" +
                "INSERT INTO k VALUES(1),(2),(2),(NULL);CREATE VIEW v AS SELECT a,b FROM t1 UNION ALL SELECT a,b FROM t2";
            Execute(native, setup); db.Execute(setup);
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("seen", (object? value) => { nativeCalls++; return value; });
            using var function = db.RegisterScalar("seen", 1, (context, arguments) => { managedCalls++; context.SetResult(arguments[0]); });
            foreach (string sql in new[]
            {
                "SELECT a,b FROM v WHERE a IN(SELECT seen(k) FROM k) ORDER BY a,b",
                "SELECT a,b FROM v WHERE a IN(SELECT k FROM k WHERE k<=v.a) ORDER BY a,b"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                for (int pass = 0; pass != 2; pass++)
                {
                    nativeCalls = managedCalls = 0;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }
}
