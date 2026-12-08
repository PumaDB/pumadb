using System.Text.Json;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CounterScheduleTests
{
    private readonly M19OriginalSchedule _schedule = new();

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray().Where(source =>
            source.GetProperty("owner").GetString()!.EndsWith("/M19CounterScheduleTests.cs", StringComparison.Ordinal)))
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(), item.Clone(),
                    Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalCounterScheduleRetainsSqlAndBoundedAccess(JsonElement source, JsonElement item, Durability mode)
        => _schedule.Verify(source, item, mode.ToString(), () => { });
}
