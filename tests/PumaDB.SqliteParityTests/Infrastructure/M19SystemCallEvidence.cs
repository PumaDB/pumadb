using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal static class M19SystemCallEvidence
{
    internal static void AssertComplete(JsonElement[] events)
    {
        string block = "";
        int? pending = null, cleanup = null;
        int persistent = 0, hits = 0, visited = 0, count = 0, mappingHits = 0, mappingBlocks = 0;
        foreach (JsonElement item in events)
        {
            string kind = item.GetProperty("kind").GetString()!;
            string detail = item.GetProperty("detail").ToString();
            switch (kind)
            {
                case "fts-fault-block-start":
                    block = item.GetProperty("id").GetString()!.Split("-vfsfault-")[0];
                    mappingHits = 0;
                    break;
                case "fts-fault-start":
                    Assert.That(pending, Is.Null); Assert.That(cleanup, Is.Null);
                    string[] start = detail.Split(' ');
                    Assert.That(start[0], Is.EqualTo("io"));
                    persistent = int.Parse(start[1]); pending = int.Parse(start[2]);
                    break;
                case "storage-native-system-fault":
                    using (var document = JsonDocument.Parse(detail))
                    {
                        var value = document.RootElement;
                        Assert.That(value.GetProperty("position").GetInt32(), Is.EqualTo(pending));
                        Assert.That(value.GetProperty("persistent").GetInt32(), Is.EqualTo(persistent));
                        int mask;
                        Dictionary<int, int> expected;
                        if (block == "sysfault-1") { mask = 1; expected = new() { [0] = 13 }; }
                        else if (block.StartsWith("sysfault-1.2.", StringComparison.Ordinal))
                        { mask = 4; expected = new() { [2] = block.EndsWith(".1", StringComparison.Ordinal) ? 12 : 84 }; }
                        else if (block.StartsWith("sysfault-1.3.", StringComparison.Ordinal))
                        {
                            int[] errors = [35, 60, 16, 4, 77, 13, 1, 11, 12];
                            mask = 16; expected = new() { [4] = errors[int.Parse(block.Split('.')[^1]) - 1] };
                        }
                        else switch (block)
                        {
                            case "sysfault-2.1": mask = 107; expected = new() { [0] = 4, [1] = 4, [3] = 4, [5] = 4, [6] = 4 }; break;
                            case "sysfault-2.2": mask = 107; expected = new() { [0] = 13, [1] = 0, [3] = 5, [5] = 0, [6] = 0 }; break;
                            case "sysfault-3": mask = 4; expected = new() { [2] = 5 }; break;
                            case "sysfault-4": mask = 128; expected = new() { [7] = 13 }; break;
                            default: throw new AssertionException("Unreviewed native syscall block: " + block);
                        }
                        Assert.That(value.GetProperty("mask").GetInt32(), Is.EqualTo(mask));
                        int[] calls = Numbers(value, "calls"), failures = Numbers(value, "failures"), errno = Numbers(value, "errors");
                        Assert.That(new[] { calls.Length, failures.Length, errno.Length }, Is.All.EqualTo(8));
                        string host = value.TryGetProperty("host", out var platform) ? platform.GetString()! : "Darwin";
                        Assert.That(host, Is.AnyOf("Linux", "Darwin"));
                        foreach (var (operation, error) in expected)
                        {
                            int actual = host == "Linux" ? error switch
                            {
                                35 => 11, 60 => 110, 77 => 37, 11 => 35, 84 => 75, _ => error
                            } : error;
                            Assert.That(errno[operation], Is.EqualTo(actual));
                        }
                        visited = value.GetProperty("visited").GetInt32(); hits = value.GetProperty("hits").GetInt32();
                        Assert.That(calls.Sum(), Is.EqualTo(visited)); Assert.That(failures.Sum(), Is.EqualTo(hits));
                        for (int i = 0; i < 8; i++)
                        {
                            Assert.That(failures[i], Is.InRange(0, calls[i]));
                            if ((mask & (1 << i)) == 0) Assert.That(calls[i], Is.Zero);
                        }
                        int required = persistent == 1 ? Math.Max(0, visited - pending!.Value + 1) : visited >= pending ? 1 : 0;
                        Assert.That(hits, Is.EqualTo(required));
                        if (block == "sysfault-4") mappingHits += hits;
                        cleanup = pending; pending = null; count++;
                    }
                    break;
                case "fts-fault-stop":
                    Assert.That(pending, Is.Null); Assert.That(cleanup, Is.Not.Null);
                    Assert.That(detail.Split(' ').Select(int.Parse), Is.EqualTo(new[] { hits, visited }));
                    break;
                case "storage-system-cleanup":
                    using (var document = JsonDocument.Parse(detail))
                    {
                        var value = document.RootElement;
                        Assert.That(value.GetProperty("position").GetInt32(), Is.EqualTo(cleanup));
                        Assert.That(value.GetProperty("openFiles").GetInt32(), Is.Zero);
                        string[] files = value.GetProperty("files").EnumerateArray().Select(e => e.GetString()!).ToArray();
                        Assert.That(files.Length, Is.InRange(1, 2));
                        Assert.That(files, Is.EqualTo(files.Length == 1 ? new[] { "test.db" } : new[] { "test.db", "test.db2" }));
                        if (block is "sysfault-2.1" or "sysfault-2.2") Assert.That(files.Length, Is.EqualTo(2));
                        cleanup = null;
                    }
                    break;
                case "fts-fault-block-end":
                    if (block == "sysfault-4") { Assert.That(mappingHits, Is.Positive); mappingBlocks++; }
                    Assert.That(pending, Is.Null); Assert.That(cleanup, Is.Null);
                    break;
                case "assertion-end": case "complete":
                    Assert.That(pending, Is.Null); Assert.That(cleanup, Is.Null, "Missing cold syscall recovery");
                    break;
            }
        }
        Assert.That(pending, Is.Null); Assert.That(cleanup, Is.Null); Assert.That(count, Is.Positive); Assert.That(mappingBlocks, Is.EqualTo(2));
    }

    private static int[] Numbers(JsonElement value, string name)
        => value.GetProperty(name).EnumerateArray().Select(n => n.GetInt32()).ToArray();
}
