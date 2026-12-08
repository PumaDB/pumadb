extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using System.Text.Json;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19MutationSubqueryPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source=ledger.RootElement.GetProperty("files").EnumerateArray().Single(f=>
            f.GetProperty("owner").GetString()=="tests/PumaDB.SqliteParityTests/Cases/M19MutationSubqueryPlanTests.cs");
        foreach(var item in source.GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.GetProperty("setupSql").GetString(),item.Clone(),
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!)).SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void CorrelatedWindowAssignmentBuildsItsLookupOnceAndReportsActualWork(string setup,JsonElement item,Durability mode)
    {
        string sql=item.GetProperty("sql").GetString()!;
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)),
                "Original update-21.12 plan golden");
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows([], Read(statement), "ordered");
            Execute(native, sql);
            Both("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) INSERT INTO t1 SELECT x,-1 FROM n;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t2 SELECT x*2 FROM n");
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Both("SAVEPOINT updated");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                Compare.Rows([], Read(statement), "ordered");
                Execute(native, sql);
                Check("SELECT a,b FROM t1 ORDER BY a");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Assert.That(db.Query("SELECT count(*) FROM t1 WHERE b=a/2 AND a%2=0")[0][0].Integer, Is.EqualTo(128));
                Assert.That(db.Query("SELECT count(*) FROM t1 WHERE b IS NULL")[0][0].Integer, Is.EqualTo(128));
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(2048), "One window input lookup, not one rebuild per target");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(6000), "No repeated full CTE scan");
                string plan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                Assert.That(plan, Does.Contain("CORRELATED SUBQUERY"));
                Assert.That(plan, Does.Contain("AUTOMATIC COVERING INDEX"));
                Assert.That(plan, Does.Contain("WINDOW PARTITION"));
                Both("ROLLBACK TO updated;RELEASE updated");
                Check("SELECT a,b FROM t1 ORDER BY a");
            }
            Check("PRAGMA integrity_check");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
