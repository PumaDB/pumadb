extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19WindowPushdownTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT,v INTEGER);" +
        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) " +
        "INSERT INTO t SELECT x,CASE x%4 WHEN 0 THEN 'a' WHEN 1 THEN 'A' WHEN 2 THEN 'b' ELSE 'c' END,x FROM n;" +
        "CREATE INDEX tk ON t(k);";

    [TestCase(1024)]
    [TestCase(1048576)]
    public void CompletePartitionFilterUsesTheIndexAndRetainsResultsAcrossResets(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        const string sql = "SELECT id,k,s,n FROM(SELECT id,k,sum(v) OVER(PARTITION BY k) s," +
            "row_number() OVER(PARTITION BY k ORDER BY id) n FROM t)q WHERE k=?1 ORDER BY id";
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("SEARCH t USING INDEX tk")), Is.True);
        foreach (string key in new[] { "a", "b", "missing", "A" })
        {
            statement.BindText(1, key);
            Compare.Rows(Query(native, sql.Replace("?1", "'" + key + "'")), Read(statement), "ordered");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(16));
            statement.Reset();
        }
        db.DisableTestOptimizations(Database.TestOptimizations.PushDown);
        using var unoptimized = db.Prepare(sql).Statement!;
        unoptimized.BindText(1, "a");
        Compare.Rows(Query(native, sql.Replace("?1", "'a'")), Read(unoptimized), "ordered");
        Assert.That(unoptimized.GetStatus(StatementStatus.FullScanSteps), Is.GreaterThanOrEqualTo(64));
    }

    [TestCase(1024)]
    [TestCase(1048576)]
    public void PartitionProofRejectsCollationGlobalWindowLimitAndVolatileFilters(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        foreach (string sql in new[]
        {
            "SELECT * FROM(SELECT id,k,sum(v) OVER(PARTITION BY k COLLATE NOCASE) s FROM t) WHERE k='a' ORDER BY id",
            "SELECT * FROM(SELECT id,k,sum(v) OVER(PARTITION BY k) s,row_number() OVER() n FROM t) WHERE k='a' ORDER BY id",
            "SELECT * FROM(SELECT id,k,sum(v) OVER(PARTITION BY k) s FROM t LIMIT 7) WHERE k='a' ORDER BY id",
            "SELECT * FROM(SELECT id,k,sum(v) OVER(PARTITION BY k) s FROM t) WHERE id>50 ORDER BY id",
            "SELECT * FROM(SELECT k,sum(v) s,max(sum(v)) OVER(PARTITION BY k) w FROM t GROUP BY k) WHERE s>500 ORDER BY k"
        }) Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);

        int visits = 0;
        using var observer = db.RegisterScalar("observe", 1, (context, args) => { visits++; context.SetResult(args[0]); });
        native.CreateFunction("observe", (string value) => value);
        const string callbackSql = "SELECT * FROM(SELECT id,k,row_number() OVER(PARTITION BY k) n FROM t) WHERE observe(k)='a' ORDER BY id";
        Compare.Rows(Query(native, callbackSql), db.Query(callbackSql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Assert.That(visits, Is.EqualTo(64));
    }
}
