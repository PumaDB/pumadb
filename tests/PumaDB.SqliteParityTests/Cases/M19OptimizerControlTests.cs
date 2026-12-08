extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OptimizerControlTests
{
    private const string Setup = "CREATE TABLE t(a INTEGER,b INTEGER);" +
        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO t SELECT x,x%2 FROM n;" +
        "CREATE INDEX ta ON t(a);CREATE INDEX tb ON t(b,a);ANALYZE";

    [TestCase(Database.TestOptimizations.QueryFlattener,
        "SELECT a FROM(SELECT a FROM t WHERE a=37)q", 1)]
    [TestCase(Database.TestOptimizations.PushDown,
        "SELECT a FROM(SELECT DISTINCT a FROM t)q WHERE a=37", 64)]
    [TestCase(Database.TestOptimizations.Transitive,
        "SELECT x.a FROM t x CROSS JOIN t y WHERE x.a=y.a AND y.a=37", 64)]
    public void DisabledRewriteRunsItsUnoptimizedPlanWithTheSameResults(Database.TestOptimizations disabled, string sql, int extraWork)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        var expected = Query(native, sql);
        long optimized = Run();
        db.DisableTestOptimizations(disabled);
        long unoptimized = Run();
        Assert.That(unoptimized, Is.GreaterThanOrEqualTo(optimized + extraWork));
        db.DisableTestOptimizations(Database.TestOptimizations.None);
        Assert.That(Run(), Is.EqualTo(optimized));

        long Run()
        {
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(expected, Read(statement), "ordered");
            long scans = statement.GetStatus(StatementStatus.FullScanSteps);
            statement.Reset();
            Compare.Rows(expected, Read(statement), "ordered");
            return scans;
        }
    }

    [Test]
    public void SkipScanControlChangesWorkWithoutChangingExistingPreparedPlans()
    {
        using var db = Database.Open(":memory:");
        db.Execute(Setup + ";DROP INDEX ta");
        int visits = 0;
        using var observer = db.RegisterScalar("observe", 1, (context, args) => { visits++; context.SetResult(args[0]); });
        const string sql = "SELECT a FROM t WHERE observe(b)>=0 AND a=37";
        using var alreadyPrepared = db.Prepare(sql).Statement!;
        Assert.That(alreadyPrepared.GetQueryPlan().Any(p => p.Detail.Contains("SKIP-SCAN")), Is.True);
        db.DisableTestOptimizations(Database.TestOptimizations.SkipScan);
        using var disabled = db.Prepare(sql).Statement!;
        Assert.That(disabled.GetQueryPlan().Any(p => p.Detail.Contains("SKIP-SCAN")), Is.False);
        var expected = Read(alreadyPrepared);
        Assert.That(visits, Is.EqualTo(1));
        visits = 0;
        Compare.Rows(expected, Read(disabled), "ordered");
        Assert.That(visits, Is.EqualTo(64));
        Assert.That(alreadyPrepared.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
        Assert.That(disabled.GetStatus(StatementStatus.FullScanSteps), Is.GreaterThanOrEqualTo(64));
        Assert.Throws<ArgumentOutOfRangeException>(() => db.DisableTestOptimizations((Database.TestOptimizations)uint.MaxValue));
        using var afterError = db.Prepare(sql).Statement!;
        Assert.That(afterError.GetQueryPlan().Any(p => p.Detail.Contains("SKIP-SCAN")), Is.False);
    }
}
