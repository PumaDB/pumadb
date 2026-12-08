using System.Text.Json;
using System.Text.RegularExpressions;

namespace PumaDB.SqliteParityTests;

internal static class M19MultiCrashEvidence
{
    internal static void Check(string path, string profile, JsonElement[] rows)
    {
        if (path != "test/crash8.test" || profile == "original/native") return;
        bool managed = profile.EndsWith("/puma", StringComparison.Ordinal);
        string[] expected = ["crash8-1.2", "crash8.2.1", "crash8-4.4", "crash8-4.7",
            .. Enumerable.Range(1, 9).SelectMany(i => new[] { $"crash8-5.{i}.1", $"crash8-5.{i}.2" })];
        if (OperatingSystem.IsWindows())
            expected = expected.Where(id => !M19Host.WindowsStorageGuard(path, id, profile)).ToArray();
        var positions = rows.Where(r => r.GetProperty("kind").GetString() == "storage-multi-crash-position").ToArray();
        var processes = rows.Where(r => r.GetProperty("kind").GetString() ==
            (managed ? "storage-crash-process" : "storage-sector-native-process")).ToArray();
        Assert.That(positions.Length, Is.GreaterThan(expected.Length));
        Assert.That(processes.Length, Is.EqualTo(positions.Length));
        var hostProcesses = rows.Where(r => r.GetProperty("kind").GetString() == "storage-native-host-process").ToArray();
        Assert.That(hostProcesses.Length, Is.EqualTo(OperatingSystem.IsWindows() && !managed ? positions.Length : 0));
        List<string> groups = [];
        HashSet<int> pids = [];
        var instances = new M19CrashProcessIdentity();
        string? previous = null;
        bool previousCut = false;
        int position = 0, cuts = 0;
        for (int i = 0; i < positions.Length; i++)
        {
            var row = positions[i];
            using var document = JsonDocument.Parse(row.GetProperty("detail").GetString()!);
            var value = document.RootElement;
            string identity = value.GetProperty("case").GetString()!;
            bool cut = value.GetProperty("cut").GetInt32() != 0;
            if (identity != previous)
            {
                Assert.That(previousCut, Is.False, "Missing terminal successful position");
                groups.Add(identity); position = 1;
            }
            else { Assert.That(previousCut, Is.True); position++; }
            Assert.That(row.GetProperty("id").GetString(), Is.EqualTo(identity));
            Assert.That(value.GetProperty("position").GetInt32(), Is.EqualTo(position));
            bool attached = identity.StartsWith("crash8-4.", StringComparison.Ordinal);
            bool repeated = identity.StartsWith("crash8-5.", StringComparison.Ordinal);
            Assert.That(value.GetProperty("file").GetString(), Is.EqualTo(attached ? "test2.db" : "test.db"));
            Assert.That(value.GetProperty("sector").GetInt32(), Is.EqualTo(4096));
            Assert.That(value.GetProperty("rows").GetInt32(), Is.EqualTo(attached ? 7 : repeated ? 64 : 6));
            Assert.That(value.GetProperty("fresh").GetInt32(), Is.EqualTo(1));
            Assert.That(value.GetProperty("originalDelay").GetInt32(), Is.EqualTo(attached ? 1 : repeated ? int.Parse(identity.Split('.')[1]) % 2 + 1 : 2));
            int seed = (i + 1) * 1009;
            Assert.That(value.GetProperty("seed").GetInt32(), Is.EqualTo(seed));
            int commits = expected.Take(2).Contains(identity) ? 2 : 1;
            Assert.That(value.GetProperty("commitCount").GetInt32(), Is.EqualTo(commits));
            var images = value.GetProperty("images").EnumerateArray().ToArray();
            Assert.That(images.Select(r => r.GetProperty("file").GetString()),
                Is.EqualTo(attached ? new[] { "test.db", "test2.db" } : new[] { "test.db" }));
            Assert.That(images.Select(r => r.GetProperty("schema").GetString()),
                Is.EqualTo(attached ? new[] { "main", "aux" } : new[] { "main" }));
            foreach (var image in images)
            {
                string before = image.GetProperty("old").GetString()!;
                string native = image.GetProperty("native").GetString()!;
                string[] prefixes = image.GetProperty("prefixes").EnumerateArray().Select(p => p.GetString()!).ToArray();
                Assert.That(image.GetProperty("integrity").GetString(), Is.EqualTo("ok"));
                Assert.That(image.GetProperty("warm").GetString(), Is.EqualTo(native));
                Assert.That(prefixes.Length, Is.LessThanOrEqualTo(commits));
                foreach (string digest in prefixes.Prepend(before).Prepend(native))
                    Assert.That(Regex.IsMatch(digest, "^[a-f0-9]{32}$"), Is.True);
                Assert.That(prefixes.Prepend(before), Does.Contain(native));
                if (!cut) { Assert.That(prefixes.Length, Is.EqualTo(commits)); Assert.That(native, Is.EqualTo(prefixes[^1])); }
            }
            var process = processes[i];
            Assert.That(process.GetProperty("id").GetString(), Is.EqualTo(identity));
            long sequence = process.GetProperty("sequence").GetInt64();
            Assert.That(sequence, Is.GreaterThan(i == 0 ? 0 : positions[i - 1].GetProperty("sequence").GetInt64()));
            Assert.That(sequence, Is.LessThan(row.GetProperty("sequence").GetInt64()));
            using var receiptDocument = JsonDocument.Parse(process.GetProperty("detail").GetString()!);
            var receipt = receiptDocument.RootElement;
            if (managed)
            {
                instances.AddManaged(receipt);
                Assert.That(receipt.GetProperty("Seed").GetInt32(), Is.EqualTo(seed));
                Assert.That(receipt.GetProperty("SectorSize").GetInt32(), Is.EqualTo(4096));
                Assert.That(receipt.GetProperty("Characteristics").GetInt32(), Is.Zero);
                Assert.That(receipt.TryGetProperty("Completed", out var completed) && completed.GetBoolean(), Is.EqualTo(!cut));
                int syncs = receipt.GetProperty("MatchingSyncs").GetInt32();
                int pending = receipt.GetProperty("PendingEntries").GetInt32();
                if (cut)
                {
                    Assert.That(syncs, Is.EqualTo(position));
                    string[] actions = receipt.GetProperty("Actions").EnumerateArray().Select(a => a.GetProperty("Action").GetString()!).ToArray();
                    Assert.That(actions.Length, Is.EqualTo(pending));
                    Assert.That(actions.All(a => a is "write" or "omit" or "tear"), Is.True);
                    foreach (var (action, field) in new[] { ("write", "Written"), ("omit", "Omitted"), ("tear", "Torn") })
                        Assert.That(actions.Count(a => a == action), Is.EqualTo(receipt.GetProperty(field).GetInt32()));
                }
                else { Assert.That(syncs, Is.LessThan(position)); Assert.That(pending, Is.Zero); }
            }
            else
            {
                Assert.That(receipt.GetProperty("cut").GetInt32(), Is.EqualTo(cut ? 1 : 0));
                Assert.That(receipt.GetProperty("exitCode").GetInt32(), Is.EqualTo(cut ? 255 : 0));
                int pid = receipt.GetProperty("pid").GetInt32();
                if (cut)
                {
                    Assert.That(pid, Is.Positive);
                    if (!OperatingSystem.IsWindows()) Assert.That(pids.Add(pid), Is.True);
                }
                else Assert.That(pid, Is.Zero);
                if (OperatingSystem.IsWindows())
                {
                    var hostProcess = hostProcesses[i];
                    Assert.That(hostProcess.GetProperty("id").GetString(), Is.EqualTo(identity));
                    Assert.That(hostProcess.GetProperty("sequence").GetInt64(), Is.LessThan(sequence));
                    using var hostDocument = JsonDocument.Parse(hostProcess.GetProperty("detail").GetString()!);
                    var host = hostDocument.RootElement;
                    instances.AddWindowsNative(host);
                    Assert.That(host.GetProperty("host").GetString(), Is.EqualTo("win32"));
                    Assert.That(host.GetProperty("exitCode").GetInt64(), Is.EqualTo(cut ? 0xffffffffL : 0));
                    Assert.That(host.GetProperty("normalizedExitCode").GetInt32(), Is.EqualTo(cut ? 255 : 0));
                    Assert.That(host.GetProperty("pid").GetInt32(), Is.Positive);
                    if (cut) Assert.That(host.GetProperty("pid").GetInt32(), Is.EqualTo(pid));
                }
            }
            if (cut) cuts++;
            previous = identity; previousCut = cut;
        }
        Assert.That(groups, Is.EqualTo(expected));
        Assert.That(previousCut, Is.False);
        Assert.That(cuts, Is.GreaterThanOrEqualTo(expected.Length));
        var copies = rows.Where(r => r.GetProperty("kind").GetString() == "storage-crash8-copy").ToArray();
        int copyCount = OperatingSystem.IsWindows() ? 0 : 9;
        Assert.That(copies.Select(r => r.GetProperty("id").GetString()), Is.EqualTo(Enumerable.Range(1, copyCount).Select(i => $"crash8-5.{i}.2")));
        Assert.That(copies.Select(r => r.GetProperty("detail").GetString()), Is.EqualTo(Enumerable.Repeat("64 57600", copyCount)));
    }
}
