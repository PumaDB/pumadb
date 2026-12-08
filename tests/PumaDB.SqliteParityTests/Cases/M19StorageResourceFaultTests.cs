using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19StorageResourceFault")]
internal sealed class M19StorageResourceFaultTests
{
    private readonly HashSet<string> _native = [];

    private static IEnumerable<TestCaseData> Sources()
    {
        string path = Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-resource-faults.json");
        using var ledger = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray())
        foreach (string mode in new[] { "Normal", "Full" })
            yield return new TestCaseData(source.Clone(), mode)
                .SetName($"M19StorageResourceFault[{source.GetProperty("path").GetString()}:{mode}]");
    }

    [TestCaseSource(nameof(Sources))]
    public void EveryOriginalBlockReachesAnObservedTerminalIteration(JsonElement source, string mode)
    {
        string path = source.GetProperty("path").GetString()!;
        M19Host.RequireSource(path);
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        string[] expectedBlocks = source.GetProperty("faultBlocks").EnumerateArray().Select(v => v.GetString()!).ToArray();
        string[] ordinary = source.GetProperty("ordinaryAssertions").EnumerateArray().Select(v => v.GetString()!).ToArray();
        string[] legacyIo = source.TryGetProperty("legacyIoBlocks", out var io)
            ? io.EnumerateArray().Select(v => v.GetString()!).ToArray() : [];
        if (OperatingSystem.IsWindows())
        {
            if (path == "test/ioerr.test") expectedBlocks = expectedBlocks.Where(id => id != "ioerr-7").ToArray();
            if (path == "test/misc7.test") ordinary = ordinary.Where(id =>
                id is not ("misc7-17.3" or "misc7-17.4") && !id.StartsWith("misc7-23.", StringComparison.Ordinal)).ToArray();
        }
        if (!_native.Contains(path))
        {
            // Observers allocate through sqlite3_malloc and would change the
            // very failure positions the unchanged native source is testing.
            string output = "artifacts/m19-storage/nunit-native-faults/" + Guid.NewGuid().ToString("N");
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3")
            {
                WorkingDirectory = Oracle.Root,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (string argument in new[] { "tools/m19/run_fts_native_faults.py", "--storage", "--output", output, path })
                start.ArgumentList.Add(argument);
            if (source.TryGetProperty("nativeAllocationNeutral", out var neutral) && neutral.GetBoolean())
            {
                Assert.That(path, Is.EqualTo("test/temptrigfault.tes"));
                start.ArgumentList.Add("--storage-allocation-neutral");
            }
            if (source.TryGetProperty("nativeAssertionRepair", out var repair) && repair.GetBoolean())
            {
                Assert.That(path, Is.EqualTo("test/indexfault.test"));
                start.ArgumentList.Add("--storage-assertion-repair");
            }
            start.Environment["PYTHONUTF8"] = "1";
            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            try
            {
                Assert.That(process.WaitForExit(630_000), Is.True, "Native fault schedule exceeded its bounded deadline");
                Assert.That(process.ExitCode, Is.Zero, stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult());
            }
            finally
            {
                if (!process.HasExited) process.Kill(true);
            }
            using var report = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, output, "report.json")));
            var run = report.RootElement.GetProperty("runs")[0];
            Assert.That(run.GetProperty("complete").GetBoolean(), Is.True);
            Assert.That(run.GetProperty("exitCode").GetInt32(), Is.Zero);
            Assert.That(run.GetProperty("errors").GetInt32(), Is.Zero);
            if (path == "test/misc7.test" && !OperatingSystem.IsWindows())
                Assert.That(run.GetProperty("descriptorBudget").GetInt32(), Is.EqualTo(256));
            string[] names = JsonSerializer.Deserialize<string[]>(File.ReadAllText(
                Path.Combine(Oracle.Root, output, path, "passing-identities.json")))!;
            string[] blocks = NativeBlocks(names, legacyIo, path);
            string[] excluded = source.TryGetProperty("excludedFaultBlocks", out var exclusions)
                ? exclusions.EnumerateArray().Select(e => e.GetProperty("id").GetString()!).ToArray() : [];
            if (excluded.Length > 0)
            {
                string prefix = path switch
                {
                    "test/walfault.test" => "walfault-13.2-",
                    "test/quota.test" => "quota-5.",
                    "test/multiplex.test" => "multiplex-5.",
                    "test/shared_err.test" => "shared_err-6.",
                    "test/ioerr.test" => "ioerr-",
                    "test/malloc.test" => "malloc-malloc-",
                    "test/pagerfault.test" => "pagerfault-",
                    _ => throw new AssertionException("Unreviewed excluded fault source: " + path)
                };
                Assert.That(excluded.All(id => id.StartsWith(prefix, StringComparison.Ordinal)), Is.True);
                if (path is "test/quota.test" or "test/multiplex.test")
                    Assert.That(excluded.All(id => Regex.IsMatch(id, @"-5\.[56]-")), Is.True);
                if (path == "test/malloc.test") Assert.That(excluded, Is.EquivalentTo(new[] { 13, 14, 27, 31 }
                    .SelectMany(n => new[] { $"malloc-malloc-{n}.transient", $"malloc-malloc-{n}.persistent" })));
                if (path == "test/ioerr.test") Assert.That(excluded, Is.EquivalentTo(new[] { "ioerr-6", "ioerr-9" }));
                if (path == "test/pagerfault.test") Assert.That(excluded.All(id =>
                    new[] { "17a", "17c", "17d", "17e", "18" }.Any(n => id.StartsWith("pagerfault-" + n + "-", StringComparison.Ordinal))), Is.True);
            }
            if (OperatingSystem.IsWindows())
            {
                if (path == "test/ioerr.test") excluded = excluded.Where(id => id != "ioerr-9").ToArray();
                if (path == "test/malloc.test") excluded = excluded.Where(id =>
                    !id.StartsWith("malloc-malloc-14.", StringComparison.Ordinal)).ToArray();
            }
            Assert.That(blocks.Order(), Is.EqualTo(expectedBlocks.Concat(excluded).Order()));
            Assert.That(NativeRegularNames(path, names, legacyIo).Order(), Is.EqualTo(ordinary.Order()));
            _native.Add(path);
        }

        string retained = source.TryGetProperty("patches", out var patches) ? M19OriginalSchedule.Patch(original, patches) : original;
        if (source.TryGetProperty("modernSourceSha256", out var modernHash))
            Assert.That(M19OriginalSchedule.Hash(retained), Is.EqualTo(modernHash.GetString()));
        var events = M19TclAdapterTests.Run(retained, "puma", sourceFileName: Path.GetFileName(path),
            timeoutSeconds: source.TryGetProperty("timeoutSeconds", out var budget) ? budget.GetInt32() : 600,
            durability: mode, storageResourceFaults: true);
        M19FtsFaultTests.AssertCompleteFaultBlocks(events, expectedBlocks);
        if (path == "test/sysfault.test") M19SystemCallEvidence.AssertComplete(events);
        if (path == "test/pagerfault.test") M19PagerFaultEvidence.Check(events);
        if (path == "test/misc7.test") M19MiscStorageEvidence.Check(events);
        AssertCleanupPositions(path, events);
        AssertPreparationRows(path, events);
        AssertRequiredResources(path, events);
        AssertIoPositions(events, expectedBlocks.Where(legacyIo.Contains).ToArray());
        if (path == "test/malloc3.test") return; // The program validator owns every repeated original TEST.
        var actual = new List<string>();
        bool active = false;
        foreach (var item in events)
        {
            string kind = item.GetProperty("kind").GetString()!;
            if (kind == "fts-fault-block-start") active = true;
            else if (kind == "fts-fault-block-end") active = false;
            else if (kind == "assertion-end" && !active)
            {
                Assert.That(item.GetProperty("status").GetString(), Is.EqualTo("passed"));
                string identity = item.GetProperty("id").GetString()!;
                if (path != "test/misc7.test" || !M19MiscStorageEvidence.Descriptor(identity)) actual.Add(identity);
            }
        }
        Assert.That(actual.Order(), Is.EqualTo(ordinary.Order()), "Every ordinary original assertion must also execute");
    }

    private static bool IsFaultPosition(string name, string[] io) => io.Any(block => name.StartsWith(block + ".", StringComparison.Ordinal))
        ? io.Any(block => Regex.IsMatch(name, "^" + Regex.Escape(block) + @"\.\d+\.[1-6]$")) : Regex.IsMatch(name,
        @"^.+-(?:oom|ioerr|shmerr|seh|full|fullerr|cantopen|interrupt|tmpread|custom|vfsfault)[\w-]*\.\d+$") ||
        Regex.IsMatch(name, @"^.+\.(?:transient|persistent|ridiculous)\.\d+(?:\.\d+)?$") ||
        io.Any(block => Regex.IsMatch(name, "^" + Regex.Escape(block) + @"\.\d+\.[1-6]$"));

    private static void AssertRequiredResources(string source, JsonElement[] events)
    {
        Dictionary<string, string> required = source switch
        {
            "test/windowfault.test" => new() { ["windowfault-9-tmpread"] = "temp-read 1" },
            "test/diskfull.test" => new()
            {
                ["diskfull-1.3"] = "full 1", ["diskfull-1.5"] = "full 1", ["diskfull-2"] = "full 1"
            },
            "test/tkt2565.test" => new() { ["tkt2565-1"] = "io 1" },
            "test/tkt-9d68c883.test" => new() { ["tkt-9d68c88-2"] = "memory 0" },
            "test/indexfault.test" => new()
            {
                ["indexfault-3.1-custom"] = "open-io 0", ["indexfault-3.3-custom"] = "temp-write 0",
                ["indexfault-4.2-custom"] = "temp-read 0"
            },
            "test/walseh1.test" => new()
            {
                ["walseh1-1-seh"] = "shm 0", ["walseh1-2-seh"] = "shm 0",
                ["walseh1-3-seh"] = "shm 0", ["walseh1-4-seh"] = "shm 0",
                ["walseh1-6-seh"] = "shm 0"
            },
            _ => []
        };
        Dictionary<string, int> observed = [];
        if (source == "test/ioerr2.test")
        {
            for (int i = 0; i < M19Ioerr2Evidence.RollbackBlocks.Length; i++)
                required.Add(M19Ioerr2Evidence.RollbackBlocks[i], $"io {i % 2}");
            required.Add("ioerr2-5", "io 0");
            required.Add("ioerr2-7", "io 0");
        }
        if (source == "test/walfault.test")
            foreach (var (number, native, resource) in new[]
            {
                (2, "ioerr", "io"), (5, "shmerr", "shm"), (6, "shmerr", "shm"),
                (11, "shmerr", "shm"), (12, "ioerr", "io"), (12, "shmerr", "shm")
            })
                foreach (var (suffix, persistent) in new[] { ("transient", 0), ("persistent", 1) })
                    required.Add($"walfault-{number}-{native}-{suffix}", $"{resource} {persistent}");
        string? active = null;
        foreach (var row in events)
        {
            string kind = row.GetProperty("kind").GetString()!;
            if (kind == "fts-fault-block-start")
            {
                string id = row.GetProperty("id").GetString()!;
                active = required.ContainsKey(id) ? id : null;
                if (active is not null) Assert.That(observed.TryAdd(active, 0), Is.True);
            }
            else if (active is not null && kind == "fts-fault-start")
                Assert.That(string.Join(' ', row.GetProperty("detail").GetString()!.Split(' ').Take(2)), Is.EqualTo(required[active]));
            else if (active is not null && kind == "fts-fault-stop")
                observed[active] += int.Parse(row.GetProperty("detail").GetString()!.Split(' ')[0]) > 0 ? 1 : 0;
            else if (kind == "fts-fault-block-end") active = null;
        }
        Assert.That(observed.Keys, Is.EquivalentTo(required.Keys));
        Assert.That(observed.Values.All(count => count > 0), Is.True, "Required spill/open failure was never reached");
    }

    private static void AssertPreparationRows(string source, JsonElement[] events)
    {
        if (source != "test/pagerfault2.test") return;
        bool active = false, pending = false;
        int count = 0;
        foreach (var row in events)
        {
            string kind = row.GetProperty("kind").GetString()!;
            if (kind == "fts-fault-block-start")
                active = row.GetProperty("id").GetString() == "pagerfault2-1-oom-transient";
            else if (kind == "storage-prep-row-digest")
            {
                Assert.That(active && !pending, Is.True);
                Assert.That(row.GetProperty("id").GetString(), Is.Empty);
                string[] values = row.GetProperty("detail").GetString()!.Split(' ');
                Assert.That(values, Has.Length.EqualTo(3));
                Assert.That(int.Parse(values[0]), Is.Positive);
                Assert.That(values[1], Is.EqualTo("8192"));
                Assert.That(values[2], Is.EqualTo("9a1c1b2839ba0f9cbdf7aeeb7bfdbd59"));
                pending = true;
            }
            else if (active && kind == "fts-fault-start")
            {
                Assert.That(pending, Is.True, "Each position requires all 8192 original preparation rows");
                pending = false; count++;
            }
            else if (kind is "fts-fault-block-end" or "complete")
            {
                Assert.That(pending, Is.False);
                active = false;
            }
        }
        Assert.That(count, Is.Positive);
    }

    private static IEnumerable<string> NativeRegularNames(string path, string[] names, string[] io)
    {
        if (path == "test/misc7.test") names = M19MiscStorageEvidence.Native(names);
        if (path == "test/malloc3.test") { M19MallocProgramEvidence.Program(names); return []; }
        if (path is "test/quota.test" or "test/multiplex.test")
        {
            string prefix = Path.GetFileNameWithoutExtension(path);
            string[] retained = path == "test/quota.test"
                ? ["quota-5.3.prep", "quota-5.4.1"]
                : ["multiplex-5.3.prep", "multiplex-5.4.1", "multiplex-6.1.0", "multiplex-6.3.0"];
            string[] original = names.Where(id => !IsFaultPosition(id, io)).ToArray();
            Assert.That(original.Where(retained.Contains).Order(), Is.EqualTo(retained.Order()));
            foreach (string id in original.Except(retained))
                Assert.That(Regex.IsMatch(id, "^" + prefix + @"-[1-4]\.") ||
                    path == "test/multiplex.test" && id is "multiplex-6.0.0" or "multiplex-6.2.1" or "multiplex-6.2.2" or "multiplex-6.99",
                    Is.True, "Unreviewed optional-VFS assertion: " + id);
            return retained;
        }
        if (path == "test/ioerr2.test")
            names = names.Except(M19Ioerr2Evidence.NativePositions(names)).ToArray();
        if (M19EarlyFaultEvidence.Applies(path))
            return names.Except(M19EarlyFaultEvidence.Native(path, names).Positions);
        if (path == "test/backup_ioerr.test")
            return names.Where(name => !Regex.IsMatch(name, @"^backup_ioerr-(?:[2-9]|1[0-3])\.\d+\.\d+$"));
        var cleanup = new HashSet<int>();
        if (path == "test/malloc.test") cleanup.UnionWith(M19MallocEvidence.Native(names));
        if (path == "test/shared_err.test") cleanup.UnionWith(M19SharedFaultEvidence.Native(names));
        if (path == "test/incrvacuum_ioerr.test")
        {
            int[] positions = names.Select(name => Regex.Match(name, @"^incrvacuum-ioerr-3\.(\d+)\.1$"))
                .Where(m => m.Success).Select(m => int.Parse(m.Groups[1].Value)).ToArray();
            var cleanups = names.Select((name, i) => (Match: Regex.Match(name, @"^incrvacuum-ioerr-2\.(\d+)\.integritycheck$"), Index: i))
                .Where(pair => pair.Match.Success).ToArray();
            Assert.That(positions, Is.Not.Empty);
            Assert.That(positions, Is.EqualTo(Enumerable.Range(1, positions.Length)));
            Assert.That(cleanups.Select(pair => int.Parse(pair.Match.Groups[1].Value)), Is.EqualTo(positions));
            cleanup.UnionWith(cleanups.Select(pair => pair.Index));
        }
        if (path == "test/mallocC.test")
        {
            string[] positions = names.Where(name => Regex.IsMatch(name, @"^mallocC-1\.\d+\.[12]$")).ToArray();
            int count = (positions.Length + 1) / 2;
            Assert.That(count, Is.GreaterThan(1));
            Assert.That(positions, Is.EqualTo(Enumerable.Range(1, count).SelectMany(n =>
                (n < count ? new[] { 1, 2 } : new[] { 1 }).Select(stage => $"mallocC-1.{n}.{stage}"))));
            return names.Except(positions);
        }
        if (path == "test/mallocI.test")
        {
            for (int i = 0; i < names.Length; i++)
            {
                var match = Regex.Match(names[i], @"^mallocI-4\.(?:transient|persistent)\.(\d+)$");
                if (match.Success)
                {
                    Assert.That(i + 1, Is.LessThan(names.Length));
                    Assert.That(names[i + 1], Is.EqualTo($"mallocI-4.{match.Groups[1].Value}.2"));
                    cleanup.Add(i + 1);
                }
                if (Regex.IsMatch(names[i], @"^mallocI-4\.\d+\.2$"))
                    Assert.That(cleanup, Does.Contain(i), "Unexpected native cleanup position");
            }
            Assert.That(cleanup, Is.Not.Empty);
        }
        return names.Where((id, i) => !cleanup.Contains(i) && !IsFaultPosition(id, io));
    }

    private static void AssertCleanupPositions(string path, JsonElement[] events)
    {
        if (path == "test/malloc3.test") { M19MallocProgramEvidence.Check(events); return; }
        if (path == "test/malloc.test") { M19MallocEvidence.Check(events); return; }
        if (path == "test/shared_err.test") { M19SharedFaultEvidence.Check(events); return; }
        if (path == "test/ioerr2.test") { M19Ioerr2Evidence.Cleanup(events); return; }
        if (M19EarlyFaultEvidence.Applies(path)) { M19EarlyFaultEvidence.Cleanup(path, events); return; }
        if (path == "test/backup_ioerr.test") { M19BackupEvidence.Check(events); return; }
        if (path == "test/mallocC.test")
        {
            string? expectedCleanup = null;
            int hits = 0, cleanups = 0;
            foreach (var item in events)
            {
                string kind = item.GetProperty("kind").GetString()!, id = item.GetProperty("id").GetString()!;
                if (kind == "fts-fault-stop") hits = int.Parse(item.GetProperty("detail").ToString().Split(' ')[0]);
                else if (kind == "assertion-end" && id.StartsWith("mallocC-1.", StringComparison.Ordinal))
                {
                    Assert.That(item.GetProperty("status").GetString(), Is.EqualTo("passed"));
                    if (expectedCleanup is not null)
                    {
                        Assert.That(id, Is.EqualTo(expectedCleanup));
                        expectedCleanup = null; cleanups++;
                    }
                    else
                    {
                        Assert.That(id, Does.Match(@"^mallocC-1\.\d+\.1$"));
                        if (hits > 0) expectedCleanup = id[..^1] + "2";
                    }
                }
                else if (kind is "fts-fault-start" or "fts-fault-block-end" or "complete")
                    Assert.That(expectedCleanup, Is.Null, "Reached mallocC fault must retain its rollback assertion");
            }
            Assert.That(cleanups, Is.Positive);
            Assert.That(expectedCleanup, Is.Null);
            return;
        }
        if (path != "test/mallocI.test") return;
        string? active = null, expected = null;
        int count = 0;
        foreach (var item in events)
        {
            string kind = item.GetProperty("kind").GetString()!, id = item.GetProperty("id").GetString()!;
            switch (kind)
            {
                case "fts-fault-block-start":
                    Assert.That(expected, Is.Null);
                    active = id is "mallocI-4.transient" or "mallocI-4.persistent" ? id : null;
                    break;
                case "assertion-end":
                    if (expected is not null)
                    {
                        Assert.That(id, Is.EqualTo(expected), "Every position must retain its peer-write cleanup check");
                        Assert.That(item.GetProperty("status").GetString(), Is.EqualTo("passed"));
                        expected = null; count++;
                    }
                    else if (active is not null && id.StartsWith(active + ".", StringComparison.Ordinal))
                    {
                        int position = int.Parse(id[(active.Length + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                        expected = $"mallocI-4.{position}.2";
                    }
                    else Assert.That(Regex.IsMatch(id, @"^mallocI-4\.\d+\.2$"), Is.False, "Extra cleanup assertion");
                    break;
                case "fts-fault-start":
                case "fts-fault-block-end":
                case "complete":
                    Assert.That(expected, Is.Null, "Cleanup omitted before the next position or completion");
                    if (kind == "fts-fault-block-end") active = null;
                    break;
            }
        }
        Assert.That(count, Is.Positive);
        Assert.That(expected, Is.Null);
    }

    private static void AssertIoPositions(JsonElement[] events, string[] expectedBlocks)
    {
        string? active = null;
        bool checksum = false;
        int position = 0, hits = 0;
        var stages = new List<int>();
        var blocks = new List<string>();
        IEnumerable<int> ExpectedStages() => (checksum && hits > 0 ? new[] { 1, 2, 3, 6 } : new[] { 1, 2, 3 })
            .Concat(active == "incrvacuum-ioerr-3" ? new[] { 7 } :
                active is not null && (active.StartsWith("ioerr-", StringComparison.Ordinal) || active == "memmanage-ioerr1") ? new[] { 4, 5 } : []);
        void CompletePosition() => Assert.That(stages, Is.EqualTo(ExpectedStages()),
            "Every legacy I/O preparation, arming, result and requested checksum assertion must execute");
        foreach (var item in events)
        {
            string kind = item.GetProperty("kind").GetString()!, id = item.GetProperty("id").GetString()!;
            if (kind == "fts-fault-block-start")
            {
                string detail = item.GetProperty("detail").ToString();
                active = detail.StartsWith("legacy-ioerr ", StringComparison.Ordinal) ? id : null;
                if (active is not null)
                {
                    checksum = detail.Split(' ')[1] == "1";
                    stages.Clear(); position = 0; blocks.Add(active);
                }
            }
            else if (active is not null && kind == "fts-fault-stop")
                hits = int.Parse(item.GetProperty("detail").ToString().Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
            else if (active is not null && kind == "assertion-end")
            {
                if (active.StartsWith("shared_ioerr-", StringComparison.Ordinal) && M19SharedFaultEvidence.CleanupIdentity(id))
                {
                    Assert.That(item.GetProperty("status").GetString(), Is.EqualTo("passed"));
                    continue;
                }
                if (active == "incrvacuum-ioerr-3" && id == $"incrvacuum-ioerr-2.{position}.integritycheck")
                {
                    Assert.That(item.GetProperty("status").GetString(), Is.EqualTo("passed"));
                    Assert.That(stages, Is.EqualTo(ExpectedStages().SkipLast(1)));
                    stages.Add(7);
                    continue;
                }
                var match = Regex.Match(id, "^" + Regex.Escape(active) + @"\.(\d+)\.([1-6])$");
                Assert.That(match.Success, Is.True, "Unowned legacy I/O assertion");
                Assert.That(item.GetProperty("status").GetString(), Is.EqualTo("passed"));
                int n = int.Parse(match.Groups[1].Value), stage = int.Parse(match.Groups[2].Value);
                if (stage == 1)
                {
                    if (position > 0) CompletePosition();
                    Assert.That(n, Is.EqualTo(position + 1));
                    position = n; stages.Clear();
                }
                Assert.That(n, Is.EqualTo(position));
                Assert.That(stages, Does.Not.Contain(stage));
                stages.Add(stage);
            }
            else if (active is not null && kind == "fts-fault-block-end")
            {
                Assert.That(position, Is.Positive);
                CompletePosition(); active = null;
            }
        }
        Assert.That(active, Is.Null);
        Assert.That(blocks.Order(), Is.EqualTo(expectedBlocks.Order()));
    }

    private static string[] NativeBlocks(string[] names, string[] io, string path)
    {
        if (path == "test/malloc3.test") return M19MallocProgramEvidence.Program(names).Blocks;
        if (path == "test/ioerr2.test")
        {
            _ = M19Ioerr2Evidence.NativePositions(names);
            return [.. M19Ioerr2Evidence.RollbackBlocks, "ioerr2-5", .. NativeBlocks(names, io, "legacy-ioerr2")];
        }
        if (M19EarlyFaultEvidence.Applies(path)) return M19EarlyFaultEvidence.Native(path, names).Blocks;
        if (path == "test/backup_ioerr.test") return M19BackupEvidence.NativeBlocks(names);
        var blocks = new List<string>();
        string? previous = null;
        int lastPosition = -1;
        foreach (string name in names)
        {
            if (path == "test/mallocC.test")
            {
                if (name == "mallocC-1.1.1") blocks.Add("mallocC-1");
                continue;
            }
            var nativeIo = io.Select(block => Regex.Match(name, "^(" + Regex.Escape(block) + @")\.(\d+)\.1$"))
                .FirstOrDefault(match => match.Success);
            if (nativeIo is not null)
            {
                string block = nativeIo.Groups[1].Value;
                int position = int.Parse(nativeIo.Groups[2].Value);
                if (previous != block || position <= lastPosition) blocks.Add(block);
                previous = block; lastPosition = position;
                continue;
            }
            var legacy = Regex.Match(name, @"^(.+\.(?:transient|persistent|ridiculous))\.(\d+)$");
            if (legacy.Success)
            {
                string block = legacy.Groups[1].Value;
                int position = int.Parse(legacy.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (previous != block || position <= lastPosition) blocks.Add(block);
                previous = block; lastPosition = position;
            }
            else if (Regex.IsMatch(name, @"-(?:oom|ioerr|shmerr|seh|full|fullerr|cantopen|interrupt|tmpread|custom|vfsfault)[\w-]*\.1$"))
            {
                blocks.Add(name[..name.LastIndexOf('.')]);
                previous = null;
            }
        }
        return blocks.ToArray();
    }
}
