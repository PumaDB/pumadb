using System.Collections;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using NUnit.Framework.Interfaces;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("ParityHarness")]
internal sealed class ImportInventoryTests
{
    private static string Suite => Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests");
    private static readonly Lazy<TestCaseData[]> Imported = new(() =>
        new[]{typeof(SourcePortTests),typeof(SqlLogicPorts),typeof(M22Fts4PortTests),typeof(MacSpecialistPorts),typeof(NullAndCoalesceTests)}
            .SelectMany(type => ((IEnumerable)type.GetMethod("Cases",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,null)!).Cast<TestCaseData>()).ToArray());

    [Test]
    public void EveryImportedUpstreamIdentityIsDiscoveredExactlyOnce()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Suite,"Upstream/cases.json")));
        var expected=ledger.RootElement.GetProperty("cases").EnumerateArray().Select(c=>c.GetProperty("managedTest").GetString()).ToArray();
        var actual=Imported.Value.Select(c=>c.TestName).ToArray();
        Assert.That(expected,Has.Length.EqualTo(13743));
        Assert.That(actual,Is.Unique);
        Assert.That(actual,Is.EquivalentTo(expected),"No source case may disappear during adaptation");
        Assert.That(Imported.Value.Where(c=>c.RunState==RunState.Ignored).Select(c=>c.TestName),
            Is.EquivalentTo(AdmissionLanes.Skipped.Keys),"Every exclusion must be explicit, and every skip entry must own a real test");
        Assert.That(AdmissionLanes.Skipped.Values,Has.All.Not.Empty);
        using var restored=JsonDocument.Parse(File.ReadAllText(Path.Combine(Suite,"RestoredTests.json")));
        var restoredCases=restored.RootElement.EnumerateArray().SelectMany(g=>g.GetProperty("cases").EnumerateArray().Select(c=>c.GetString()!)).ToArray();
        Assert.That(restoredCases,Has.Length.EqualTo(386));Assert.That(restoredCases,Is.Unique);
        Assert.That(restoredCases,Is.SubsetOf(actual));
        Assert.That(restoredCases.Intersect(AdmissionLanes.Skipped.Keys),Is.Empty,"Requested sections must stay enabled");
    }

    [Test]
    public void ReviewedAdaptationsReferToExistingCaseSteps()
    {
        var ports=Imported.Value.SelectMany(c=>c.Arguments.OfType<PortCase>()).ToDictionary(c=>c.Scenario.Id);
        foreach(string file in new[]{"DiagnosticExpectations.json","InternalResultExpectations.json","RowOrderExpectations.json","ColumnNameExpectations.json","GoldenRebases.json"})
        {
            using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(Suite,file)));
            var keys=new HashSet<(string,int)>();
            foreach(var change in document.RootElement.EnumerateArray())
            {
                string id=change.GetProperty("Case").GetString()!;int step=change.GetProperty("Step").GetInt32();
                Assert.That(keys.Add((id,step)),Is.True,$"Duplicate adaptation in {file}: {id}/{step}");
                Assert.That(ports.TryGetValue(id,out var port),Is.True,$"Orphan adaptation in {file}: {id}");
                Assert.That(step,Is.InRange(0,port!.Scenario.Steps.Length-1),$"Invalid adaptation step in {file}: {id}");
            }
        }
    }

    [Test]
    public void EverySourceFileHasAnImportedDestinationAndFixturesRetainTheirHashes()
    {
        using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(Suite,"ImportManifest.json")));
        var files=manifest.RootElement.GetProperty("files").EnumerateArray().ToArray();
        Assert.That(files,Has.Length.EqualTo(125));
        foreach(var entry in files)
        {
            string path=Path.Combine(Suite,entry.GetProperty("target").GetString()!);
            Assert.That(File.Exists(path),Is.True,$"Missing imported file: {path}");
            if(entry.GetProperty("preserveBytes").GetBoolean())
                Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))),Is.EqualTo(entry.GetProperty("sha256").GetString()),$"Changed original fixture/provenance: {path}");
        }
    }
}
