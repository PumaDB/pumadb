using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19EarlyFaultEvidence
{
    internal static bool Applies(string path) => path is "test/diskfull.test" or "test/tkt2565.test" or "test/tkt-9d68c883.test";

    internal static (string[] Blocks, HashSet<string> Positions) Native(string path, string[] names)
    {
        if (path == "test/tkt-9d68c883.test")
        {
            string[] positions = names.Where(n => n.StartsWith("tkt-9d68c88-2.", StringComparison.Ordinal)).ToArray();
            Assert.That(positions, Is.EqualTo(Enumerable.Range(0, 100).Select(n => $"tkt-9d68c88-2.{n}")));
            return (["tkt-9d68c88-2"], positions.ToHashSet());
        }
        bool commit = path == "test/tkt2565.test";
        string prefix = commit ? "tkt2565-1" : "diskfull-2";
        string[] entries = names.Where(n => Regex.IsMatch(n, "^" + Regex.Escape(prefix) + @"\.\d+\.[12]$")).ToArray();
        Assert.That(entries.Length, Is.GreaterThanOrEqualTo(4));
        Assert.That(entries.Length % 2, Is.Zero);
        Assert.That(entries, Is.EqualTo(Enumerable.Range(commit ? 1 : 2, entries.Length / 2)
            .SelectMany(n => new[] { $"{prefix}.{n}.1", $"{prefix}.{n}.2" })));
        var selected = entries.ToHashSet();
        if (commit) return ([prefix], selected);
        Assert.That(names, Does.Contain("diskfull-1.3").And.Contain("diskfull-1.5"));
        selected.UnionWith(["diskfull-1.3", "diskfull-1.5"]);
        return (["diskfull-1.3", "diskfull-1.5", prefix], selected);
    }

    internal static void Cleanup(string path, JsonElement[] events)
    {
        string? active = null;
        List<string> names = [];
        int positions = 0, total = 0;
        foreach (var row in events)
        {
            string kind = row.GetProperty("kind").GetString()!;
            if (kind == "fts-fault-block-start")
            {
                Assert.That(active, Is.Null);
                active = row.GetProperty("id").GetString();
                positions = 0;
                names.Clear();
            }
            else if (kind == "fts-fault-stop")
            {
                Assert.That(active, Is.Not.Null);
                positions++;
            }
            else if (active is not null && kind == "assertion-end")
            {
                Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("passed"));
                names.Add(row.GetProperty("id").GetString()!);
            }
            else if (kind == "fts-fault-block-end")
            {
                string[] stages = path == "test/tkt2565.test" ? [".begin", "", ".reopen"]
                    : path == "test/tkt-9d68c883.test" ? ["", ".rollback"] : ["", ".integrity"];
                Assert.That(positions, Is.Positive);
                Assert.That(names, Is.EqualTo(Enumerable.Range(1, positions)
                    .SelectMany(n => stages.Select(stage => $"{active}.{n}{stage}"))));
                total += positions;
                active = null;
            }
        }
        Assert.That(active, Is.Null);
        Assert.That(total, Is.Positive);
    }
}
