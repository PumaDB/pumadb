using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19ReopenedScheduleTests
{
    private readonly M19OriginalSchedule _schedule = new();

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray().Where(source =>
            source.GetProperty("owner").GetString()!.EndsWith("/M19ReopenedScheduleTests.cs", StringComparison.Ordinal)))
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(), item.Clone(), parameter.GetProperty("durability").GetString()!)
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void CompleteOriginalScheduleHasIndependentModernWalOwners(JsonElement source, JsonElement item, string mode)
        => _schedule.Verify(source, item, mode, () => { });
}
