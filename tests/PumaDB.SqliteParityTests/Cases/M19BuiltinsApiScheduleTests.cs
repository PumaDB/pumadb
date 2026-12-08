using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19BuiltinsApiScheduleTests
{
    private readonly M19OriginalSchedule _schedule = new();
    private readonly M19CompileOptionSchedule _compileOptions = new();
    private readonly M19CalibratedInterruptSchedule _interrupt = new();
    private static readonly Lazy<Dictionary<string, (JsonElement Source, Dictionary<(string, int), JsonElement> Cases)>> Sources = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var result = new Dictionary<string, (JsonElement, Dictionary<(string, int), JsonElement>)>();
        foreach(var source in ledger.RootElement.GetProperty("files").EnumerateArray().Where(source =>
            source.GetProperty("owner").GetString()!.EndsWith("/M19BuiltinsApiScheduleTests.cs", StringComparison.Ordinal)))
        {
            // One immutable source owns its complete generated population.
            // Cloning that population for each case uses quadratic memory.
            var ownedSource=source.Clone();
            result.Add(source.GetProperty("path").GetString()!, (ownedSource,
                ownedSource.GetProperty("cases").EnumerateArray().ToDictionary(item =>
                    (item.GetProperty("id").GetString()!, item.GetProperty("occurrence").GetInt32()))));
        }
        return result;
    });

    private static IEnumerable<TestCaseData> Cases()
    {
        // Only small identities become NUnit arguments. Serializing the full
        // 15,000-case source into each test's argument metadata is quadratic.
        foreach(var (path, source) in Sources.Value)
        foreach(var (identity, item) in source.Cases)
            foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
                yield return new TestCaseData(path, identity.Item1, identity.Item2, parameter.GetProperty("durability").GetString()!)
                    .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void CompleteOriginalScheduleRetainsIndependentManagedContracts(string path, string id, int occurrence, string mode)
    {
        var source=Sources.Value[path];
        if (path == "test/ctime.test") _compileOptions.Verify(source.Source, source.Cases[(id,occurrence)], mode);
        else if (path == "test/interrupt.test") _interrupt.Verify(source.Source, source.Cases[(id,occurrence)], mode);
        else _schedule.Verify(source.Source, source.Cases[(id,occurrence)], mode, () => { });
    }
}
