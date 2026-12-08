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
internal sealed class M19InterstagePlanTests
{
    [TestCase(Durability.Normal, TestName = "M19Equivalent[whereN-1.1:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[whereN-1.1:Full]")]
    public void OriginalInterstagePlanRetainsThreeSearchesWithSparseAndDenseBindings(Durability mode)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var item = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("path").GetString() == "test/whereN.test").GetProperty("cases")[0];
        WithDatabases(mode, (db, native) =>
        {
            string setup = item.GetProperty("setupSql").GetString()!;
            string sql = item.GetProperty("sql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            var parameters = new Dictionary<string, object> { ["$DSNAME"] = "ds-two" };
            Assert.That(Words(NativeGraph(native, sql, parameters)),
                Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            statement.BindText(1, "ds-two");
            Cell[][] empty = [[Cell.From(0L), Cell.From(null)]];
            Compare.Rows(empty, Query(native, sql, parameters), "ordered");
            Compare.Rows(empty, Read(statement), "ordered");
            CheckPlan();

            // The original script leaves violation empty; its large population
            // is a comment. This separate companion exercises both selectivities
            // without substituting for any original rows or assertions.
            const string populate = "SAVEPOINT populated;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                "INSERT INTO violation SELECT 1000000+x,1,CAST('012345678901234' AS BLOB) FROM n;" +
                "INSERT INTO violation VALUES(12000001,12,X'303132333435363738393031323334')," +
                "(14000001,14,X'303132333435363738393031323334'),(16000001,16,X'303132333435363738393031323334')," +
                "(17000001,17,X'303132333435363738393031323334'),(18000001,18,X'303132333435363738393031323334')," +
                "(19000001,19,X'303132333435363738393031323334')";
            Execute(native, populate); db.Execute(populate);
            foreach (var (name, count) in new[] { ("ds-two", 6L), ("ds-one", 2048L), ("missing", 0L), ("ds-two", 6L) })
            {
                parameters["$DSNAME"] = name;
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                statement.BindText(1, name);
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                statement.GetStatus(StatementStatus.Sorts, reset: true);
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                var expected = Query(native, sql, parameters);
                Assert.That(expected[0][0].ToValue(), Is.EqualTo(count));
                Compare.Rows(expected, Read(statement), "ordered");
                CheckPlan();
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(count > 100 ? 2200 : 64));
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
                if (count != 0)
                    Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.EqualTo(1));
            }
            Execute(native, "ROLLBACK TO populated;RELEASE populated"); db.Execute("ROLLBACK TO populated;RELEASE populated");
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Compare.Rows(empty, Read(statement), "ordered");
            foreach (string check in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");

            void CheckPlan()
            {
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                foreach (var (alias, index) in new[] { ("DS", "ds1"), ("R", "rule2"), ("V", "v1") })
                    Assert.That(plan.Any(p => p.Contains("SEARCH " + alias + " ") && p.Contains("INDEX " + index + " ")),
                        Is.True, string.Join("; ", plan));
                Assert.That(plan.Count(p => p.StartsWith("SEARCH ", StringComparison.Ordinal)), Is.EqualTo(3));
                Assert.That(plan.Any(p => p.Contains("USE TEMP B-TREE FOR ORDER BY")), Is.True);
            }
        });
    }
}
