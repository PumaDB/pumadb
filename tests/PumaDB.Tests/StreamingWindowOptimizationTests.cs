using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class StreamingWindowOptimizationTests
{
    [TestCase(1024)] [TestCase(1024 * 1024)]
    public void RowsWindowsFiltersOffsetsAndMultipleFunctionsMatchSqlite(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget, Storage = new() { CachePages = 1 } });
        using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,p);CREATE INDEX ti ON t(k,v);INSERT INTO t VALUES" +
            string.Join(',', Enumerable.Range(1, 280).Select(i => $"({i},{i % 9},{(i % 19 == 0 ? "NULL" : (i % 41 - 20).ToString())},0.25)")) + ";";
        db.Execute(setup); native.Execute(setup);
        foreach (int preceding in new[] { 0, 1, 31, 127, 999 })
        foreach (string where in new[] { "", "WHERE id%3!=0", "WHERE id<0" })
        foreach (string tail in new[] { "", "ORDER BY id LIMIT 41 OFFSET 5" })
            Matches(db, native, $"SELECT id,sum(v) OVER w,avg(v) OVER w,count(*) FILTER(WHERE k%2=0) OVER w," +
                $"median(v) FILTER(WHERE id%5!=0) OVER w,percentile_cont(v,p) OVER w,percentile_disc(v,0.9) OVER w " +
                $"FROM t {where} WINDOW w AS(ORDER BY id ROWS {preceding} PRECEDING) {tail}");
        Matches(db, native, "SELECT id,sum(v) OVER(ORDER BY id ROWS UNBOUNDED PRECEDING),total(v) OVER(ORDER BY id ROWS CURRENT ROW) FROM t ORDER BY id");
        Matches(db, native, "SELECT median(v) OVER(ORDER BY id ROWS 2 PRECEDING)+percentile_cont(v,0.25) OVER(ORDER BY id ROWS 5 PRECEDING) FROM t ORDER BY id LIMIT 100");
        // Non-numeric sum/count inputs retain sqlite3_value_numeric_type behavior.
        db.Execute("INSERT INTO t VALUES(281,0,'12.5x',0.25),(282,0,x'3230',0.25),(283,0,'bad',0.25)");
        native.Execute("INSERT INTO t VALUES(281,0,'12.5x',0.25),(282,0,x'3230',0.25),(283,0,'bad',0.25)");
        Matches(db, native, "SELECT id,sum(v) OVER w,total(v) OVER w,count(v) OVER w FROM t WINDOW w AS(ORDER BY id ROWS 1 PRECEDING) ORDER BY id");
    }

    [Test]
    public void StreamingWindowsProduceFirstRowWithoutReadingTheWholePartition()
    {
        bool measuring = false; int progress = 0;
        using var db = Database.Open(":memory:", new() { ProgressInterval = 1, Progress = () => { if (measuring) progress++; return false; } });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v);INSERT INTO t VALUES" + string.Join(',', Enumerable.Range(1, 1000).Select(i => $"({i},{i})")));
        using var first = db.Prepare("SELECT id,median(v) OVER(ORDER BY id ROWS 31 PRECEDING) FROM t").Statement!;
        using var second = db.Prepare("SELECT id,percentile_cont(v,0.9) OVER(ORDER BY id ROWS 127 PRECEDING) FROM t").Statement!;
        measuring = true; Assert.That(first.Step(), Is.EqualTo(ResultCode.Row)); measuring = false;
        Assert.That(progress, Is.LessThan(30));
        Assert.That(first.GetInt64(0), Is.EqualTo(1)); Assert.That(first.GetDouble(1), Is.EqualTo(1));
        var owned = first.CopyValue(1);
        for (int i = 1; i <= 80; i++) Assert.That(second.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(first.GetDouble(1), Is.EqualTo(1.5));
        Assert.That(owned.Real, Is.EqualTo(1));
        first.Reset(); Assert.That(first.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(first.GetDouble(1), Is.EqualTo(1));
    }

    [Test]
    public void EmptyInputAndInvalidWindowArgumentsKeepLazyErrors()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v,p);INSERT INTO t VALUES(1,1,0.25),(2,NULL,0.5),(3,1e999,0.25)";
        db.Execute(setup); native.Execute(setup);
        foreach (string sql in new[] {
            "SELECT percentile_cont(v,'bad') OVER(ORDER BY id ROWS 31 PRECEDING) FROM t WHERE 0",
            "SELECT median(v) OVER(ORDER BY id ROWS -1 PRECEDING) FROM t WHERE 0",
            "SELECT percentile_cont(v,p) OVER(ORDER BY id ROWS 1 PRECEDING) FROM t",
            "SELECT median(v) OVER(ORDER BY id ROWS 31 PRECEDING) FROM t",
            "SELECT median(v) OVER(ORDER BY id ROWS -1 PRECEDING) FROM t" })
        {
            var expected = native.Query(sql); using var statement = db.Prepare(sql).Statement!;
            var rows = new List<SqlValue[]>(); ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row) rows.Add([statement.CopyValue(0)]);
            Assert.That(code == ResultCode.Done ? 0 : (int)code, Is.EqualTo(expected.ResultCode), sql);
            if (expected.ResultCode == 0) SqlEngineTests.AssertRows(expected.Rows, rows);
        }
    }

    private static void Matches(Database db, NativeDatabase native, string sql)
    { var expected = native.Query(sql); Assert.That(expected.ResultCode, Is.Zero, sql); TestContext.WriteLine(sql); SqlEngineTests.AssertRows(expected.Rows, db.Query(sql)); }
}
