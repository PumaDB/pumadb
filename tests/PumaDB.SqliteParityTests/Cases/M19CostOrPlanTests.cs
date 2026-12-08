using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CostOrPlanTests
{
    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19CostOrPlanTests.cs", StringComparison.Ordinal)).Clone();
    });

    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/cost.test")), "native", sourceFileName: "cost.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalOrPlansRetainCoveringBranchesAndBoundedWork(JsonElement item, Durability mode)
    {
        var original = Original.Value.Single(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string sql = item.GetProperty("sql").GetString()!;
            string table = item.GetProperty("table").GetString()!;
            Both(item.GetProperty("setupSql").GetString()!);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            Check([]);
            Both(item.GetProperty("insert").GetString()!);
            var expected = Rows("expected");
            Check(expected); Check(expected);
            // Nonmatching rows must not turn index branches into table scans.
            Both("SAVEPOINT growth;WITH RECURSIVE n(x) AS(VALUES(10001) UNION ALL SELECT x+1 FROM n WHERE x<14096) " +
                item.GetProperty("decoys").GetString());
            Check(expected);
            Both(item.GetProperty("mutation").GetString()!);
            Check(Rows("changed"));
            Both("ROLLBACK TO growth;RELEASE growth");
            Check(expected);
            foreach (string observation in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, observation), M19DeleteLegacyTests.All(db, observation), "ordered");

            Cell[][] Rows(string name) => item.GetProperty(name).EnumerateArray()
                .Select(value => new[] { Cell.From(value.GetInt64()) }).ToArray();
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(Cell[][] golden)
            {
                var expectedRows = Query(native, sql);
                Compare.Rows(golden, expectedRows, "ordered", "Independent populated boundary golden");
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expectedRows, actual, "ordered");
                Assert.That(work, Is.LessThanOrEqualTo(128), "Index work must remain bounded after 4096 decoys");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.LessThanOrEqualTo(1));
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                Assert.That(plan, Does.Contain("MULTI-INDEX OR"));
                var branches = plan.Where(p => p.StartsWith("SEARCH " + table + " ", StringComparison.Ordinal)).ToArray();
                Assert.That(string.Concat(branches.Select(p => p.Contains("COVERING INDEX", StringComparison.Ordinal) ? 'C' : 'T')),
                    Is.EqualTo(item.GetProperty("branches").GetString()), string.Join("; ", plan));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }
}
