using System.Text.Json;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19LegacyMutationTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach(var source in ledger.RootElement.GetProperty("files").EnumerateArray())
        {
            if(source.GetProperty("owner").GetString()!="tests/PumaDB.SqliteParityTests/Cases/M19LegacyMutationTests.cs")continue;
            foreach(var item in source.GetProperty("cases").EnumerateArray())
            foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
                yield return new TestCaseData(source.Clone(),item.Clone(),Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                    .SetName(parameter.GetProperty("managedTest").GetString()!);
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void LegacyResultRowsRetainOriginalAndModernMutationContracts(JsonElement source,JsonElement item,Durability mode)
        => M19DeleteLegacyTests.ReplayPrefix(source,item,mode);
}
