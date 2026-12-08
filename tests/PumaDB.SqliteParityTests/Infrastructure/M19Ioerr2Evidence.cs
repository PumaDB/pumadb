using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19Ioerr2Evidence
{
    internal static readonly string[] RollbackBlocks = ["ioerr2-3.0", "ioerr2-3.1", "ioerr2-4.2", "ioerr2-4.3"];

    internal static HashSet<string> NativePositions(string[] names)
    {
        HashSet<string> positions = [];
        foreach (string block in RollbackBlocks)
        {
            string[] entries = names.Where(n => n.StartsWith(block + ".", StringComparison.Ordinal)).ToArray();
            Assert.That(entries.Length, Is.GreaterThanOrEqualTo(6));
            Assert.That(entries.Length % 3, Is.Zero);
            Assert.That(entries, Is.EqualTo(Enumerable.Range(1, entries.Length / 3)
                .SelectMany(n => new[] { $"{block}.{n}.cksum", $"{block}.{n}.integrity", $"{block}.{n}.refcnt" })));
            positions.UnionWith(entries);
        }
        Assert.That(names, Does.Contain("ioerr2-5"));
        Assert.That(names.Contains("ioerr2-6"), Is.EqualTo(!OperatingSystem.IsWindows()),
            "Original ioerr2-6 is inside the explicit Unix xAccess branch.");
        positions.Add("ioerr2-5");
        // Only the deprecated process-global temp directory assertion has
        // no owned API contract; its unchanged native control still runs.
        if (!OperatingSystem.IsWindows()) positions.Add("ioerr2-6");
        return positions;
    }

    internal static void Cleanup(JsonElement[] events)
    {
        string? active = null;
        List<string> names = [];
        int positions = 0, total = 0;
        foreach (var row in events)
        {
            string kind = row.GetProperty("kind").GetString()!;
            if (kind == "fts-fault-block-start")
            {
                string id = row.GetProperty("id").GetString()!;
                active = RollbackBlocks.Contains(id) || id == "ioerr2-5" ? id : null;
                positions = 0;
                names.Clear();
            }
            else if (active is not null && kind == "fts-fault-stop") positions++;
            else if (active is not null && kind == "assertion-end")
            {
                Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("passed"));
                names.Add(row.GetProperty("id").GetString()!);
            }
            else if (active is not null && kind == "fts-fault-block-end")
            {
                Assert.That(positions, Is.Positive);
                Assert.That(names, Is.EqualTo(Enumerable.Range(1, positions).SelectMany(n =>
                    new[] { $"{active}.{n}", $"{active}.{n}.cksum", $"{active}.{n}.integrity", $"{active}.{n}.refcnt" })));
                total += positions;
                active = null;
            }
        }
        Assert.That(active, Is.Null);
        Assert.That(total, Is.Positive);
    }
}
