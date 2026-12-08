using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19SharedStorageEvidence
{
    internal static void Check(string path, string profile, JsonElement[] rows)
    {
        if (path != "test/shared.test" || profile == "original/native") return;
        foreach (var (kind, expected) in new[] { ("cursors", "100 100"), ("handles", "14 42"), ("close", "0") })
        {
            var observations = rows.Where(r => r.GetProperty("kind").GetString() == "storage-shared-" + kind).ToArray();
            Assert.That(observations.Select(r => r.GetProperty("id").ToString()), Is.EqualTo(new[] { "1", "2" }));
            Assert.That(observations.Select(r => r.GetProperty("detail").ToString()), Is.EqualTo(new[] { expected, expected }));
        }
    }
}
