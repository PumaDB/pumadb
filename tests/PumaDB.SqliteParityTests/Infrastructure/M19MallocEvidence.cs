using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19MallocEvidence
{
    internal static HashSet<int> Native(string[] names)
    {
        HashSet<int> cleanup = [];
        for (int i = 0; i < names.Length; i++)
        {
            var match = Regex.Match(names[i], @"^malloc-malloc-(32|37)\.(transient|persistent)\.(\d+)$");
            if (!match.Success) continue;
            string expected = match.Groups[1].Value == "32"
                ? $"malloc-32.{match.Groups[2].Value}.{match.Groups[3].Value}.integrity"
                : $"malloc-36.persistent.{match.Groups[3].Value}.unlocked";
            // The original block 37 reuses zRepeat from block 32's final
            // persistent iteration. Preserve that name, including its quirk.
            Assert.That(i + 1, Is.LessThan(names.Length));
            Assert.That(names[i + 1], Is.EqualTo(expected));
            cleanup.Add(i + 1);
        }
        Assert.That(cleanup, Is.Not.Empty);
        return cleanup;
    }

    internal static void Check(JsonElement[] rows)
    {
        string? active = null, expected = null;
        bool proof = false, setup = false;
        int position = 0, count = 0;
        HashSet<string> setups = [];
        foreach (var row in rows)
        {
            string kind = row.GetProperty("kind").GetString()!, id = row.GetProperty("id").GetString()!;
            bool legacy = active?.StartsWith("malloc-malloc-", StringComparison.Ordinal) == true;
            switch (kind)
            {
                case "fts-fault-block-start":
                    Assert.That(active, Is.Null);
                    active = id; position = 0; proof = true; setup = false; expected = null;
                    break;
                case "storage-malloc-pager-error":
                    Assert.That(active, Is.AnyOf("malloc-malloc-23.transient", "malloc-malloc-23.persistent"));
                    Assert.That(setup, Is.False);
                    Assert.That(row.GetProperty("detail").GetString(), Does.Match(@"^1 \{disk I/O error\} [1-9][0-9]*$"));
                    setup = true; setups.Add(active!);
                    break;
                case "fts-fault-start":
                    Assert.That(proof, Is.True, "Missing prior cleanup"); Assert.That(expected, Is.Null);
                    if (active!.StartsWith("malloc-malloc-23.", StringComparison.Ordinal))
                    {
                        Assert.That(setup, Is.True, "Pager read requires actual preceding rollback failure");
                        setup = false;
                    }
                    position++; proof = false;
                    break;
                case "fts-fault-stop" when !legacy:
                    proof = true;
                    break;
                case "assertion-end" when active is not null:
                    Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("passed"));
                    if (expected is not null)
                    {
                        Assert.That(id, Is.EqualTo(expected)); expected = null;
                    }
                    else if (id == active + "." + position)
                    {
                        if (active.StartsWith("malloc-malloc-32.", StringComparison.Ordinal))
                            expected = $"malloc-32.{active.Split('.').Last()}.{position}.integrity";
                        else if (active.StartsWith("malloc-malloc-37.", StringComparison.Ordinal))
                            expected = $"malloc-36.persistent.{position}.unlocked";
                    }
                    break;
                case "storage-malloc-cleanup":
                    Assert.That(id, Is.EqualTo(active)); Assert.That(proof, Is.False); Assert.That(expected, Is.Null);
                    using (var document = JsonDocument.Parse(row.GetProperty("detail").GetString()!))
                    {
                        var value = document.RootElement;
                        Assert.That(value.GetProperty("position").GetInt32(), Is.EqualTo(position));
                        Assert.That(value.GetProperty("openFiles").GetInt32(), Is.Zero);
                        var files = value.GetProperty("files").EnumerateArray().Select(v => v.GetString()).ToArray();
                        Assert.That(files.Distinct().Count(), Is.EqualTo(files.Length));
                        Assert.That(files.All(f => f is "test.db" or "test2.db"), Is.True);
                    }
                    proof = true; count++;
                    break;
                case "fts-fault-block-end":
                    Assert.That(id, Is.EqualTo(active)); Assert.That(proof, Is.True);
                    Assert.That(expected, Is.Null); Assert.That(setup, Is.False); active = null;
                    break;
            }
        }
        Assert.That(active, Is.Null); Assert.That(count, Is.Positive);
        Assert.That(setups, Is.EquivalentTo(new[] { "malloc-malloc-23.transient", "malloc-malloc-23.persistent" }));
    }
}
