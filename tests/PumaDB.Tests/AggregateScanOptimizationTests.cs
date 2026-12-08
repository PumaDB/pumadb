using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class AggregateScanOptimizationTests
{
    private sealed class CaptureArguments(List<SqlValue[]> rows):AggregateFunction
    {
        public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> arguments)
        {rows.Add(arguments.ToArray());_ = context.Database.Query("SELECT 17");}
        public override void Finish(FunctionContext context)=>context.SetResult(rows.Count);
    }

    [TestCase("INDEXED BY ti")][TestCase("NOT INDEXED")]
    public void ManagedAggregateArgumentsKeepAffinityOwnershipAndExecutionFrame(string access)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v REAL,s);CREATE INDEX ti ON t(v,s);INSERT INTO t VALUES(1,2,'a'),(2,4,'b'),(3,NULL,'c')");
        var captured=new List<SqlValue[]>();using var function=db.RegisterAggregate("capture",2,()=>new CaptureArguments(captured));
        using var statement=db.Prepare($"SELECT capture(v,s) FILTER(WHERE v IS NOT NULL) FROM t {access}").Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(2));statement.Reset();
        var retained=captured.ToArray();captured.Clear();
        db.Execute("UPDATE t SET v=v+10,s=s||'next'");
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();
        Assert.That(retained.Select(a=>a[0].Type),Is.All.EqualTo(StorageClass.Real));
        Assert.That(retained.Select(a=>a[0].Real).Order(),Is.EqualTo(new[]{2.0,4.0}));
        Assert.That(retained.Select(a=>a[1].GetText()).Order(),Is.EqualTo(new[]{"a","b"}));
        Assert.That(captured.Select(a=>a[0].Real).Order(),Is.EqualTo(new[]{12.0,14.0}));
        captured.Clear();db.Query($"SELECT capture(v+1,s||'!') FROM t {access} WHERE v IS NOT NULL");
        Assert.That(captured.Select(a=>a[0].Real).Order(),Is.EqualTo(new[]{13.0,15.0}));
        Assert.That(captured.Select(a=>a[1].GetText()).Order(),Is.EqualTo(new[]{"anext!","bnext!"}));
    }

    [TestCase("ASC", 1)] [TestCase("DESC", 1)]
    [TestCase("ASC", 32)] [TestCase("DESC", 32)]
    public void PureAggregateRangesFiltersAndGroupsMatchSqlite(string direction, int cachePages)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { CachePages = cachePages }, QueryMemoryBytes = 1024 });
        using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k,v REAL,p,s TEXT COLLATE NOCASE,payload);" +
            $"CREATE INDEX ti ON t(k {direction},v {direction},p,s);" +
            "INSERT INTO t VALUES" + string.Join(',', Enumerable.Range(1, 160).Select(i =>
                $"({i},{(i % 17 == 0 ? "NULL" : (i % 7).ToString())},{(i % 13 == 0 ? "NULL" : (i % 31 - 15).ToString())},0.25,'{(i % 2 == 0 ? "A" : "a")}',zeroblob(4500))")) + ";";
        db.Execute(setup); native.Execute(setup);
        string[] projections = [
            "count(*),count(v),sum(v),total(v),avg(v)",
            "id,k,median(v) FILTER(WHERE id%3=0),percentile_cont(v/7.0,p),count(*) FILTER(WHERE v IS NULL)",
            "sum(v+1),median(-v),percentile_disc(v,0.75)",
            "min(v),max(v),id,median(v)", // Keep the min/max representative-row path.
            "median(DISTINCT v),sum(v ORDER BY id DESC)" // Keep retaining aggregate paths.
        ];
        foreach (string access in new[] { "INDEXED BY ti", "NOT INDEXED" })
        foreach (string predicate in new[] { "1", "k=3", "k IS NULL", "k>=2 AND k<5", "k>3 AND k<=3", "k=3 AND v>-5 AND v<=7", "id>17 AND id<=91", "id=71", "id=900" })
        foreach (string projection in projections)
            Matches(db, native, $"SELECT {projection} FROM t {access} WHERE {predicate}");
        foreach (string projection in new[] { projections[0], projections[1], projections[2] })
        foreach (string predicate in new[] { "1", "k>=2 AND k<=5", "k IS NULL", "k>30" })
            // Align the scan direction before comparing the otherwise arbitrary
            // bare id: SQLite can reverse this index for the requested order.
            Matches(db, native, $"SELECT k,{projection} FROM t INDEXED BY ti WHERE {predicate} GROUP BY k ORDER BY k {direction}");
        Matches(db, native, "SELECT s,count(*),sum(v),median(v) FROM t GROUP BY s ORDER BY s");
        Matches(db, native, "SELECT u.k,(SELECT sum(v) FROM t WHERE t.k=u.k),(SELECT median(v) FROM t WHERE t.k=u.k) FROM (SELECT 1 k UNION ALL SELECT 6 UNION ALL SELECT NULL UNION ALL SELECT 90) u");
    }

    [Test]
    public void ParametersEmptyFractionsResetAndRetainedGroupsHaveExecutionOwnership()
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { CachePages = 1 } });
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k,v);CREATE INDEX ti ON t(k,v);" +
            "INSERT INTO t VALUES(1,1,10),(2,1,NULL),(3,2,30),(4,2,50),(5,3,70);";
        db.Execute(setup); native.Execute(setup);
        const string sql = "SELECT k,count(v),sum(v),percentile_cont(v,?2) FILTER(WHERE v>0) FROM t INDEXED BY ti WHERE k>=?1 GROUP BY k ORDER BY k";
        using var first = db.Prepare(sql).Statement!; using var second = db.Prepare(sql).Statement!;
        foreach (int lower in new[] { 1, 3, 99, 2 })
        {
            first.Bind(1, lower); first.Bind(2, 0.25); second.Bind(1, 2); second.Bind(2, 0.75);
            var rows = new List<SqlValue[]>(); ResultCode code;
            while ((code = first.Step()) == ResultCode.Row)
            {
                rows.Add(Enumerable.Range(0, first.ColumnCount).Select(first.CopyValue).ToArray());
                Assert.That(second.Step(), Is.AnyOf(ResultCode.Row, ResultCode.Done)); second.Reset();
            }
            Assert.That(code, Is.EqualTo(ResultCode.Done)); first.Reset();
            SqlEngineTests.AssertRows(native.Query(sql, NativeValue.From(lower), NativeValue.From(0.25)).Rows, rows);
        }
        Matches(db, native, "SELECT percentile_cont(v,'invalid'),count(*) FROM t WHERE k>99");
        Matches(db, native, "SELECT percentile_cont(v,'invalid') FILTER(WHERE 0),count(*) FROM t");
        using var invalid = db.Prepare("SELECT percentile_cont(v,'invalid') FROM t WHERE k=1").Statement!;
        Assert.That(invalid.Step(), Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void AggregateErrorsAndProgressRemainObservable()
    {
        bool interrupt = false; int steps = 0;
        using var db = Database.Open(":memory:", new() { ProgressInterval = 1, Progress = () => interrupt && ++steps > 10 });
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,p);CREATE INDEX ti ON t(k,v,p);" +
            "INSERT INTO t VALUES(1,1,9223372036854775807,0.25),(2,1,1,0.5),(3,2,'bad',0.25),(4,3,1e999,0.25);";
        db.Execute(setup); native.Execute(setup);
        foreach (string sql in new[] { "SELECT sum(v) FROM t WHERE k=1", "SELECT median(v) FROM t WHERE k=2", "SELECT median(v) FROM t WHERE k=3", "SELECT percentile_cont(v,p) FROM t WHERE k=1" })
        {
            using var statement = db.Prepare(sql).Statement!;
            Assert.That((int)statement.Step(), Is.EqualTo(native.Query(sql).ResultCode), sql);
        }
        db.Execute("DELETE FROM t;INSERT INTO t(k,v,p) VALUES" + string.Join(',', Enumerable.Range(0, 200).Select(i => $"(1,{i},0.5)")));
        using var scan = db.Prepare("SELECT count(*),sum(v),median(v) FILTER(WHERE v%3=0) FROM t WHERE k=1").Statement!;
        interrupt = true; Assert.That(scan.Step(), Is.EqualTo(ResultCode.Interrupt));
        interrupt = false; scan.Reset(); Assert.That(scan.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(scan.GetInt64(0), Is.EqualTo(200));
    }

    private static void Matches(Database db, NativeDatabase native, string sql)
    {
        var expected = native.Query(sql); Assert.That(expected.ResultCode, Is.Zero, sql);
        TestContext.WriteLine(sql); SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
    }
}
