using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteStress"), Category("M19Storage")]
internal sealed class M19PrefixCrashTests
{
    [TestCase("original", "native"), TestCase("Normal", "native"), TestCase("Full", "native")]
    [TestCase("Normal", "puma"), TestCase("Full", "puma")]
    public void EveryAutocommitCrashRecoversACompleteOriginalPrefix(string mode, string engine)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-prefix-crash.json")));
        var source = ledger.RootElement;
        string body = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/crash4.test"));
        Assert.That(M19OriginalSchedule.Hash(body), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        if (mode != "original")
        {
            body = M19OriginalSchedule.Patch(body, source.GetProperty("patches"));
            Assert.That(M19OriginalSchedule.Hash(body), Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
        }
        var events = M19TclAdapterTests.Run(body, engine, sourceFileName: "crash4.test",
            durability: mode == "original" ? null : mode, nativeProfile: mode == "original" ? "sqlite-default" : null,
            retainSqlTrace: false, timeoutSeconds: source.GetProperty("timeoutSeconds").GetInt32());
        var assertions = M19OriginalSchedule.Assertions(events);
        Assert.That(assertions.Count, Is.Positive);
        Assert.That(assertions.Count % 3, Is.Zero);
        int iterations = assertions.Count / 3;
        Assert.That(assertions.Keys, Is.EquivalentTo(Enumerable.Range(1, iterations)
            .SelectMany(i => Enumerable.Range(1, 3).Select(stage => ($"crash4-1.{i}.{stage}", 1)))));
        if (mode != "original") CheckPositions(events, engine == "puma", iterations);
        TestContext.WriteLine($"{mode}/{engine}: all {iterations} original iterations through terminal success");
    }

    private static void CheckPositions(JsonElement[] events, bool managed, int iterations)
    {
        var positions = events.Where(e => e.GetProperty("kind").GetString() == "storage-crash-position").ToArray();
        var processes = events.Where(e => e.GetProperty("kind").GetString() == "storage-crash-process").ToArray();
        Assert.That(positions, Has.Length.EqualTo(iterations));
        Assert.That(iterations, Is.GreaterThan(50), "Both file targets must reach actual cuts before terminal success");
        Assert.That(processes, Has.Length.EqualTo(managed ? iterations : 0));
        var instances = new M19CrashProcessIdentity();
        for (int i = 0; i < iterations; i++)
        {
            var row = JsonSerializer.Deserialize<JsonElement>(positions[i].GetProperty("detail").GetString()!);
            string identity = $"crash4-1.{i + 1}.1";
            int delay = (i + 1) / 50 + 1;
            bool cut = i < iterations - 1;
            Assert.That(positions[i].GetProperty("id").GetString(), Is.EqualTo(identity));
            Assert.That(row.GetProperty("iteration").GetInt32(), Is.EqualTo(i + 1));
            Assert.That(row.GetProperty("position").GetInt32(), Is.EqualTo(delay));
            Assert.That(row.GetProperty("file").GetString(), Is.EqualTo((i & 1) == 0 ? "test.db" : "test.db-wal"));
            Assert.That(row.GetProperty("cut").GetInt32(), Is.EqualTo(cut ? 1 : 0));
            Assert.That(row.GetProperty("seed").GetInt32(), Is.InRange(0, 9999));
            Assert.That(row.GetProperty("nativeIntegrity").GetString(), Is.EqualTo("ok"));
            Assert.That(Regex.IsMatch(row.GetProperty("nativeSignature").GetString()!, "^[a-f0-9]{32}$"), Is.True);
            Assert.That(row.GetProperty("nativePrefix").GetInt32(), cut ? Is.InRange(0, 12) : Is.EqualTo(12));
            if (!managed) continue;
            var process = processes[i];
            var receipt = JsonSerializer.Deserialize<JsonElement>(process.GetProperty("detail").GetString()!);
            Assert.That(process.GetProperty("id").GetString(), Is.EqualTo(identity));
            Assert.That(process.GetProperty("sequence").GetInt64(),
                Is.GreaterThan(i == 0 ? 0 : positions[i - 1].GetProperty("sequence").GetInt64())
                    .And.LessThan(positions[i].GetProperty("sequence").GetInt64()));
            instances.AddManaged(receipt);
            Assert.That(receipt.GetProperty("Seed").GetInt32(), Is.EqualTo(row.GetProperty("seed").GetInt32()));
            Assert.That(receipt.GetProperty("SectorSize").GetInt32(), Is.EqualTo(4096));
            Assert.That(receipt.GetProperty("Characteristics").GetInt32(), Is.Zero);
            Assert.That(receipt.TryGetProperty("Completed", out var completed) && completed.GetBoolean(), Is.EqualTo(!cut));
            Assert.That(receipt.GetProperty("MatchingSyncs").GetInt32(), cut ? Is.EqualTo(delay) : Is.LessThan(delay));
            if (!cut) Assert.That(receipt.GetProperty("PendingEntries").GetInt32(), Is.Zero);
            else
            {
                var actions = receipt.GetProperty("Actions").EnumerateArray().ToArray();
                Assert.That(actions, Has.Length.EqualTo(receipt.GetProperty("PendingEntries").GetInt32()));
                foreach (var (action, field) in new[] { ("write", "Written"), ("omit", "Omitted"), ("tear", "Torn") })
                    Assert.That(actions.Count(a => a.GetProperty("Action").GetString() == action), Is.EqualTo(receipt.GetProperty(field).GetInt32()));
                Assert.That(actions.All(a => a.GetProperty("Action").GetString() is "write" or "omit" or "tear"), Is.True);
            }
        }
    }
}
