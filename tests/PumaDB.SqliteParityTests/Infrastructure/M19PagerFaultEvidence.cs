using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19PagerFaultEvidence
{
    internal static void Check(JsonElement[] rows)
    {
        M19SectorCrashEvidence.Check("test/pagerfault.test", "retained/puma", rows);
        var setups = rows.Where(r => Kind(r) == "storage-pager-separable").ToArray();
        Assert.That(setups.Select(Id), Is.EqualTo(new[] { "17a", "17c", "17d", "17e", "18" }.Select(n => "pagerfault-" + n)));
        const string original = "1862 Botha 1866 Hertzog 1870 Smuts";
        Assert.That(setups.Select(Detail), Is.EqualTo(new[] { original, original, "99 Bradman " + original,
            "101 Latham " + original, "Herbert Macalister Mackenzie Lilley Palmer Beatty" }));
        var wal = rows.Single(r => Kind(r) == "storage-pager-wal-index");
        Assert.That(Id(wal), Is.EqualTo("pagerfault-28-pre"));
        var population = Detail(wal).Split(' ').Select(int.Parse).ToArray();
        Assert.That(population.Take(4), Is.EqualTo(new[] { 2048, 1638400, 1638400, 512 }));
        Assert.That(population.Length, Is.EqualTo(5));
        Assert.That(population[4], Is.GreaterThanOrEqualTo(96 * 1024));
        string? active = null;
        bool pending = false;
        int proofs = 0;
        Dictionary<string, int> reached = [];
        foreach (var row in rows)
        {
            switch (Kind(row))
            {
                case "fts-fault-block-start": active = Id(row); reached[active] = 0; break;
                case "fts-fault-start":
                    Assert.That(pending, Is.False);
                    pending = active!.StartsWith("pagerfault-14b-", StringComparison.Ordinal);
                    if (active is "pagerfault-29-custom" or "pagerfault-30-custom")
                        Assert.That(Detail(row).Split(' ').Take(2), Is.EqualTo(new[] { "write-unlock", "1" }));
                    break;
                case "fts-fault-stop": reached[active!] += int.Parse(Detail(row).Split(' ')[0]); break;
                case "storage-pager-backup-geometry":
                    Assert.That(pending, Is.True);
                    Assert.That(Id(row), Is.EqualTo("pagerfault-14b"));
                    var geometry = Detail(row).Split(' ').Select(int.Parse).ToArray();
                    Assert.That(geometry.Length, Is.EqualTo(3));
                    Assert.That(geometry[0], Is.AnyOf(0, 1));
                    Assert.That(geometry.Skip(1), Is.EqualTo(new[] { 1024, 4096 }));
                    pending = false; proofs++;
                    break;
                case "fts-fault-block-end": Assert.That(pending, Is.False); active = null; break;
            }
        }
        Assert.That(proofs, Is.Positive);
        foreach (string block in new[] { "pagerfault-29-custom", "pagerfault-30-custom" })
            Assert.That(reached[block], Is.Positive, "The write/unlock fault must reach a real resource");
    }

    private static string Kind(JsonElement row) => row.GetProperty("kind").GetString()!;
    private static string Id(JsonElement row) => row.GetProperty("id").GetString()!;
    private static string Detail(JsonElement row) => row.GetProperty("detail").ToString();
}
