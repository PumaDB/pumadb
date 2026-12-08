using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19BackcompatTests
{
    [TestCase("Normal", "native"), TestCase("Normal", "puma")]
    [TestCase("Full", "native"), TestCase("Full", "puma")]
    public void AllOriginalInteroperabilityWorkloadsRunInBothWriterDirections(string mode, string engine)
    {
        using var mapping = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-backcompat.json")));
        var row = mapping.RootElement;
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", row.GetProperty("source").GetString()!));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(row.GetProperty("sourceSha256").GetString()));
        string modern = M19OriginalSchedule.Patch(original, row.GetProperty("patches"));
        Assert.That(M19OriginalSchedule.Hash(modern), Is.EqualTo(row.GetProperty("modernSourceSha256").GetString()));
        var events = M19TclAdapterTests.Run(modern, engine, sourceFileName: "backcompat.test",
            durability: mode, retainSqlTrace: false, timeoutSeconds: 600);
        var population = M19OriginalSchedule.Assertions(events);
        Assert.That(population.Count, Is.EqualTo(142));
        foreach (int direction in new[] { 0, 1 })
        {
            string prefix = $".current-native.{direction}.";
            Assert.That(population.Keys.Count(k => k.Item1.Contains(prefix, StringComparison.Ordinal)), Is.EqualTo(71));
            foreach (string phase in new[] { "backcompat-1" + prefix + "2.8", "backcompat-2" + prefix + "1.4",
                "backcompat-3" + prefix + "10", "backcompat-4" + prefix + "6.4" })
                Assert.That(population.ContainsKey((phase, 1)), Is.True, phase);
        }
        var peers = events.Where(e => e.GetProperty("kind").GetString() == "storage-interop-peers")
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!)).ToArray();
        Assert.That(peers.Select(p => p.GetProperty("reverse").GetInt32()), Is.EqualTo(new[] { 0, 1, 0, 1, 0, 1, 0, 1 }));
        Assert.That(peers.Select(p => p.GetProperty("local").GetString()), Is.All.EqualTo(engine));
        Assert.That(peers.Select(p => p.GetProperty("remote").GetString()), Is.All.EqualTo("native"));
        Assert.That(peers.Select(p => p.GetProperty("pid").GetInt32()).Distinct().Count(), Is.EqualTo(8));
    }
}
