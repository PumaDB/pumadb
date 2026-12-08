extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CteMaterializationPlanTests
{
    private static IEnumerable<TestCaseData> OriginalCases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19CteMaterializationPlanTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(OriginalCases))]
    public void OriginalCtePlansRetainTheirRowsAndMaterializationWork(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-with6-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new()
                { Storage = new() { Durability = durability }, QueryMemoryBytes = 1024 });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            string id = item.GetProperty("id").GetString()!;
            string sql = item.GetProperty("sql").GetString()!;
            string setup = item.GetProperty("setupSql").GetString()!;
            string originalPlan = item.TryGetProperty("originalPlan", out var graph) ? graph.GetString()! : "";
            void Both(string text) { db.Execute(text); Execute(native, text); }
            Both(setup);
            if (id == "where-30.1")
            {
                // Same retained CTE chain as with6-400, with the original
                // nonrecursive WITH spelling and top-level SCAN assertion.
                // Keep its native golden instead of comparing graph nesting.
                string command = item.GetProperty("originalCommand").GetString()!;
                Assert.That(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(command))),
                    Is.EqualTo(item.GetProperty("commandSha256").GetString()));
                M19TclAdapterTests.Run("do_test where-30.1 {" + command + "} {" + item.GetProperty("originalExpected").GetString() + "}\nfinish_test\n", "native");
            }
            else if (id == "with6-410")
            {
                // The native optimizer toggle is test-only. Exercise its
                // original C helper in testfixture, rather than inventing a
                // managed setting or changing the original plan golden.
                M19TclAdapterTests.Run("db eval {" + setup + "}\noptimization_control db order-by-subquery off\n" +
                    "do_eqp_test plan {" + sql + "} {\n" + originalPlan + "\n}\nfinish_test", "native");
            }
            else Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(originalPlan)), id);
            Check(sql);

            int managedCalls = 0, nativeCalls = 0;
            using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
            native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
            if (id is "with6-101" or "with6-111" or "with6-121")
            {
                Check(sql.Replace("VALUES(0),(1)", "VALUES(observe(0)),(observe(1))"));
                Assert.That(nativeCalls, Is.EqualTo(2));
                Assert.That(managedCalls, Is.EqualTo(2));
            }
            else if (id is "with6-131" or "with6-141" or "with6-151")
            {
                Check(sql.Replace("SELECT x FROM c LIMIT", "SELECT observe(x) AS x FROM c LIMIT"));
                Assert.That(nativeCalls, Is.EqualTo(6));
                Assert.That(managedCalls, Is.EqualTo(6));
            }
            else if (id is "with6-161" or "with6-171")
            {
                Check(sql.Replace("VALUES(0),(1)", "VALUES(observe(0)),(observe(1))"));
                Assert.That(nativeCalls, Is.EqualTo(id == "with6-161" ? 2 : 6));
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
            }
            else if (id == "with6-211")
            {
                Both("DROP VIEW t2;CREATE VIEW t2(y) AS WITH c(z) AS NOT MATERIALIZED " +
                    "(VALUES(observe(4)),(observe(5)),(observe(6))) SELECT c1.z+c2.z*100+t1.x*10000 " +
                    "FROM t1,(SELECT z FROM c LIMIT 5) c1,(SELECT z FROM c LIMIT 5) c2");
                Check(sql);
                Assert.That(nativeCalls, Is.EqualTo(6));
                Assert.That(managedCalls, Is.EqualTo(6));
            }
            else if (id is "with6-311" or "with6-321" or "with6-331")
            {
                Both("INSERT INTO t2 VALUES(1,NULL,10),(2,8,11);INSERT INTO t3 VALUES(9,NULL,12),(10,8,13)");
                using var statement = db.Prepare(sql).Statement!;
                var expected = Query(native, sql);
                // Four b=8 matches and four unmatched rows, including each
                // side's NULL (NULL does not equal NULL in USING).
                Assert.That(expected, Has.Length.EqualTo(8));
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(32));
                statement.Reset();
                Compare.Rows(expected, Read(statement), "ordered");
            }
            else
            {
                Both("WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<35) " +
                    "INSERT INTO raw SELECT 'country'||(x/12),date('2020-01-01','+'||(x%12)||' days')," +
                    "x%12+1,CASE WHEN x%12=5 THEN -1 ELSE x%4+1 END FROM n");
                using var statement = db.Prepare(sql).Statement!;
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                Assert.That(plan.Any(p => p.StartsWith("SEARCH raw ", StringComparison.Ordinal) && p.Contains("INDEX")), Is.True);
                Assert.That(plan.Any(p => p.Contains("AUTOMATIC COVERING INDEX")), Is.True);
                var expected = Query(native, sql);
                Assert.That(expected, Is.Not.Empty);
                Compare.Rows(expected, Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.GreaterThan(0));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(2000));
                statement.Reset();
                Compare.Rows(expected, Read(statement), "multiset");
                if (id == "where-30.1")
                {
                    long previousWork = 0;
                    foreach (int population in new[] { 128, 1024 })
                    {
                        Both("SAVEPOINT growth;DELETE FROM raw;" +
                            "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<" + (population - 1) + ") " +
                            "INSERT INTO raw SELECT 'country'||(x/16),date('2020-01-01','+'||(x%16)||' days')," +
                            "x%16+1,CASE WHEN x%16=5 THEN -1 ELSE x%4+1 END FROM n");
                        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                        statement.GetStatus(StatementStatus.AutomaticIndexRows, true);
                        statement.GetStatus(StatementStatus.FullScanSteps, true);
                        long work = 0;
                        db.SetProgressHandler(1, () => { work++; return false; });
                        Cell[][] actual;
                        try { actual = Read(statement); }
                        finally { db.SetProgressHandler(0, null); }
                        Compare.Rows(Query(native, sql), actual, "multiset");
                        Assert.That(actual, Is.Not.Empty);
                        Assert.That(work, Is.LessThan(population * 150L), "Materialized CTE inputs must not rescan for every output row");
                        if (previousWork != 0) Assert.That(work, Is.LessThan(previousWork * 20));
                        previousWork = work;
                        Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Positive);
                        Both("ROLLBACK TO growth;RELEASE growth");
                    }
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    Compare.Rows(expected, Read(statement), "multiset");
                }
            }
            Check("PRAGMA integrity_check");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");

            void Check(string text) => Compare.Rows(Query(native, text),
                db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(1024)]
    [TestCase(2 * 1024 * 1024)]
    public void InnerDerivedStoresSurviveIndependentReadersAndResetWithinTheirOwnExecution(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        int calls = 0;
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { calls++; context.SetResult(args[0]); });
        native.CreateFunction("observe", (long x) => x);
        const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT x.a,y.b FROM t x CROSS JOIN " +
            "(SELECT observe(a) b,zeroblob(2048) pad FROM t LIMIT 5) y";
        var expected = Query(native, sql);
        using var first = db.Prepare(sql).Statement!;
        using var second = db.Prepare(sql).Statement!;
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(calls, Is.EqualTo(3));
        Assert.That(second.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(calls, Is.EqualTo(6));
        first.Reset();
        Compare.Rows(expected, Read(first), "ordered");
        Assert.That(calls, Is.EqualTo(9));
        Compare.Rows(expected[1..], Read(second), "ordered");
        Assert.That(calls, Is.EqualTo(9));
        if (budget == 1024) Assert.That(first.GetStatus(StatementStatus.SpillBytes), Is.GreaterThan(0));
        db.Execute("SAVEPOINT s;INSERT INTO t VALUES(4)"); Execute(native, "SAVEPOINT s;INSERT INTO t VALUES(4)");
        first.Reset(); Compare.Rows(Query(native, sql), Read(first), "ordered");
        Assert.That(calls, Is.EqualTo(13));
        db.Execute("ROLLBACK TO s;RELEASE s"); Execute(native, "ROLLBACK TO s;RELEASE s");
        first.Reset(); Compare.Rows(Query(native, sql), Read(first), "ordered");
        Assert.That(calls, Is.EqualTo(16));
    }

    [TestCase("WITH c(x) AS NOT MATERIALIZED(VALUES(1),(2)) SELECT a.x,b.x FROM c a,c b WHERE a.x=1 AND b.x=2")]
    [TestCase("SELECT * FROM (WITH c(x) AS NOT MATERIALIZED(VALUES(1),(2)) SELECT * FROM c LIMIT 5) a, " +
        "(WITH c(x) AS NOT MATERIALIZED(VALUES(10),(20)) SELECT * FROM c LIMIT 5) b")]
    [TestCase("WITH c(x) AS NOT MATERIALIZED(VALUES(1),(2)) SELECT a.x,b.x FROM c a LEFT JOIN " +
        "(SELECT x FROM c LIMIT 1) b ON a.x=b.x ORDER BY a.x")]
    public void CteOwnersRespectShadowingPredicatesAndNullExtension(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase("SELECT y.a FROM t x CROSS JOIN (SELECT a FROM t LIMIT 5) y")]
    [TestCase("WITH c(x) AS MATERIALIZED(SELECT a FROM t) SELECT x AS a FROM c")]
    [TestCase("WITH c(x) AS NOT MATERIALIZED(SELECT a FROM t LIMIT 5) SELECT y.x AS a FROM c x,c y")]
    public void MaterializationPreservesColumnOriginMetadata(string sql)
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(a INTEGER);INSERT INTO t VALUES(1),(2)");
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.GetColumnMetadata(0), Is.EqualTo(new ColumnMetadata("a", "INTEGER", "main", "t", "a")));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetColumnMetadata(0), Is.EqualTo(new ColumnMetadata("a", "INTEGER", "main", "t", "a")));
        statement.Reset();
        Assert.That(statement.GetDeclaredType(0), Is.EqualTo("INTEGER"));
    }

    internal static Cell[][] Read(Statement statement)
    {
        var rows = new List<Cell[]>(); ResultCode code;
        while ((code = statement.Step()) == ResultCode.Row)
            rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
        Assert.That(code, Is.EqualTo(ResultCode.Done), statement.Database.LastError?.Message);
        return rows.ToArray();
    }
}
