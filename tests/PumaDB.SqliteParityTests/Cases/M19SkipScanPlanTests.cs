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
internal sealed class M19SkipScanPlanTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19SkipScanPlanTests.cs", StringComparison.Ordinal));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalPlansRetainBoundedOrAccessAndNullableDistinct(JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(item.GetProperty("setupSql").GetString()!);
            string sql = item.GetProperty("sql").GetString()!;
            bool distinct = item.TryGetProperty("originalPlan", out var graph);
            if (distinct) Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(graph.GetString()!)));
            else Assert.That(NativeGraph(native, sql), Does.Contain("ANY(x)"), "Original /ANY/ optimizer golden");
            Cell[][] golden = distinct
                ? new[] { new object[] { "3", "0", "1", "NULL", "|" }, new object[] { "0", "4", "1", "NULL", "|" },
                    new object[] { "5", "6", "1", "NULL", "|" } }.Select(r => r.Select(Cell.From).ToArray()).ToArray()
                : [[Cell.From(1L), Cell.From("AB")]];
            Compare.Rows(golden, Query(native, sql), "ordered");
            Check(sql, golden, requireSkip: distinct);
            if (!distinct)
            {
                // Preserve the original regression's actual skip-within-OR
                // execution even when the bounded leading range is cheaper.
                string skip = sql.Replace("x <= 4", "+x <= 4", StringComparison.Ordinal);
                Check(skip, golden, requireSkip: true);
                Both("SAVEPOINT changed;INSERT INTO t1 VALUES(3,'AB'),(5,'EF'),(7,'AB')");
                Check(sql, Query(native, sql), requireSkip: false);
                Check(skip, Query(native, skip), requireSkip: true);
                Both("ROLLBACK TO changed;RELEASE changed");
                Check(sql, golden, requireSkip: false);
            }
            void Check(string query, Cell[][] expected, bool requireSkip)
            {
                using var statement = db.Prepare(query).Statement!;
                int work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] rows;
                try { rows = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, rows, "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
                Assert.That(work, Is.LessThan(50));
                string plan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                if (requireSkip) Assert.That(plan, Does.Contain("ANY("));
                if (distinct) Assert.That(plan, Does.Contain("DISTINCT"), "A nullable skip key does not prove DISTINCT");
                else Assert.That(plan, Does.Contain("MULTI-INDEX OR"));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
