using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19SharedFaultEvidence
{
    internal static bool CleanupIdentity(string id) => Regex.IsMatch(id,
        @"^shared_(?:ioerr-(?:1|2|3|3rev)|malloc-(?:4|8))\.\d+\.cleanup\.[123]$");

    internal static HashSet<int> Native(string[] names)
    {
        var selected = new HashSet<int>();
        for (int i = 0; i < names.Length; i++)
        {
            var io = Regex.Match(names[i], @"^(shared_ioerr-(1|2|3|3rev))\.(\d+)\.3$");
            var allocation = Regex.Match(names[i], @"^shared_err-(4|8)\.(?:transient|persistent)\.(\d+)$");
            if (!io.Success && !allocation.Success) continue;
            string prefix;
            int[] expected;
            if (io.Success)
            {
                prefix = $"{io.Groups[1].Value}.{io.Groups[3].Value}.cleanup.";
                expected = io.Groups[2].Value switch { "1" => [1, 2], "2" => [1], _ => [1, 2, 3] };
            }
            else
            {
                prefix = $"shared_malloc-{allocation.Groups[1].Value}.{allocation.Groups[2].Value}.cleanup.";
                expected = allocation.Groups[1].Value == "8" ? [1, 2] : [1, 3];
                if (allocation.Groups[1].Value == "4" && i + 2 < names.Length && names[i + 2] == prefix + "2")
                    expected = [1, 2, 3];
            }
            for (int j = 0; j < expected.Length; j++)
            {
                Assert.That(i + j + 1, Is.LessThan(names.Length));
                Assert.That(names[i + j + 1], Is.EqualTo(prefix + expected[j]));
                selected.Add(i + j + 1);
            }
        }
        Assert.That(selected, Is.Not.Empty);
        Assert.That(selected.Order(), Is.EqualTo(Enumerable.Range(0, names.Length).Where(i => CleanupIdentity(names[i]))));
        return selected;
    }

    internal static void Check(JsonElement[] events)
    {
        string? active = null;
        int position = 0, count = 0;
        var cleanup = new List<string>();
        void CheckPosition()
        {
            string prefix;
            int[] stages;
            if (active is "shared_ioerr-1" or "shared_ioerr-2" or "shared_ioerr-3" or "shared_ioerr-3rev")
            {
                prefix = active;
                stages = active switch { "shared_ioerr-1" => [1, 2], "shared_ioerr-2" => [1], _ => [1, 2, 3] };
            }
            else if (active?.StartsWith("shared_err-4.", StringComparison.Ordinal) == true)
            { prefix = "shared_malloc-4"; stages = [1, 2, 3]; }
            else if (active?.StartsWith("shared_err-8.", StringComparison.Ordinal) == true)
            { prefix = "shared_malloc-8"; stages = [1, 2]; }
            else { Assert.That(cleanup, Is.Empty); return; }
            Assert.That(cleanup, Is.EqualTo(stages.Select(n => $"{prefix}.{position}.cleanup.{n}")));
            count++;
        }
        foreach (var row in events)
        {
            string kind = row.GetProperty("kind").GetString()!, id = row.GetProperty("id").GetString()!;
            if (kind == "fts-fault-block-start")
            { Assert.That(active, Is.Null); active = id; position = 0; cleanup.Clear(); }
            else if (kind == "fts-fault-start")
            { if (position > 0) CheckPosition(); position++; cleanup.Clear(); }
            else if (kind == "assertion-end" && CleanupIdentity(id))
            { Assert.That(active, Is.Not.Null); Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("passed")); cleanup.Add(id); }
            else if (kind == "fts-fault-block-end")
            { Assert.That(active, Is.Not.Null); Assert.That(position, Is.Positive); CheckPosition(); active = null; }
        }
        Assert.That(active, Is.Null);
        Assert.That(count, Is.Positive);
    }
}
