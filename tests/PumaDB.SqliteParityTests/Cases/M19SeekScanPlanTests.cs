extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SeekScanPlanTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19SeekScanPlanTests.cs", StringComparison.Ordinal));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalSeekScanKeepsTupleOrderAndBoundedPhysicalLookups(JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(item.GetProperty("setupSql").GetString()!);
            string sql = item.GetProperty("sql").GetString()!;
            var program = Query(native, "EXPLAIN " + sql);
            Assert.That(program.Any(r => r[1].ToValue() as string == "SeekScan"), Is.True);
            Assert.That(program.SelectMany(r => r).Any(c => c.ToValue() as string == "t2idx"), Is.False);
            Cell[][] golden = [[Cell.From(1L), Cell.From("a"), Cell.From(4L)],
                [Cell.From(1L), Cell.From("d"), Cell.From(1L)], [Cell.From(1L), Cell.From("d"), Cell.From(2L)]];
            Compare.Rows(golden, Query(native, sql), "ordered");
            Check(sql, golden);
            // Keep the complete original fixture, then prove that the tuple
            // seeks do not become a scan of an unrelated 4,096-row tail.
            Both("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096) " +
                "INSERT INTO t1 SELECT 2,'tail',x FROM n;" +
                "SAVEPOINT changed;DROP INDEX t2idx;INSERT INTO t2 VALUES('d',2),(NULL,1),('a',NULL)");
            string bound = sql.Replace("a=1", "a=?1", StringComparison.Ordinal);
            using var statement = db.Prepare(bound).Statement!;
            foreach (long key in new long[] { 1, 2, 99, 1 })
            {
                statement.Bind(1, key);
                var expected = Query(native, bound, new Dictionary<string, object> { ["?1"] = key });
                CheckStatement(statement, expected, maxScans: 7);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("ROLLBACK TO changed;RELEASE changed");
            Check(sql, golden);

            void Check(string query, Cell[][] expected)
            {
                using var statement = db.Prepare(query).Statement!;
                CheckStatement(statement, expected, maxScans: 4);
            }
            void CheckStatement(Statement statement, Cell[][] expected, int maxScans)
            {
                int work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] rows;
                try { rows = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, rows, "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(maxScans));
                Assert.That(work, Is.LessThan(60));
                string plan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                Assert.That(plan, Does.Contain("SEARCH t1 USING COVERING INDEX t1abc (a=? AND b=? AND c=?)"));
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
