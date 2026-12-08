using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19WriteCrashTests
{
    [TestCase("original", "native"), TestCase("Normal", "native"), TestCase("Normal", "puma")]
    [TestCase("Full", "native"), TestCase("Full", "puma")]
    public void EveryOriginalWriteCrashPositionPreservesLiveAndReopenedIntegrity(string mode, string engine)
    {
        const string path = "test/writecrash.test";
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        bool original = mode == "original";
        if (!original) source = source.Replace("set testprefix writecrash", "set testprefix writecrash\nm19_enable_writecrash", StringComparison.Ordinal);
        var events = M19TclAdapterTests.Run(source, engine, sourceFileName: "writecrash.test",
            durability: original ? null : mode, nativeProfile: original ? "sqlite-default" : null,
            retainSqlTrace: false, timeoutSeconds: 600);
        var population = M19OriginalSchedule.Assertions(events);
        if (OperatingSystem.IsWindows())
        {
            // The original script calls finish_test and returns on Windows.
            // Run that branch, but never count it as completed crash coverage.
            Assert.That(population, Is.Empty);
            Assert.That(events.Any(e => e.GetProperty("kind").GetString() == "storage-write-crash"), Is.False);
            Assert.Ignore("The pinned writecrash.test source explicitly excludes Windows before its first assertion.");
        }
        Assert.That(population.Count % 3, Is.EqualTo(1));
        int positions = (population.Count - 1) / 3;
        Assert.That(positions, Is.GreaterThan(1));
        Assert.That(population.Keys, Is.EqualTo(new[] { ("writecrash-1.0", 1) }.Concat(
            Enumerable.Range(1, positions).SelectMany(n => Enumerable.Range(1, 3).Select(s => ($"writecrash-1.{n}.{s}", 1))))));
        if (engine == "puma")
        {
            var receipts = events.Where(e => e.GetProperty("kind").GetString() == "storage-write-crash")
                .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!)).ToArray();
            Assert.That(receipts.Length, Is.EqualTo(positions));
            HashSet<int> processes = [];
            for (int i = 0; i < positions; i++)
            {
                var r = receipts[i];
                Assert.That(r.GetProperty("position").GetInt32(), Is.EqualTo(i + 1));
                Assert.That(processes.Add(r.GetProperty("pid").GetInt32()), Is.True);
                bool cut = r.GetProperty("cut").GetBoolean();
                Assert.That(cut, Is.EqualTo(i < positions - 1));
                Assert.That(r.GetProperty("visited").GetInt32(), cut ? Is.EqualTo(i + 1) : Is.LessThan(i + 1));
                if (cut)
                {
                    Assert.That(r.GetProperty("bytes").GetInt64(), Is.Positive);
                    Assert.That(r.GetProperty("offset").GetInt64(), Is.GreaterThanOrEqualTo(0));
                    Assert.That(r.GetProperty("path").GetString(), Does.EndWith("test.db-wal"));
                }
            }
        }
        TestContext.Out.WriteLine($"{mode}/{engine}: {positions} complete write positions, {population.Count} original assertions");
    }
}
