using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteStress"), Category("M19Storage")]
internal sealed class M19SavepointCrashTests
{
    [TestCase("original", "native"), TestCase("Normal", "native"), TestCase("Full", "native")]
    [TestCase("Normal", "puma"), TestCase("Full", "puma")]
    public void CompleteOriginalSavepointCrashRoundsRetainEverySyncPosition(string mode, string engine)
    {
        using var mapping = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-savepoint-crash.json")));
        var source = mapping.RootElement;
        string body = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/savepoint4.test"));
        Assert.That(M19OriginalSchedule.Hash(body), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        if (mode != "original")
        {
            body = M19OriginalSchedule.Patch(body, source.GetProperty("patches"));
            Assert.That(M19OriginalSchedule.Hash(body), Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
        }
        var events = M19TclAdapterTests.Run(body, engine, sourceFileName: "savepoint4.test",
            durability: mode == "original" ? null : mode, nativeProfile: mode == "original" ? "sqlite-default" : null,
            retainSqlTrace: false, timeoutSeconds: source.GetProperty("timeoutSeconds").GetInt32());
        var assertions = M19OriginalSchedule.Assertions(events);
        foreach (int phase in new[] { 1, 2 })
        {
            Assert.That(assertions.ContainsKey(($"savepoint4-{phase}", 1)), Is.True);
            for (int round = 1; round <= (phase == 1 ? 25 : 13); round++)
                Assert.That(assertions.ContainsKey(($"savepoint4-{phase}.{round}.2", 1)), Is.True);
        }
        if (mode != "original") CheckPositions(events, engine == "puma");
        TestContext.WriteLine($"{mode}/{engine}: {assertions.Count} original assertion occurrences, all 25 + 13 rounds");
    }

    internal static void CheckPositions(JsonElement[] events, bool managed)
    {
        var positionEvents = events.Where(e => e.GetProperty("kind").GetString() == "storage-savepoint-position").ToArray();
        var positions = positionEvents
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!)).ToArray();
        var expected = Enumerable.Range(1, 25).Select(r => (Phase: 1, Round: r, File: "test.db-wal"))
            .Concat(Enumerable.Range(1, 13).SelectMany(r => new[] { (2, r, "test.db-wal"), (2, r, "test.db") })).ToArray();
        int group = 0, next = 1, observed = 0;
        foreach (var row in positions)
        {
            Assert.That(group, Is.LessThan(expected.Length));
            Assert.That((row.GetProperty("phase").GetInt32(), row.GetProperty("round").GetInt32(), row.GetProperty("file").GetString()),
                Is.EqualTo(expected[group]));
            Assert.That(row.GetProperty("position").GetInt32(), Is.EqualTo(next++));
            Assert.That(positionEvents[observed++].GetProperty("id").GetString(),
                Is.EqualTo($"savepoint4-{row.GetProperty("phase").GetInt32()}.{row.GetProperty("round").GetInt32()}.1.{next - 1}"));
            string old = row.GetProperty("old").GetString()!, candidate = row.GetProperty("candidate").GetString()!;
            Assert.That(Regex.IsMatch(old, @"^\d+ [a-f0-9]{32}$"), Is.True);
            Assert.That(candidate.Length == 0 || Regex.IsMatch(candidate, @"^\d+ [a-f0-9]{32}$"), Is.True);
            Assert.That(row.GetProperty("integrity").GetString(), Is.EqualTo("ok"));
            int cut = row.GetProperty("cut").GetInt32();
            Assert.That(cut, Is.AnyOf(0, 1));
            foreach (string reader in new[] { "observed", "native" })
                Assert.That(row.GetProperty(reader).GetString(), cut == 0 ? Is.EqualTo(candidate) : Is.AnyOf(old, candidate));
            if (expected[group].Item1 == 1 && candidate.Length != 0) Assert.That(candidate, Is.EqualTo(old));
            if (cut == 0) { Assert.That(candidate, Is.Not.Empty); group++; next = 1; }
        }
        Assert.That(group, Is.EqualTo(expected.Length), "Every round and file target must reach terminal success");
        Assert.That(next, Is.EqualTo(1));
        var processEvents = events.Where(e => e.GetProperty("kind").GetString() == "storage-savepoint-process").ToArray();
        var processes = processEvents
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!)).ToArray();
        if (!managed) { Assert.That(processes, Is.Empty); return; }
        Assert.That(processes, Has.Length.EqualTo(positions.Length));
        var instances = new M19CrashProcessIdentity();
        for (int i = 0; i < processes.Length; i++)
        {
            var receipt = processes[i];
            Assert.That(processEvents[i].GetProperty("id").GetString(), Is.EqualTo(positionEvents[i].GetProperty("id").GetString()));
            Assert.That(processEvents[i].GetProperty("sequence").GetInt64(),
                Is.GreaterThan(i == 0 ? 0 : positionEvents[i - 1].GetProperty("sequence").GetInt64())
                    .And.LessThan(positionEvents[i].GetProperty("sequence").GetInt64()));
            bool cut = positions[i].GetProperty("cut").GetInt32() != 0;
            instances.AddManaged(receipt);
            Assert.That(receipt.GetProperty("Seed").GetInt32(), Is.EqualTo(i + 1));
            Assert.That(receipt.GetProperty("SectorSize").GetInt32(), Is.EqualTo(4096));
            Assert.That(receipt.GetProperty("Characteristics").GetInt32(), Is.Zero);
            int delay = positions[i].GetProperty("position").GetInt32();
            Assert.That(receipt.GetProperty("MatchingSyncs").GetInt32(), cut ? Is.EqualTo(delay) : Is.LessThan(delay));
            bool completed = receipt.TryGetProperty("Completed", out var value) && value.GetBoolean();
            Assert.That(completed, Is.EqualTo(!cut));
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
