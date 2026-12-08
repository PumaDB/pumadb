using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static class M19SectorCrashEvidence
{
    internal static void Check(string path, string profile, JsonElement[] events)
    {
        if (path is not ("test/crash2.test" or "test/crash3.test" or "test/crash6.test" or "test/crash7.test" or "test/walcrash.test" or "test/pagerfault.test") || profile == "original/native") return;
        bool pager = path == "test/pagerfault.test";
        bool devices = path == "test/crash3.test";
        bool geometry = path == "test/crash6.test";
        bool wal = path == "test/walcrash.test";
        bool vacuum = path == "test/crash7.test";
        bool managed = profile.EndsWith("/puma", StringComparison.Ordinal);
        if (devices && !managed)
        {
            var proof = events.Single(e => e.GetProperty("kind").GetString() == "storage-device-helper");
            using var helper = JsonDocument.Parse(proof.GetProperty("detail").GetString()!);
            string? frozen = Environment.GetEnvironmentVariable("PUMADB_M19_FROZEN_HARNESS");
            string pathToHelper = frozen is null ? Path.Combine(Oracle.Root, "artifacts/native/m19-crash-helper/testfixture")
                : Path.Combine(Path.GetFullPath(frozen, Oracle.Root), "testfixture-empty-crash-list");
            Assert.That(Path.GetFullPath(helper.RootElement.GetProperty("path").GetString()!), Is.EqualTo(Path.GetFullPath(pathToHelper)));
            Assert.That(helper.RootElement.GetProperty("md5").GetString(), Is.EqualTo(Convert.ToHexStringLower(MD5.HashData(File.ReadAllBytes(pathToHelper)))));
            using var receipt = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(pathToHelper)!,
                frozen is null ? "receipt.json" : "empty-crash-list-receipt.json")));
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(pathToHelper))), Is.EqualTo(receipt.RootElement.GetProperty("binarySha256").GetString()));
        }
        string[] expected = ["crash2-1.1", .. Enumerable.Range(0, 5).Select(i => $"crash2-1.2.{i}"),
            .. Enumerable.Range(1, 29).Select(i => $"crash2-2.{i}.1"),
            .. Enumerable.Range(1, 9).Select(i => $"crash2-3.{i}.1")];
        if (devices) expected = [.. Enumerable.Range(1, 60).Select(i => $"crash3-1.{i}.2"),
            .. Enumerable.Range(1, 8).SelectMany(p => Enumerable.Range(0, 100).Select(i => $"crash3-2.{p}.{i}")),
            .. Enumerable.Range(0, 10).Select(i => $"crash3-3.{i}.crash")];
        if (geometry) expected = [.. new[] { 1, 2 }.SelectMany(p => Enumerable.Range(0, 10).Select(i => $"crash6-{p}.{i}.crash")),
            .. Enumerable.Range(0, 30).Select(i => $"crash6-3.{i}.2")];
        if (vacuum) expected = [.. Enumerable.Range(0, 2).SelectMany(_ => Enumerable.Range(1, 63).Select(i => $"crash7-1.{i}.crash")),
            .. Enumerable.Range(1, 20).Select(i => $"crash7-2.{i}.1")];
        if (wal) expected = [.. new[] { 1, 2, 4, 5, 6, 7 }.SelectMany(p => Enumerable.Range(1, 99)
            .SelectMany(i => (p < 3 ? new[] { 1, 4 } : new[] { 1 }).Select(t => $"walcrash-{p}.{i}.{t}")))];
        if (pager) expected = [.. Enumerable.Range(1, 49).Select(i => $"pagerfault-21.crash.{i}.1")];
        var positions = events.Where(e => e.GetProperty("kind").GetString() == "storage-sector-position").ToArray();
        var processes = events.Where(e => e.GetProperty("kind").GetString() ==
            (managed ? "storage-crash-process" : "storage-sector-native-process")).ToArray();
        Assert.That(processes.Length, Is.EqualTo(positions.Length));
        var hostProcesses = events.Where(e => e.GetProperty("kind").GetString() == "storage-native-host-process").ToArray();
        Assert.That(hostProcesses.Length, Is.EqualTo(OperatingSystem.IsWindows() && !managed ? positions.Length : 0));
        var groups = new List<string>();
        var pids = new HashSet<int>();
        var instances = new M19CrashProcessIdentity();
        string? active = null;
        int previousPosition = 0, cuts = 0;
        bool previousCut = false;
        for (int i = 0; i < positions.Length; i++)
        {
            using var document = JsonDocument.Parse(positions[i].GetProperty("detail").GetString()!);
            var value = document.RootElement;
            string identity = value.GetProperty("case").GetString()!;
            Assert.That(positions[i].GetProperty("id").GetString(), Is.EqualTo(identity));
            int position = value.GetProperty("position").GetInt32();
            if (identity != active)
            {
                Assert.That(previousCut, Is.False, "Missing terminal position");
                groups.Add(identity); active = identity;
                Assert.That(position, Is.EqualTo(identity == "crash2-1.1" ? 500 : 1));
            }
            else
            {
                Assert.That(previousCut, Is.True, "Position after terminal success");
                Assert.That(position, Is.EqualTo(previousPosition + 1));
            }
            int phase = int.Parse(identity.Split('-')[1].Split('.')[0]), round = int.Parse(identity.Split('.')[pager ? 2 : 1]);
            int sector = devices || geometry || vacuum ? 4096 : phase == 1 ? 2048 : 1024 * (1 << (round % 4));
            int device = !devices ? 0 : phase == 1 ? 1 : phase == 3 ? 3 : round is 1 or 3 or 6 or 7 ? 2 : 4;
            string target = vacuum ? groups.Count is > 63 and <= 126 ? "test.db-wal" : "test.db" : geometry ? "test.db" : (devices ? phase == 1 && round % 2 == 1 || phase == 2 && round > 2 : phase == 2) ? "test.db-wal" : "test.db";
            int delay = vacuum ? 1 : geometry ? phase == 1 ? 2 : 1 : devices ? phase != 2 || round <= 4 ? 1 : round <= 6 ? 2 : 3
                : identity == "crash2-1.1" ? 500 : phase == 2 ? round % 5 + 1 : 1;
            if (wal)
            {
                sector = phase is 6 or 7 ? 512 : 4096;
                target = phase == 7 ? "test.db" : "test.db-wal";
                delay = identity.EndsWith(".4", StringComparison.Ordinal) ? 2 : phase switch
                { 1 => 4, 2 => 5, 4 => 4, 5 => 13, 6 => 14, 7 => 3, _ => throw new AssertionException("Unknown WAL phase") };
            }
            if (pager)
            {
                sector = 4096; target = "test.db"; delay = 1;
                Assert.That(value.GetProperty("reservedBytes").GetInt32(), Is.EqualTo(16));
            }
            string processIdentity = devices && phase == 3 || geometry && phase < 3 ? "" : identity;
            Assert.That(value.GetProperty("sector").GetInt32(), Is.EqualTo(sector));
            if (devices) Assert.That(value.GetProperty("device").GetInt32(), Is.EqualTo(device));
            Assert.That(value.GetProperty("file").GetString(), Is.EqualTo(target));
            Assert.That(value.GetProperty("originalDelay").GetInt32(), Is.EqualTo(delay));
            int seed = wal ? groups.Count : pager ? round : vacuum && phase == 2 ? round - 1 : (i + 1) * 1009;
            Assert.That(value.GetProperty("seed").GetInt32(), Is.EqualTo(seed));
            if (vacuum)
            {
                Assert.That(value.GetProperty("pageSize").GetInt32(), Is.EqualTo(phase == 1 ? 1024 * (1 << (round % 4)) : 1024));
                Assert.That(value.GetProperty("requestedPageSize").GetInt32(), Is.EqualTo(phase == 1 ? 1024 * (1 << ((round >> 2) % 4)) : 1024));
                int rows = phase == 1 ? 16 * ((round & 16) != 0 ? 2 : 1) * ((round & 32) != 0 ? 2 : 1) * ((round & 8) != 0 ? 2 : 1) * ((round & 4) != 0 ? 2 : 1) : 8192;
                Assert.That(value.GetProperty("rows").GetInt32(), Is.EqualTo(rows));
                Assert.That(value.GetProperty("originalSeed").GetInt32(), Is.EqualTo(phase == 1 ? -1 : round - 1));
                Assert.That(value.GetProperty("old").GetString(), Is.EqualTo(value.GetProperty("candidate").GetString())
                    .And.EqualTo(value.GetProperty("managed").GetString()));
            }
            Assert.That(value.GetProperty("integrity").GetString(), Is.EqualTo("ok"));
            string old = value.GetProperty("old").GetString()!, candidate = value.GetProperty("candidate").GetString()!,
                native = value.GetProperty("native").GetString()!, observed = value.GetProperty("managed").GetString()!;
            foreach (string digest in new[] { old, native, observed }) Assert.That(Regex.IsMatch(digest, "^[a-f0-9]{32}$"), Is.True);
            Assert.That(candidate == "" || Regex.IsMatch(candidate, "^[a-f0-9]{32}$"), Is.True);
            Assert.That(native, Is.EqualTo(observed));
            bool cut = value.GetProperty("cut").GetInt32() == 1;
            string[] prefixes = geometry || wal ? value.GetProperty("prefixes").EnumerateArray().Select(p => p.GetString()!).ToArray() : [candidate];
            if (geometry)
            {
                Assert.That(value.GetProperty("pageSize").GetInt32(), Is.EqualTo(phase == 1 ? 4096 : phase == 2 ? 2048 : 1024 * (1 << (round % 4))));
                Assert.That(prefixes.Length, Is.LessThanOrEqualTo(phase == 1 ? 2 : 1));
                foreach (string prefix in prefixes) Assert.That(Regex.IsMatch(prefix, "^[a-f0-9]{32}$"), Is.True);
                Assert.That(candidate, Is.EqualTo(prefixes.LastOrDefault() ?? ""));
                if (!cut) Assert.That(prefixes.Length, Is.EqualTo(phase == 1 ? 2 : 1));
            }
            if (wal)
            {
                int commits = identity.EndsWith(".4", StringComparison.Ordinal) ? 2 : phase switch
                { 1 or 2 => 4, 4 => 3, 5 => 11, 6 => 12, 7 => 2, _ => throw new AssertionException("Unknown WAL phase") };
                Assert.That(value.GetProperty("commitCount").GetInt32(), Is.EqualTo(commits));
                Assert.That(value.GetProperty("pageSize").GetInt32(), Is.EqualTo(phase == 7 ? new[] { 512, 1024, 2048, 4096, 8192, 16384 }[round % 6] : 1024));
                Assert.That(prefixes.Length, Is.LessThanOrEqualTo(commits));
                foreach (string prefix in prefixes) Assert.That(Regex.IsMatch(prefix, "^[a-f0-9]{32}$"), Is.True);
                Assert.That(candidate, Is.EqualTo(prefixes.LastOrDefault() ?? ""));
                if (!cut) Assert.That(prefixes.Length, Is.EqualTo(commits));
            }
            if (cut)
            {
                cuts++;
                Assert.That(identity, Is.Not.EqualTo("crash2-1.1"));
                Assert.That(prefixes.Prepend(old), Does.Contain(observed));
            }
            else Assert.That(observed, Is.EqualTo(candidate));
            var process = processes[i];
            Assert.That(process.GetProperty("id").GetString(), Is.EqualTo(processIdentity));
            Assert.That(process.GetProperty("sequence").GetInt64(), Is.GreaterThan(i == 0 ? 0 : positions[i - 1].GetProperty("sequence").GetInt64())
                .And.LessThan(positions[i].GetProperty("sequence").GetInt64()));
            using var receiptDocument = JsonDocument.Parse(process.GetProperty("detail").GetString()!);
            var receipt = receiptDocument.RootElement;
            if (managed)
            {
                instances.AddManaged(receipt);
                Assert.That(receipt.GetProperty("Seed").GetInt32(), Is.EqualTo(seed));
                Assert.That(receipt.GetProperty("SectorSize").GetInt32(), Is.EqualTo(sector));
                Assert.That(receipt.GetProperty("Characteristics").GetInt32(), Is.EqualTo(device));
                Assert.That(receipt.TryGetProperty("Completed", out var complete) && complete.GetBoolean(), Is.EqualTo(!cut));
                Assert.That(receipt.GetProperty("MatchingSyncs").GetInt32(), cut ? Is.EqualTo(position) : Is.LessThan(position));
                if (!cut) Assert.That(receipt.GetProperty("PendingEntries").GetInt32(), Is.Zero);
                else
                {
                    var actions = receipt.GetProperty("Actions").EnumerateArray().Select(a => a.GetProperty("Action").GetString()).ToArray();
                    Assert.That(actions.Length, Is.EqualTo(receipt.GetProperty("PendingEntries").GetInt32()));
                    Assert.That(actions.All(a => a is "write" or "omit" or "tear"), Is.True);
                    foreach (var (action, field) in new[] { ("write", "Written"), ("omit", "Omitted"), ("tear", "Torn") })
                        Assert.That(actions.Count(a => a == action), Is.EqualTo(receipt.GetProperty(field).GetInt32()));
                }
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
                if (hostProcesses.Length != 0)
                {
                    var hostEvent = hostProcesses[i];
                    Assert.That(hostEvent.GetProperty("id").GetString(), Is.EqualTo(processIdentity));
                    Assert.That(hostEvent.GetProperty("sequence").GetInt64(), Is.LessThan(process.GetProperty("sequence").GetInt64()));
                    using var hostDocument = JsonDocument.Parse(hostEvent.GetProperty("detail").GetString()!);
                    var host = hostDocument.RootElement;
                    instances.AddWindowsNative(host);
                    Assert.That(host.GetProperty("host").GetString(), Is.EqualTo("win32"));
                    Assert.That(host.GetProperty("pid").GetInt32(), Is.Positive);
                    if (cut) Assert.That(host.GetProperty("pid").GetInt32(), Is.EqualTo(pid));
                    Assert.That(host.GetProperty("exitCode").GetInt64(), Is.EqualTo(cut ? uint.MaxValue : 0));
                    Assert.That(host.GetProperty("normalizedExitCode").GetInt32(), Is.EqualTo(cut ? 255 : 0));
                }
            }
            previousPosition = position; previousCut = cut;
        }
        Assert.That(groups, Is.EqualTo(expected));
        Assert.That(previousCut, Is.False);
        Assert.That(cuts, Is.GreaterThanOrEqualTo(expected.Length - (devices || geometry || vacuum || wal || pager ? 0 : 1)));
    }
}
