extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CteLimitTests
{
    [TestCase("t4,main.t4,t4", "x+1")]
    [TestCase("t4 AS a,t4 AS b", "missing(x)")]
    [TestCase("t4 AS a,t4 AS b,missing", "1")]
    public void DuplicateRecursiveInputsAreRejectedBeforeExpressionBinding(string sources,string expression)
    {
        using var db=Database.Open(":memory:");
        using var native=new NativeConnection("Data Source=:memory:");native.Open();
        db.Execute("CREATE TABLE t4(x)");Execute(native,"CREATE TABLE t4(x)");
        string sql=$"WITH t4(x) AS(VALUES(4) UNION ALL SELECT {expression} FROM {sources} WHERE x<10) SELECT * FROM t4";
        var error=Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Query(native,sql));
        Assert.That(error!.Message,Does.Contain("multiple references to recursive table: t4"));
        var prepared=db.Prepare(sql);using var statement=prepared.Statement;
        Assert.That(prepared.Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError?.Message,Is.EqualTo("multiple references to recursive table: t4"));
    }

    [TestCase(2, 2, 32)]
    [TestCase(2, 3, 32)]
    [TestCase(2, 4, 32)]
    [TestCase(2, 4, 29)]
    [TestCase(2, 4, 30)]
    [TestCase(2, 4, 31)]
    [TestCase(2, 5, 32)]
    [TestCase(3, 3, 64)]
    [TestCase(3, 4, 64)]
    [TestCase(9, 4, 1000)]
    public void NestedCteExpansionHonorsTheCursorBudget(int fanout, int depth, int limit)
    {
        // select.c checks the cumulative cursor allocation before expanding
        // a CTE. A small syntax tree can imply exponentially many cursors.
        string sql = "VALUES(0)";
        for (int i = 0; i < depth; i++)
            sql = "WITH c AS NOT MATERIALIZED (" + sql + ") SELECT 1 FROM " +
                string.Join(',', Enumerable.Range(0, fanout).Select(n => "c AS a" + n));
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Limits.Set(LimitCategory.ExpressionDepth, limit);
        SQLitePCL.raw.sqlite3_limit(native.Handle!, SQLitePCL.raw.SQLITE_LIMIT_EXPR_DEPTH, limit);
        Cell[][]? expected = null; string? error = null;
        try { expected = Query(native, sql); }
        catch (Native::Microsoft.Data.Sqlite.SqliteException exception)
        {
            Assert.That(exception.SqliteErrorCode, Is.EqualTo((int)ResultCode.Error));
            Assert.That(exception.Message, Does.Contain("VIEWs and/or subqueries nested too deep"));
            error = "VIEWs and/or subqueries nested too deep";
        }
        var prepared = db.Prepare(sql);
        using var statement = prepared.Statement;
        if (error is not null)
        {
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error));
            Assert.That(db.LastError?.Message, Is.EqualTo(error));
        }
        else
        {
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
            Compare.Rows(expected!, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        // The failed prepare must not poison the connection or its next CTE.
        Assert.That(db.Query("WITH c(x) AS(VALUES(7)) SELECT x FROM c")[0][0].Integer, Is.EqualTo(7));
    }
}
