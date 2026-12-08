using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19NativeSyscallEvidence
{
    internal static void Check(string path, JsonElement[] events)
    {
        if (path != "test/syscall.test") return;
        var positions = events.Where(e => e.GetProperty("kind").GetString() == "storage-native-open-fault")
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!)).ToArray();
        Assert.That(positions.Select(e => e.GetProperty("position").GetInt32()), Is.EqualTo(Enumerable.Range(1, 19)));
        Assert.That(positions[0].GetProperty("hits").GetInt32(), Is.EqualTo(1));
        Assert.That(positions[^1].GetProperty("hits").GetInt32(), Is.Zero);
        foreach (var entry in positions)
        {
            int position = entry.GetProperty("position").GetInt32();
            int hits = entry.GetProperty("hits").GetInt32(), visited = entry.GetProperty("visited").GetInt32();
            Assert.That(visited, Is.Positive);
            Assert.That(hits, Is.AnyOf(0, 1));
            Assert.That(hits, Is.EqualTo(position <= visited - hits ? 1 : 0));
        }
    }
}
