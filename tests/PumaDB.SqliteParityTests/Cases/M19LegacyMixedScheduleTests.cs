using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19LegacyMixedScheduleTests
{
    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19LegacyMixedScheduleTests.cs", StringComparison.Ordinal)).Clone();
    });
    private readonly M19OriginalSchedule _schedule = new();
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), parameter.GetProperty("durability").GetString()!)
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }
    [TestCaseSource(nameof(Cases))]
    public void IndependentAlterContractsRetainOriginalGoldensUnderModernSemantics(JsonElement item, string mode) =>
        _schedule.Verify(Source.Value, item, mode, () => { });
}
