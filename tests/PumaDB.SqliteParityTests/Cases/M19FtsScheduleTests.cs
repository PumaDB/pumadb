using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19FtsSchedule")]
internal sealed class M19FtsScheduleTests
{
    private readonly M19OriginalSchedule _schedule = new();

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray().Where(source =>
            source.GetProperty("owner").GetString()!.EndsWith("/M19FtsScheduleTests.cs", StringComparison.Ordinal)))
        {
            // Share the immutable source owner across its generated cases.
            // Cloning thousands of complete schedules during discovery makes
            // a full corruption population require quadratic memory.
            JsonElement owned=source.Clone();
            foreach (var item in owned.GetProperty("cases").EnumerateArray())
            foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            {
                var test = new TestCaseData(owned, item, parameter.GetProperty("durability").GetString()!)
                    .SetName(parameter.GetProperty("managedTest").GetString()!);
                if (owned.GetProperty("path").GetString() is "test/fts3expr2.test" or "test/fts3expr3.test")
                    test.SetCategory("M19ExpressionCorrections");
                yield return test;
            }
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void RetainedFtsScheduleHasIndependentOriginalAndWalOwners(JsonElement source, JsonElement item, string mode)
        => _schedule.Verify(source, item, mode, () => { });
}
