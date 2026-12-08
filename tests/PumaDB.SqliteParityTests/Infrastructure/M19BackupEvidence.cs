using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19BackupEvidence
{
    private static readonly string[] Branches = ["1,2,3,4,5", "6,7,8,9,11", "6,10,11", "6,12,13,14,15,16", "6,17,18,19"];

    internal static string[] NativeBlocks(string[] names)
    {
        var positions = new Dictionary<(string Block, int Position), List<int>>();
        foreach (string name in names)
        {
            var match = Regex.Match(name, @"^(backup_ioerr-(?:[2-9]|1[0-3]))\.(\d+)\.(\d+)$");
            if (!match.Success) continue;
            var key = (match.Groups[1].Value, int.Parse(match.Groups[2].Value));
            if (!positions.TryGetValue(key, out var stages)) positions.Add(key, stages = []);
            stages.Add(int.Parse(match.Groups[3].Value));
        }
        string[] blocks = Enumerable.Range(2, 12).Select(n => $"backup_ioerr-{n}").ToArray();
        Assert.That(positions.Keys.Select(key => key.Block).Distinct(), Is.EqualTo(blocks));
        foreach (string block in blocks)
        {
            var selected = positions.Where(pair => pair.Key.Block == block).ToArray();
            Assert.That(selected.Select(pair => pair.Key.Position), Is.EqualTo(Enumerable.Range(1, selected.Length)));
            foreach (var pair in selected) Assert.That(Branches, Does.Contain(string.Join(',', pair.Value)));
            Assert.That(string.Join(',', selected[^1].Value), Is.EqualTo(Branches[^1]));
        }
        return blocks;
    }

    internal static void Check(JsonElement[] events)
    {
        string? block = null, proof = null;
        var blocks = new List<string>();
        var stages = new List<int>();
        int position = 0, hits = -1, reached = 0;
        foreach (var row in events)
        {
            string kind = row.GetProperty("kind").GetString()!, identity = row.GetProperty("id").GetString()!;
            if (kind == "fts-fault-block-start")
            {
                Assert.That(block, Is.Null);
                block = identity; blocks.Add(block); position = reached = 0;
                int n = blocks.Count - 1;
                Assert.That(row.GetProperty("detail").GetString()!.Split(' '), Is.EqualTo(new[]
                    { "backup-ioerr", (n / 6).ToString(), new[] { 512, 1024, 4096 }[n % 6 / 2].ToString(), (n % 2).ToString() }));
            }
            else if (kind == "fts-fault-start")
            {
                Assert.That(stages, Is.Empty); Assert.That(proof, Is.Null); position++;
            }
            else if (kind == "fts-fault-stop")
            {
                hits = int.Parse(row.GetProperty("detail").GetString()!.Split(' ')[0]);
                if (hits > 0) reached++;
            }
            else if (kind == "storage-backup-position")
            {
                Assert.That(proof, Is.Null);
                Assert.That(identity, Is.EqualTo($"{block}.{position}"));
                string[] parts = row.GetProperty("detail").GetString()!.Split(' ');
                Assert.That(parts, Has.Length.EqualTo(5));
                proof = parts[0];
                Assert.That(proof == "SQLITE_OK" || proof.StartsWith("SQLITE_IOERR", StringComparison.Ordinal), Is.True);
                Assert.That(int.Parse(parts[1]), Is.EqualTo(hits));
                foreach (string digest in parts.Skip(2)) Assert.That(digest, Does.Match(@"^(?:empty|[a-f0-9]{32})$"));
                Assert.That(parts[4], Is.Not.EqualTo("empty"));
                Assert.That(parts[2] == parts[4] || proof != "SQLITE_OK" && parts[2] == parts[3], Is.True,
                    "Backup image must be entirely old or new; successful finish must publish the new image");
            }
            else if (kind == "assertion-end" && block is not null)
            {
                Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("passed"));
                string prefix = $"{block}.{position}";
                if (identity == prefix)
                {
                    Assert.That(proof, Is.Not.Null);
                    string branch = string.Join(',', stages);
                    Assert.That(Branches, Does.Contain(branch), "Original conditional branch assertions were omitted");
                    if (branch == Branches[1] || branch == Branches[4]) Assert.That(proof, Is.EqualTo("SQLITE_OK"));
                    else Assert.That(proof, Does.StartWith("SQLITE_IOERR"));
                    if (hits == 0) Assert.That(branch, Is.EqualTo(Branches[^1]));
                    stages.Clear(); proof = null;
                }
                else
                {
                    Assert.That(identity, Does.StartWith(prefix + "."));
                    stages.Add(int.Parse(identity[(prefix.Length + 1)..]));
                }
            }
            else if (kind == "fts-fault-block-end")
            {
                Assert.That(identity, Is.EqualTo(block)); Assert.That(stages, Is.Empty); Assert.That(proof, Is.Null);
                Assert.That(hits, Is.Zero); Assert.That(reached, Is.Positive); block = null;
            }
        }
        Assert.That(block, Is.Null);
        Assert.That(blocks, Is.EqualTo(Enumerable.Range(2, 12).Select(n => $"backup_ioerr-{n}")));
    }
}
