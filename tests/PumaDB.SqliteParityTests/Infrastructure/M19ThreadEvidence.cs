using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static class M19ThreadEvidence
{
    internal static void Check(string path, JsonElement[] events)
    {
        if (path == "test/walsetlk.test") { TimedWriters(events); return; }
        if (path is not ("test/thread1.test" or "test/thread2.test")) return;
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        var expected = Regex.Matches(source, @"^\s*thread_(\w+)\s+([A-Z*])", RegexOptions.Multiline)
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToArray();
        var operations = events.Where(e => e.GetProperty("kind").GetString() == "storage-thread-operation")
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("detail").GetString()!)).ToArray();
        Assert.That(operations.Select(e => (Text(e, "method"), Text(e, "thread"))), Is.EqualTo(expected));
        Dictionary<string, (int Thread, int Owner)> live = [];
        foreach (var operation in operations)
        {
            string method = Text(operation, "method"), name = Text(operation, "thread");
            var result = operation.GetProperty("result");
            Assert.That(Number(result, "code"), Is.Zero);
            if (method == "halt")
            {
                if (name == "*") live.Clear();
                else Assert.That(live.Remove(name), Is.True);
                Assert.That(Number(result, "liveThreads"), Is.EqualTo(live.Count));
            }
            else if (method == "swap")
            {
                string first = live.Single(p => p.Value.Thread == Number(result, "firstThread")).Key;
                string second = live.Single(p => p.Value.Thread == Number(result, "secondThread")).Key;
                Assert.That(first, Is.EqualTo(name));
                Assert.That(first, Is.Not.EqualTo(second));
                Assert.That(Number(result, "beforeFirst"), Is.EqualTo(live[first].Owner));
                Assert.That(Number(result, "beforeSecond"), Is.EqualTo(live[second].Owner));
                Assert.That(Number(result, "afterFirst"), Is.EqualTo(live[second].Owner));
                Assert.That(Number(result, "afterSecond"), Is.EqualTo(live[first].Owner));
                (live[first], live[second]) = ((live[first].Thread, live[second].Owner), (live[second].Thread, live[first].Owner));
            }
            else
            {
                var owner = (Number(result, "threadId"), Number(result, "owner"));
                Assert.That(owner.Item1, Is.Not.EqualTo(Number(result, "leaderThreadId")));
                if (method == "create")
                {
                    Assert.That(live.Values.Any(v => v.Thread == owner.Item1 || v.Owner == owner.Item2), Is.False);
                    live.Add(name, owner);
                }
                Assert.That(live[name], Is.EqualTo(owner));
            }
        }
        Assert.That(live, Is.Empty);
    }

    private static string Text(JsonElement value, string key) => value.GetProperty(key).GetString()!;
    private static int Number(JsonElement value, string key) => value.GetProperty(key).GetInt32();

    private static void TimedWriters(JsonElement[] events)
    {
        var rows = events.Where(r => Text(r, "kind").StartsWith("storage-timed-writer-", StringComparison.Ordinal)).ToArray();
        Assert.That(rows.Select(r => Text(r, "kind")), Is.EqualTo(new[] {
            "storage-timed-writer-held", "storage-timed-writer-joined", "storage-timed-writer-held", "storage-timed-writer-joined" }));
        HashSet<string> processes = [];
        for (int i = 0; i < 2; i++)
        {
            var held = Regex.Match(Text(rows[i * 2], "detail"),
                @"\Apid ([1-9][0-9]*) before \{(.*)\} after \{(.*)\} holdMilliseconds 2000\z", RegexOptions.Singleline);
            Assert.That(held.Success, Is.True);
            Assert.That(processes.Add(held.Groups[1].Value), Is.True);
            Assert.That(Text(rows[i * 2 + 1], "detail"), Is.EqualTo("pid " + held.Groups[1].Value));
            Assert.That(held.Groups[2].Value, Does.Contain("BEGIN EXCLUSIVE;"));
            Assert.That(held.Groups[2].Value, Does.Contain($"INSERT INTO x1 VALUES({(i == 0 ? "3, 4" : "7, 8")});"));
            Assert.That(held.Groups[3].Value, Does.Contain("COMMIT"));
        }
    }
}
