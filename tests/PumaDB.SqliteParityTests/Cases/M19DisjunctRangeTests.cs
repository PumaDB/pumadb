extern alias Native;

using System.Globalization;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19DisjunctRangeTests
{
    private const string Setup = "CREATE TABLE t(a INTEGER,b INTEGER,pad);" +
        "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<1023) " +
        "INSERT INTO t SELECT x/8,x%8,zeroblob(16) FROM n;" +
        "INSERT INTO t VALUES(NULL,1,NULL),(90,NULL,NULL),(90,3,X'01');CREATE INDEX ab ON t(a,b);";

    [TestCase("a>90 OR a=90")]
    [TestCase("a>=90 OR a>90")]
    [TestCase("a<10 OR a=10")]
    [TestCase("a<=10 OR a<10")]
    [TestCase("(a=90 AND b>2) OR a>90")]
    [TestCase("a>90 OR (a=90 AND b>2)")]
    [TestCase("(a=90 AND b>2) OR 90<a")]
    [TestCase("90<a OR 90=a")]
    [TestCase("(a=90 AND b>2) OR (a>90 AND b NOT IN(4,5,6))")]
    [TestCase("(a<10 AND b<6) OR (10=a AND b=1)")]
    public void CompatibleDisjunctsUseOneBoundedIndexRangeAndRetainTheResidual(string condition)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        string sql = "SELECT rowid,a,b,pad FROM t WHERE " + condition;
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "multiset");
        var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
        Assert.That(plan, Has.Some.StartsWith("SEARCH t USING INDEX ab (a"));
        Assert.That(plan, Does.Not.Contain("MULTI-INDEX OR"));
        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
        Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void PreparedDisjunctBoundsRetainNullsRebindingAndBothIndexDirections(bool descending)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = Setup + (descending ? "DROP INDEX ab;CREATE INDEX ab ON t(a DESC,b)" : "");
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT rowid,a,b FROM t WHERE a>$p OR (a=$p AND b>2) ORDER BY a,b,rowid";
        using var statement = db.Prepare(sql).Statement!;
        foreach (long? bound in new long?[] { 90, 127, null, 0, 90 })
        {
            statement.Reset();
            if (bound is null) statement.BindNull(1); else statement.Bind(1, bound.Value);
            var expected = Query(native, sql.Replace("$p", bound?.ToString(CultureInfo.InvariantCulture) ?? "NULL"));
            Compare.Rows(expected, Read(statement), "ordered");
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Not.Contain("MULTI-INDEX OR"));
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
        }
    }

    [TestCase("a>'90' OR a=90")]
    [TestCase("a>90 OR a=91")]
    [TestCase("a<90 OR a>90")]
    [TestCase("a>90 OR b=2")]
    [TestCase("a>NULL OR a=NULL")]
    [TestCase("a>volatile(90) OR a=volatile(90)")]
    public void IncompatibleOrVolatileDisjunctsKeepTheirCompleteTruthCondition(string condition)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        using var callback = db.RegisterScalar("volatile", 1, (context, args) => context.SetResult(args[0]));
        native.CreateFunction("volatile", (long x) => x);
        string sql = "SELECT rowid,a,b FROM t WHERE " + condition + " ORDER BY rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase("a COLLATE NOCASE>'A' OR a COLLATE BINARY='A'")]
    [TestCase("'A' COLLATE NOCASE<a OR 'A' COLLATE BINARY=a")]
    [TestCase("a>'A' COLLATE NOCASE OR a='A' COLLATE BINARY")]
    [TestCase("a COLLATE NOCASE>'A' OR a COLLATE NOCASE='A'")]
    public void CombinedBoundsCannotEraseEitherComparisonCollation(string condition)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a TEXT COLLATE NOCASE);" +
            "INSERT INTO t VALUES('A'),('a'),('B'),('b'),('@'),(NULL),(X'41');CREATE INDEX ia ON t(a)";
        db.Execute(setup); Execute(native, setup);
        string sql = "SELECT rowid,a FROM t WHERE " + condition + " ORDER BY rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }

    [TestCase("x.a>l.a OR (x.a=l.a AND x.b>2)")]
    [TestCase("x.a>l.a OR (x.a=r.a AND x.b>2)")]
    public void CorrelatedBoundsKeepTheIdentityOfEveryOuterAlias(string condition)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        string sql = "SELECT l.a,r.a,(SELECT count(*) FROM t x WHERE " + condition + ") " +
            "FROM t l CROSS JOIN t r WHERE l.rowid IN(1,721) AND r.rowid IN(1,801) ORDER BY l.rowid,r.rowid";
        Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
    }
}
