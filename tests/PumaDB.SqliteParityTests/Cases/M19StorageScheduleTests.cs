using System.Text.Json;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19Storage"), Category("M19StorageSchedule")]
internal sealed class M19StorageScheduleTests
{
    private readonly Dictionary<(string Path, string Profile), Dictionary<(string, int), JsonElement>> _runs = [];
    private readonly Dictionary<string, (string Original, string Modern)> _sources = [];
    private readonly Dictionary<(string Path, string Profile), string> _runFailures = [];
    private static readonly Lazy<Dictionary<string, (JsonElement Source, Dictionary<(string, int), JsonElement> Cases)>> Sources = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json")));
        var result = new Dictionary<string, (JsonElement, Dictionary<(string, int), JsonElement>)>();
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray())
        {
            var owner = source.Clone();
            result.Add(owner.GetProperty("path").GetString()!, (owner,
                owner.GetProperty("cases").EnumerateArray().ToDictionary(c =>
                    (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32()))));
        }
        return result;
    });

    private static IEnumerable<TestCaseData> Cases()
    {
        // NUnit stores arguments in its discovery metadata. Share the immutable
        // source once and pass only small identities for generated populations.
        foreach (var (path, source) in Sources.Value)
        foreach (var (identity, item) in source.Cases)
            foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
                yield return new TestCaseData(path, identity.Item1, identity.Item2, parameter.GetProperty("durability").GetString()!)
                    .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void FullOriginalAndBothWalPoliciesRetainEverySourceAssertion(string path, string id, int occurrence, string mode)
    {
        M19Host.RequireSource(path);
        if (OperatingSystem.IsWindows() && new[] { "original/native", mode + "/native", mode + "/puma" }
            .All(profile => M19Host.WindowsStorageGuard(path, id, profile)))
            Assert.Ignore($"The pinned {path}:{id} assertion is inside an explicit non-Windows source branch.");
        var owner = Sources.Value[path];
        JsonElement source = owner.Source, item = owner.Cases[(id, occurrence)];
        if (!_sources.TryGetValue(path, out var scripts))
        {
            string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
            Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
            foreach (var helper in source.GetProperty("helpers").EnumerateArray())
            {
                string text = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", helper.GetProperty("path").GetString()!));
                Assert.That(M19OriginalSchedule.Hash(text), Is.EqualTo(helper.GetProperty("sourceSha256").GetString()));
                int first = helper.GetProperty("startLine").GetInt32(), last = helper.GetProperty("endLine").GetInt32();
                string span = string.Join('\n', text.Split('\n').Skip(first - 1).Take(last - first + 1)) + "\n";
                Assert.That(M19OriginalSchedule.Hash(span), Is.EqualTo(helper.GetProperty("sha256").GetString()));
            }
            string modern = M19OriginalSchedule.Patch(original, source.GetProperty("patches"));
            Assert.That(M19OriginalSchedule.Hash(modern), Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
            modern = M19Host.AdaptStorageSource(modern, path, OperatingSystem.IsWindows());
            // Each run already reuses an immutable complete assertion capture.
            // Verify and retain the same source bytes once, avoiding hundreds
            // of gigabytes of repeated fixture patching across named cases.
            _sources.Add(path, scripts = (original, modern));
        }
        var identity = (item.GetProperty("id").GetString()!, item.GetProperty("occurrence").GetInt32());
        foreach (string profile in new[] { "original/native", mode + "/native", mode + "/puma" })
        {
            // Windows lacks the Unix VFS, syscall and legacy thread helpers.
            // Execute their native guards and require exactly zero assertions;
            // every retained managed SQL/thread operation remains required.
            bool nativeHostGuard = OperatingSystem.IsWindows() &&
                ((path is "test/lock5.test" or "test/unixexcl.test") && profile == "original/native" ||
                 (path is "test/thread1.test" or "test/thread2.test" or "test/wal64k.test") && profile.EndsWith("/native", StringComparison.Ordinal));
            if (OperatingSystem.IsWindows() && M19Host.WindowsStorageGuard(path, id, profile)) continue;
            if (_runFailures.TryGetValue((path, profile), out string? failure))
                Assert.Fail($"The complete source run already failed for {path} / {profile}: {failure}");
            if (!_runs.TryGetValue((path, profile), out var population))
            {
                try
                {
                    bool nativeOriginal = profile == "original/native";
                    // These frozen M19 goldens include the former managed
                    // sector-neighbor/padding policy. Keep that physical control
                    // explicit after native disk defaults adopted SQLite PSOW.
                    // Original/native runs and all SQL/assertion bodies stay intact.
                    bool conservativeGeometry = profile.EndsWith("/puma", StringComparison.Ordinal) &&
                        path is "test/wal.test" or "test/wal3.test" or "test/walro.test";
                    var events = Run(nativeOriginal ? scripts.Original : scripts.Modern, profile.Split('/')[1],
                        sourceFileName: Path.GetFileName(path), timeoutSeconds: source.GetProperty("timeoutSeconds").GetInt32(),
                        durability: nativeOriginal ? null : mode, nativeProfile: nativeOriginal ? "sqlite-default" : null,
                        retainSqlTrace: false, powerSafeOverwrite: conservativeGeometry ? false : null);
                    population = M19OriginalSchedule.Assertions(events);
                    if (OperatingSystem.IsWindows() && path == "test/walbig.test")
                    {
                        // The Windows port replaces only test2.c's raw marker
                        // writer. Require its real 64-bit extent and small disk
                        // allocation before accepting any source assertions.
                        var marker = events.Single(e => e.GetProperty("kind").GetString() == "storage-sparse-fixture");
                        using var receipt = JsonDocument.Parse(marker.GetProperty("detail").GetString()!);
                        var value = receipt.RootElement;
                        Assert.That(value.GetProperty("offset").GetInt64(), Is.EqualTo(5242880000L));
                        Assert.That(value.GetProperty("bytes").GetInt64(), Is.EqualTo(5242880014L));
                        Assert.That(value.GetProperty("allocatedBytes").GetInt64(), Is.LessThanOrEqualTo(
                            value.GetProperty("originalBytes").GetInt64() + 2 * 1024 * 1024));
                        Assert.That(value.GetProperty("markerHex").GetString(), Is.EqualTo("48656c6c6f2c20576f726c642100"));
                        Assert.That(value.GetProperty("method").GetString(), Is.EqualTo("FSCTL_SET_SPARSE"));
                    }
                    if (profile.EndsWith("/puma", StringComparison.Ordinal))
                    {
                        M19PowerLossEvidence.Check(path, events);
                        M19ThreadEvidence.Check(path, events);
                        M19NativeSyscallEvidence.Check(path, events);
                    }
                    M19SectorCrashEvidence.Check(path, profile, events);
                    M19IoTrafficEvidence.Check(path, profile, events);
                    M19SharedStorageEvidence.Check(path, profile, events);
                    M19PagerStorageEvidence.Check(path, profile, events);
                    M19MultiCrashEvidence.Check(path, profile, events);
                    M19CorruptionEvidence.Check(path, profile, events);
                    M19IncrementalEvidence.Check(path, profile, events);
                    // Physical frame counts, native mmap references and threshold
                    // loops have separate original/native/managed goldens. Every
                    // original body still executes, with a complete named census;
                    // no global trace equality is claimed for those I/O schedules.
                    var expected = source.GetProperty("cases").EnumerateArray()
                        .Select(c => (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32())).ToList();
                    if (nativeOriginal)
                        expected.AddRange(source.GetProperty("excluded").EnumerateArray()
                            .Select(c => (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32())));
                    Assert.That(expected, Has.Count.EqualTo(source.GetProperty(nativeOriginal ? "originalCount" : "retainedCount").GetInt32()));
                    if (OperatingSystem.IsWindows())
                    {
                        expected.RemoveAll(k => M19Host.WindowsStorageGuard(path, k.Item1, profile));
                        if (nativeHostGuard) expected.Clear();
                        if (nativeOriginal && path == "test/pragma.test")
                        {
                            // The modern source already excludes this deprecated
                            // process-global directory API. The original Windows
                            // branch must independently execute all eight cases.
                            expected.AddRange(Enumerable.Range(1, 8).Select(i => ($"pragma-20.{i}", 1)));
                        }
                    }
                    if (nativeOriginal && path == "test/pager1.test")
                    {
                        // mxPathname identities use the real fixture path length.
                        // Validate the whole 25-value range before substituting it.
                        expected.RemoveAll(k => k.Item1.StartsWith("pager1-16.1.", StringComparison.Ordinal));
                        var names = population.Keys.Where(k => k.Item1.StartsWith("pager1-16.1.", StringComparison.Ordinal)).ToArray();
                        Assert.That(names, Has.Length.EqualTo(25));
                        Assert.That(names.Select(k => k.Item2), Is.All.EqualTo(1));
                        int[] sizes = names.Select(k => int.Parse(k.Item1[12..])).Order().ToArray();
                        Assert.That(sizes, Is.EqualTo(Enumerable.Range(sizes[0], 25)));
                        expected.AddRange(names);
                    }
                    if (OperatingSystem.IsLinux() && nativeOriginal && path == "test/lock5.test")
                    {
                        // os_unix.c defaults SQLITE_ENABLE_LOCKING_STYLE to zero
                        // on Linux. The unchanged source guards unix-flock; its
                        // portable WAL counterparts still execute all 30 cases.
                        Assert.That(expected.RemoveAll(k => k.Item1.StartsWith("lock5-flock.", StringComparison.Ordinal)),
                            Is.EqualTo(13));
                    }
                    Assert.That(population.Keys, Is.EquivalentTo(expected));
                    Assert.That(population, Has.Count.EqualTo(expected.Count));
                    _runs.Add((path, profile), population);
                }
                catch (Exception error) when (error is not IgnoreException)
                {
                    // Platform skips apply independently to every named case;
                    // they must not become cached failures for later policies.
                    // A failed full source invalidates every named case. Keep
                    // the original error without repeating a long crash run
                    // thousands of times for the remaining generated names.
                    string message = error.Message;
                    _runFailures.Add((path, profile), error.GetType().Name + ": " +
                        message[..Math.Min(message.Length, 512)] +
                        " (See the first failure and retained source events for the complete diagnostic.)");
                    throw;
                }
            }
            if (nativeHostGuard) continue;
            if (OperatingSystem.IsLinux() && path == "test/lock5.test" && profile == "original/native" &&
                id.StartsWith("lock5-flock.", StringComparison.Ordinal)) continue;
            var expectedObservation = item.GetProperty("observations").GetProperty(profile);
            if (path == "test/vtab2.test" && id == "vtab2-2.3")
            {
                // The pinned original constructs this golden from Tcl's own
                // variables. Compare every policy/backend with that complete
                // native host observation, including version and package paths.
                string hostGolden = M19JsonText.Get(_runs[(path, "original/native")][identity].GetProperty("expected"));
                Assert.That(hostGolden, Does.Contain("tcl_patchLevel ").And.Contain("tcl_version "));
                Assert.That(M19JsonText.Get(population[identity].GetProperty("expected")), Is.EqualTo(hostGolden));
                Assert.That(M19OriginalSchedule.Hash(M19JsonText.Get(population[identity].GetProperty("command"))),
                    Is.EqualTo(expectedObservation.GetProperty("commandSha256").GetString()));
                continue;
            }
            if (M19Host.CheckWindowsStorageAssertion(path, id, profile, population[identity], expectedObservation)) continue;
            if (OperatingSystem.IsWindows() && path == "test/walcrash4.test" && id.EndsWith(".1", StringComparison.Ordinal))
            {
                Assert.That(expectedObservation.GetProperty("expected").GetString(), Is.EqualTo("1 {child process exited abnormally}"));
                Assert.That(M19JsonText.Get(population[identity].GetProperty("expected")), Is.EqualTo("1 {child killed: unknown signal}"));
                Assert.That(M19OriginalSchedule.Hash(M19JsonText.Get(population[identity].GetProperty("command"))),
                    Is.EqualTo(expectedObservation.GetProperty("commandSha256").GetString()));
                continue;
            }
            if (expectedObservation.TryGetProperty("expectedExpression", out var expression))
            {
                // The unchanged original computes this golden from its random
                // image's real extent. Run has already required the assertion
                // to pass; pin its expression, command and exact source owner.
                Assert.That((path, profile, id, expression.GetString()), Is.AnyOf(
                    ("test/e_vacuum.test", "original/native", "e_vacuum-1.1.1.3", "$freelist"),
                    ("test/e_vacuum.test", "original/native", "e_vacuum-1.1.3.3", "$freelist")));
                Assert.That(int.Parse(M19JsonText.Get(population[identity].GetProperty("expected"))), Is.Positive);
                Assert.That(M19OriginalSchedule.Hash(M19JsonText.Get(population[identity].GetProperty("command"))),
                    Is.EqualTo(expectedObservation.GetProperty("commandSha256").GetString()));
            }
            else M19OriginalSchedule.Check(population[identity], expectedObservation, "expected", "commandSha256");
        }
    }
}
