extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19WindowPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/windowB.test");
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("sql").GetString()!, item.GetProperty("originalPlan").GetString()!,
                item.GetProperty("sorts").GetInt32(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalVirtualWindowPlansRetainOrderedInputAndRequiredSorts(string sql, string originalPlan, int sorts, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-window-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(originalPlan)), "Original native coroutine/sort graph");
            using var statement = db.Prepare(sql).Statement!;
            for (int execution = 0; execution < 2; execution++)
            {
                var actual = Read(statement);
                Compare.Rows(Query(native, sql), actual, "ordered");
                Assert.That(actual, Has.Length.EqualTo(5));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(sorts));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.EqualTo(5), "One complete virtual scan");
                Assert.That(statement.GetQueryPlan().Count(p => p.Detail.Contains("ORDER BY", StringComparison.Ordinal)), Is.EqualTo(sorts));
                statement.Reset();
            }
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
