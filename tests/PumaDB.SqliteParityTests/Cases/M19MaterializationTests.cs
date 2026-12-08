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
internal sealed class M19MaterializationTests
{
    [TestCase("")]
    [TestCase("MATERIALIZED")]
    [TestCase("NOT MATERIALIZED")]
    public void RepeatedValuesCteSharesOneMaterializationEvenWithANotMaterializedHint(string hint)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
        string sql=$"WITH c(x) AS {hint} (VALUES(observe(0)),(observe(1))) SELECT c1.x||c2.x||c3.x FROM c c1,c c2,c c3";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(nativeCalls,Is.EqualTo(2));Assert.That(managedCalls,Is.EqualTo(2));
    }

    [TestCase("",-1,6,6)]
    [TestCase("MATERIALIZED",-1,6,6)]
    [TestCase("NOT MATERIALIZED",-1,6,6)]
    [TestCase("NOT MATERIALIZED",1,5,3)]
    public void InnerLimitInputsAreComputedOnceAndTheFirstInputCanStopEarly(string hint,int limit,int expectedCalls,int managedExpected)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
        string sql=$"WITH c(x) AS {hint} (VALUES(0),(1)) SELECT c1.x||c2.x||c3.x FROM "+
            "(SELECT observe(x) AS x FROM c LIMIT 5) c1 CROSS JOIN "+
            "(SELECT observe(x) AS x FROM c LIMIT 6) c2 CROSS JOIN "+
            "(SELECT observe(x) AS x FROM c LIMIT 7) c3 LIMIT "+limit;
        var expected=Query(native,sql);
        Assert.That(nativeCalls,Is.EqualTo(expectedCalls));
        using var statement=db.Prepare(sql).Statement!;
        for(int pass=0;pass<2;pass++)
        {
            managedCalls=0;var actual=new List<Cell[]>();ResultCode code;
            while((code=statement.Step())==ResultCode.Row)actual.Add([CellValue(statement.CopyValue(0))]);
            Assert.That(code,Is.EqualTo(ResultCode.Done));Compare.Rows(expected,actual.ToArray(),"ordered");
            // Retain PumaDB's cheaper streaming LIMIT 1: one row per input,
            // versus SQLite eagerly filling its two inner materializations.
            Assert.That(managedCalls,Is.EqualTo(managedExpected));statement.Reset();
        }
    }

    [TestCase("",2)]
    [TestCase("MATERIALIZED",2)]
    [TestCase("NOT MATERIALIZED",6)]
    public void NoncorrelatedCteReuseDoesNotDependOnTheConsumersOuterRow(string hint,int expectedCalls)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
        string sql=$"WITH c(x) AS {hint} (VALUES(observe(0)),(observe(1))) "+
            "SELECT c2.x+100*(SELECT sum(x+1) FROM c WHERE c.x<=c2.x) FROM c c2 WHERE c2.x<10";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(nativeCalls,Is.EqualTo(expectedCalls));Assert.That(managedCalls,Is.EqualTo(expectedCalls));
    }

    [Test]
    public void CorrelatedDefinitionsKeepSeparateOwnersForEachActualOuterRow()
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        int managedCalls=0,nativeCalls=0;
        using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
        native.CreateFunction("observe",(long value)=>{nativeCalls++;return value;});
        const string setup="CREATE TABLE t(x);INSERT INTO t VALUES(1),(2),(3)";
        db.Execute(setup);Execute(native,setup);
        const string sql="SELECT x,(WITH c(y) AS MATERIALIZED (VALUES(observe(x))) "+
            "SELECT c1.y+c2.y FROM c c1,c c2) FROM t ORDER BY x";
        Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        // Native materializes each correlated alias; PumaDB already shares
        // within the same outer row. The three distinct contexts stay separate.
        Assert.That(nativeCalls,Is.EqualTo(6));Assert.That(managedCalls,Is.EqualTo(3));
    }

    private static IEnumerable<TestCaseData> OriginalCases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/with1.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(OriginalCases))]
    public void OriginalCteAndViewMaterializationsRetainNativeGoldensAndRealWork(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-materialization-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            void Both(string sql) { db.Execute(sql); Execute(native, sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "multiset");
            Both(item.GetProperty("setupSql").GetString()!);
            string original = item.GetProperty("sql").GetString()!;
            if (item.GetProperty("id").GetString() == "with1-19.1b")
            {
                Assert.That(Words(NativeGraph(native, original)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
                Both("SAVEPOINT s"); Both(original);
                Check("SELECT * FROM t1"); Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Assert.That(db.Query("SELECT x FROM t1")[0][0].Integer, Is.EqualTo(200));
                Both("ROLLBACK TO s;RELEASE s");
                Assert.That(db.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.Zero);
                int managedCalls = 0, nativeCalls = 0;
                using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
                native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
                Both(original.Replace("values(100)", "values(observe(100))"));
                Assert.That(nativeCalls, Is.EqualTo(1)); Assert.That(managedCalls, Is.EqualTo(1));
                Check("SELECT * FROM t1"); Check("SELECT changes(),total_changes(),last_insert_rowid()");
            }
            else
            {
                Assert.That(Query(native, "EXPLAIN " + original).Any(r => r[1].ToValue() as string == "OpenDup"), Is.True);
                Check(original);
                Both("INSERT INTO t1 VALUES(1,9,1),(4,6,1),(2,8,2),(5,5,2),(3,7,3),(6,4,3)");
                using var statement = db.Prepare(original).Statement!;
                var rows = new List<Cell[]>(); ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                    rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
                Assert.That(code, Is.EqualTo(ResultCode.Done));
                Compare.Rows(Query(native, original), rows.ToArray(), "multiset");
                Assert.That(rows, Has.Count.EqualTo(27));
                // Six base inputs once, then 3 + 9 + 27 materialized reads.
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(45));
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(1024)]
    [TestCase(2 * 1024 * 1024)]
    public void RepeatedAggregateViewsShareOneExecutionOwnedMaterialization(int budget)
    {
        // with1-24.1: OpenDup means separate readers of one materialization,
        // not repeated evaluation of the aggregate for every joined alias.
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:");
        native.Open();
        int managedCalls = 0, nativeCalls = 0;
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
        native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
        const string setup = "CREATE TABLE t1(a,b,c,pad);" +
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<6) INSERT INTO t1 SELECT x,10-x,x%3,zeroblob(2048) FROM n;" +
            "CREATE VIEW v1 AS SELECT max(observe(a)) AS a,min(b) AS b,max(pad) AS pad FROM t1 GROUP BY c";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT * FROM v1 AS aa,v1 AS bb,v1 AS cc";
        var expected = Query(native, sql);
        Assert.That(nativeCalls, Is.EqualTo(6));
        using var statement = db.Prepare(sql).Statement!;
        Check();
        statement.Reset();
        Check();
        db.Execute("SAVEPOINT s;INSERT INTO t1 VALUES(10,0,1,zeroblob(2048))");
        Execute(native, "SAVEPOINT s;INSERT INTO t1 VALUES(10,0,1,zeroblob(2048))");
        expected = Query(native, sql); statement.Reset(); Check(7);
        db.Execute("ROLLBACK TO s;RELEASE s"); Execute(native, "ROLLBACK TO s;RELEASE s");
        expected = Query(native, sql); statement.Reset(); Check();

        void Check(int inputRows = 6)
        {
            managedCalls = 0;
            var actual = new List<Cell[]>(); ResultCode result;
            while ((result = statement.Step()) == ResultCode.Row)
                actual.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
            Assert.That(result, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
            Compare.Rows(expected, actual.ToArray(), "multiset");
            Assert.That(actual, Has.Count.EqualTo(27));
            Assert.That(managedCalls, Is.EqualTo(inputRows));
            if (budget == 1024) Assert.That(statement.GetStatus(StatementStatus.SpillBytes), Is.GreaterThan(0));
        }
    }

    [TestCase("SELECT * FROM v AS aa,v AS bb WHERE aa.a>3 AND bb.a<6")]
    [TestCase("SELECT * FROM main.v AS aa,aux.v AS bb,aux.v AS cc,main.v AS dd")]
    [TestCase("SELECT * FROM v AS aa LEFT JOIN v AS bb ON aa.a=bb.a+1")]
    [TestCase("SELECT * FROM v AS aa CROSS JOIN v AS bb LIMIT 2 OFFSET 1")]
    public void ViewReuseRetainsSchemaIdentityPredicateBoundariesAndJoinSemantics(string sql)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        int managedCalls = 0, nativeCalls = 0;
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
        native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
        const string setup = "CREATE TABLE t(a,g);INSERT INTO t VALUES(1,1),(4,1),(2,2),(5,2),(3,3),(6,3);" +
            "CREATE VIEW v AS SELECT max(observe(a)) AS a FROM t GROUP BY g;" +
            "ATTACH ':memory:' AS aux;CREATE TABLE aux.t(a,g);INSERT INTO aux.t VALUES(10,1),(20,1),(30,2),(40,2);" +
            "CREATE VIEW aux.v AS SELECT max(observe(a)) AS a FROM t GROUP BY g";
        db.Execute(setup); Execute(native, setup);
        var expected = Query(native, sql);
        Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "multiset");
        Assert.That(managedCalls, Is.EqualTo(nativeCalls));
    }

    [Test]
    public void MaterializedViewReadersAreIndependentAcrossActiveStatementsAndReset()
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = 1024 });
        int calls = 0;
        using var callback = db.RegisterScalar("observe", 1, (context, args) => { calls++; context.SetResult(args[0]); });
        db.Execute("CREATE TABLE t(a,g);INSERT INTO t VALUES(1,1),(4,1),(2,2),(5,2),(3,3),(6,3);" +
            "CREATE VIEW v AS SELECT max(observe(a)) AS a,zeroblob(2048) AS pad FROM t GROUP BY g");
        const string sql = "SELECT aa.a,bb.a FROM v aa,v bb";
        using var first = db.Prepare(sql).Statement!;
        using var second = db.Prepare(sql).Statement!;
        var rows1 = new List<Cell[]>(); var rows2 = new List<Cell[]>();
        Read(first, rows1); Assert.That(calls, Is.EqualTo(6));
        Read(second, rows2); Assert.That(calls, Is.EqualTo(12));
        first.Reset(); rows1.Clear();
        Read(first, rows1); Assert.That(calls, Is.EqualTo(18));
        while (Read(second, rows2)) { }
        while (Read(first, rows1)) { }
        Assert.That(rows1, Has.Count.EqualTo(9));
        Compare.Rows(rows1.ToArray(), rows2.ToArray(), "ordered");
        Assert.That(calls, Is.EqualTo(18));

        static bool Read(Statement statement, List<Cell[]> rows)
        {
            ResultCode code = statement.Step();
            Assert.That(code, Is.AnyOf(ResultCode.Row, ResultCode.Done));
            if (code == ResultCode.Done) return false;
            rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
            return true;
        }
    }
}
