using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19PagerStorageEvidence
{
    internal static void Check(string path, string profile, JsonElement[] rows)
    {
        if (path != "test/pager1.test" || profile == "original/native") return;
        bool managed = profile.EndsWith("/puma", StringComparison.Ordinal);
        var expected = new Dictionary<(string, string), string>();
        void Add(string kind, string id, string value) => expected.Add(("storage-pager-" + kind, id), value);
        foreach (int prefix in new[] { 1, 2 })
        foreach (string mode in new[] { "o", "o512", "n", "f", "w1", "w2", "o1a", "o1b", "m1", "t1", "p1" })
            Add("geometry", $"pager1-4.4.{prefix}.{mode}.1", mode == "o512" ? "512 512" : "1024 1024");
        Add("backup", "pager1-9.3.2", managed ? "4096 4 ok" : "4096 2 ok");
        Add("backup", "pager1-9.4.1", managed ? "4096 0 ok" : "4096 2 ok");
        foreach (int sector in new[] { 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 16384, 32768, 65536, 131072, 262144 })
        {
            Add("sector", sector.ToString(), sector.ToString());
            foreach (int stage in new[] { 3, 4 })
            {
                string id = $"pager1-10.{sector}.{stage}";
                Add("cursors", id, "32 31");
                Add("payload", id, "32 9600 9600");
            }
        }
        Add("cursors", "pager1.10.x.3", "30 29");
        Add("cursors", "pager1-20.3.2", "32 31");
        foreach (int stage in new[] { 2, 4, 5 }) Add("cursors", $"pager1-24.1.{stage}", "64 63");
        foreach (int phase in new[] { 1, 2 })
        foreach (int round in Enumerable.Range(1, 63))
            Add("uncommitted", $"pager1-13.{phase}.2.{round}.1", $"128 {51201 - round} ok");
        Add("uncommitted", "pager1-31.1", "1024 1536000 1536000 ok");
        Add("copy", "pager1-31.1", "1024 1536000 1536000");
        Add("sizehint", "pager1-32.1", "20971520 494592 48 480000 ok");
        int[] reads = managed ? [2448, 3572, 1124] : [3, 4, 1];
        for (int i = 0; i < reads.Length; i++) Add("read", $"pager1-43.{i + 1}", reads[i].ToString());
        if (OperatingSystem.IsWindows())
            foreach (var key in expected.Keys.Where(k => M19Host.WindowsStorageGuard(path, k.Item2, profile)).ToArray())
                expected.Remove(key);
        var observations = rows.Where(r => r.GetProperty("kind").GetString()!.StartsWith("storage-pager-", StringComparison.Ordinal)).ToArray();
        // ToDictionary rejects duplicate evidence instead of silently hiding it.
        var actual = observations.ToDictionary(r => (r.GetProperty("kind").ToString(), r.GetProperty("id").ToString()),
            r => r.GetProperty("detail").ToString());
        Assert.That(actual, Is.EquivalentTo(expected));
    }
}
