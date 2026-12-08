using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19"), Category("M19OriginalSource")]
internal sealed class M19SourceTests
{
    internal static string LedgerPath => Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/admission.json");
    private sealed record Evidence(string SourceHash, Dictionary<(string Backend, string Id, int Occurrence), JsonElement> Assertions);
    private readonly Dictionary<string, Lazy<Evidence>> _runs = new(StringComparer.Ordinal);

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(LedgerPath));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray())
        foreach (var assertion in file.GetProperty("cases").EnumerateArray())
        {
            string name = assertion.GetProperty("managedTest").GetString()!;
            var data = new TestCaseData(file.GetProperty("path").GetString()!, file.GetProperty("sourceSha256").GetString()!,
                    file.GetProperty("lane").GetString()!, file.TryGetProperty("until", out var until) ? until.GetString()! : "", assertion.Clone())
                .SetName(name)
                .SetCategory("M19" + file.GetProperty("lane").GetString())
                .SetCategory(file.GetProperty("path").GetString()!.Contains("fts",StringComparison.Ordinal)
                    ? "M19FtsOriginal" : "M19OtherOriginal");
            if (name.Contains('{')) data.SetProperty(LiteralTestCaseSourceAttribute.NameProperty, name);
            yield return data;
        }
    }

    [LiteralTestCaseSource(nameof(Cases))]
    public void OriginalAssertionMatchesGoldenAndIndependentNative(string file, string hash, string lane, string until, JsonElement assertion)
    {
        if(assertion.TryGetProperty("disposition",out var disposition) && disposition.GetString()=="excluded")
            Assert.Ignore(assertion.GetProperty("reason").GetString()!);
        string id = assertion.GetProperty("id").GetString()!;
        int occurrence = assertion.GetProperty("occurrence").GetInt32();
        M19Host.RequireAssertion(file, id, occurrence);
        if (!_runs.TryGetValue(file, out var run))
        {
            run = new Lazy<Evidence>(() => Execute(file, lane, until));
            _runs.Add(file, run);
        }
        var evidence = run.Value;
        Assert.That(evidence.SourceHash, Is.EqualTo(hash), "Pinned source changed");
        var hostGolden = OperatingSystem.IsWindows() ? M19Host.WindowsTclGolden(file, id, occurrence) : null;
        foreach (string backend in new[] { "native", "puma" })
        {
            Assert.That(evidence.Assertions.TryGetValue((backend, id, occurrence), out var observed), Is.True, "Missing original parameter execution");
            Assert.That(observed.GetProperty("status").GetString(), Is.EqualTo("passed"));
            using var detail = JsonDocument.Parse(observed.GetProperty("detail").GetString()!);
            Assert.That(detail.RootElement.GetProperty("line").GetInt32(),
                Is.EqualTo(hostGolden?.Line ?? assertion.GetProperty("line").GetInt32()), "Original source location drift");
            foreach (string property in new[] { "command", "expected" })
            {
                string actual = M19JsonText.Get(detail.RootElement.GetProperty(property));
                if (property == "command" && M19ScheduleHostContracts.AssertGeneratedSourceCommand(
                    file, id, occurrence, actual, assertion)) continue;
                if (property == "expected" && hostGolden is { } golden)
                {
                    Assert.That(actual, Is.EqualTo(golden.Expected), "Original Windows Tcl ABI golden");
                    continue;
                }
                if (OperatingSystem.IsLinux() && file == "test/date4.test" && property == "expected")
                {
                    // The pinned original deliberately tests more C strftime
                    // specifiers on Linux. Its libc-generated golden and the
                    // independent native/Puma SQL results must all agree.
                    Assert.That(occurrence, Is.EqualTo(1));
                    Assert.That(id, Does.StartWith("date4-"));
                    Assert.That(int.Parse(id[6..]), Is.InRange(0, 24858));
                    using var native = JsonDocument.Parse(evidence.Assertions[("native", id, occurrence)]
                        .GetProperty("detail").GetString()!);
                    Assert.That(actual, Is.EqualTo(M19JsonText.Get(native.RootElement.GetProperty("expected"))));
                    continue;
                }
                string backendProperty=property=="expected"?"backendExpectedSha256":"backendCommandSha256";
                if(assertion.TryGetProperty(backendProperty,out var expectedByBackend))
                    Assert.That(M19JsonText.Hash(actual),Is.EqualTo(expectedByBackend.GetProperty(backend).GetString()),"Original within-engine comparison drift");
                else if (assertion.TryGetProperty(property + "Sha256", out var digest))
                    Assert.That(M19JsonText.Hash(actual), Is.EqualTo(digest.GetString()), "Original assertion drift: " + property);
                else Assert.That(actual, Is.EqualTo(assertion.GetProperty(property).ToString()), "Original assertion drift: " + property);
            }
        }
    }

    private static Evidence Execute(string source, string lane, string until)
    {
        string folder = "artifacts/m19-implementation/nunit/" + Guid.NewGuid().ToString("N");
        #if DEBUG
        const string configuration = "Debug";
        #else
        const string configuration = "Release";
        #endif
        double minutes = lane switch { "fast" => 3, "slow" or "platform" => 21, "stress" => 121, "large" => 481, _ => throw new ArgumentException("Unknown M19 lane") };
        Run("tools/m19/run.py", [source, "--lane", lane, "--output", folder, "--configuration", configuration, "--until", until], TimeSpan.FromMinutes(minutes));
        string report = folder + "/report-0-of-1.json";
        // This checks the entire file, including setup outside assertions,
        // paired typed rows, errors/counters, helper failures and missing cases.
        // Admission reads and compares complete traces. Large slow/stress
        // sources can generate gigabytes even when execution stays in budget.
        double validationMinutes = lane switch { "fast" => 3, "slow" or "platform" => 10, _ => 30 };
        Run("tools/m19/admission.py", [report], TimeSpan.FromMinutes(validationMinutes));
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root, report)));
        var result = document.RootElement.GetProperty("runs")[0];
        var assertions = new Dictionary<(string, string, int), JsonElement>();
        foreach (var backend in result.GetProperty("backends").EnumerateArray())
        {
            string name = backend.GetProperty("backend").GetString()!;
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(Path.Combine(Oracle.Root, backend.GetProperty("events").GetString()!)))
            {
                using var entry = JsonDocument.Parse(line);
                var item = entry.RootElement;
                if (item.GetProperty("kind").GetString() != "assertion-end") continue;
                string id = item.GetProperty("id").GetString()!;
                int occurrence = occurrences.GetValueOrDefault(id) + 1;
                occurrences[id] = occurrence;
                assertions.Add((name, id, occurrence), item.Clone());
            }
        }
        using var ledger = JsonDocument.Parse(File.ReadAllText(LedgerPath));
        var admitted = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(file => file.GetProperty("path").GetString() == source);
        AssertCompletePopulation(admitted.GetProperty("cases").EnumerateArray()
            .Select(item => (Id: item.GetProperty("id").GetString()!, Occurrence: item.GetProperty("occurrence").GetInt32()))
            .Where(item => !M19Host.ExcludesAssertion(source, item.Id, item.Occurrence, OperatingSystem.IsWindows())), assertions.Keys);
        return new(result.GetProperty("sha256").GetString()!, assertions);
    }

    internal static void AssertCompletePopulation(IEnumerable<(string Id, int Occurrence)> admitted,
        IEnumerable<(string Backend, string Id, int Occurrence)> observed)
    {
        // Comparing only requested owners misses assertions deleted from the
        // ledger. Reconcile both complete executions, including exclusions.
        var expected = admitted.SelectMany(item => new[]
        {
            ("native", item.Id, item.Occurrence), ("puma", item.Id, item.Occurrence)
        }).ToArray();
        Assert.That(expected, Is.Not.Empty.And.Unique, "Empty or duplicated admitted population");
        Assert.That(observed, Is.EquivalentTo(expected), "Missing or unowned original parameter execution");
    }

    internal static void Run(string tool, string[] arguments, TimeSpan timeout)
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "python" : "python3") { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["PYTHONUTF8"] = "1";
        start.ArgumentList.Add(tool);
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start M19 harness");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            Assert.That(process.WaitForExit((int)timeout.TotalMilliseconds), Is.True, "M19 harness deadline");
            Assert.That(process.ExitCode, Is.Zero, output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult());
        }
        finally
        {
            if (!process.HasExited) { process.Kill(true); process.WaitForExit(5000); }
        }
    }
}

[TestFixture, Category("ParityHarness"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AdmissionTests
{
    [Test]
    public void WindowsStorageInputsRetainPinnedCanonicalScriptsAndExactHostEdits()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-schedules.json")));
        foreach (string name in new[] { "pager1", "exclusive", "shared6", "io", "crash3", "wal2" })
        {
            string path = $"test/{name}.test";
            var owner = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == path);
            string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
            string canonical = M19OriginalSchedule.Patch(original, owner.GetProperty("patches"));
            Assert.That(M19Host.AdaptStorageSource(canonical, path, false), Is.EqualTo(canonical));
            string windows = M19Host.AdaptStorageSource(canonical, path, true);
            Assert.That(windows.Count(c => c == '\n'), Is.EqualTo(canonical.Count(c => c == '\n') + (name == "exclusive" ? 1 : 0)));
            Assert.Throws<AssertionException>(() => M19Host.AdaptStorageSource(canonical + "\n", path, true));
            if (name == "pager1")
            {
                Assert.That(windows, Does.Contain("[string length [file normalize $prefix]]!=240"));
                Assert.That(windows.Contains("$contents ne {48 480000 ok} || $extent<480000", StringComparison.Ordinal),
                    Is.True, "The pathname adjustment must preserve the 480000-byte SQL payload boundary.");
            }
        }
        Assert.That(M19Host.AdaptStorageSource("unchanged", "test/other.test", true), Is.EqualTo("unchanged"));
    }

    [Test]
    public void WindowsTclWideIntegersSelectOnlyTheTwoOriginalTypes3Branches()
    {
        const string path = "test/types3.test";
        using var ledger = JsonDocument.Parse(File.ReadAllText(M19SourceTests.LedgerPath));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == path);
        string file = Path.Combine(Oracle.Root, "vendor/sqlite/source", path);
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))),
            Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        string[] lines = File.ReadAllLines(file);
        foreach (var (id, line, golden, original) in new[]
        {
            ("types3-1.3", 32, "wideInt integer", "int integer"),
            ("types3-2.3", 75, "wideInt", "int")
        })
        {
            Assert.That(M19Host.WindowsTclGolden(path, id, 1), Is.EqualTo((line, golden)));
            Assert.That(lines[line - 1], Does.Contain("do_test " + id));
            var assertion = source.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("id").GetString() == id);
            Assert.That(assertion.GetProperty("expectedSha256").GetString(), Is.EqualTo(M19JsonText.Hash(original)));
            Assert.That(M19Host.WindowsTclGolden(path, id, 2), Is.Null);
            Assert.That(M19Host.WindowsTclGolden("test/other.test", id, 1), Is.Null);
        }
        Assert.That(lines[30], Is.EqualTo("if {[tcl_variable_type V]==\"wideInt\"} {"));
        Assert.That(lines[34], Is.EqualTo("  } {wideInt integer}"));
        Assert.That(lines[77], Is.EqualTo("} [tcl_variable_type Vx]"));
        Assert.That(source.GetProperty("cases").EnumerateArray()
            .Count(c => M19Host.WindowsTclGolden(path, c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32()) is not null), Is.EqualTo(2));
    }

    [TestCase("avtrans", 76, 76), TestCase("crash8", 18, 18)]
    [TestCase("exclusive", 7, 7), TestCase("lock", 1, 1), TestCase("nockpt", 6, 6)]
    [TestCase("pager1", 512, 508), TestCase("shared6", 7, 7)]
    [TestCase("trans", 76, 76), TestCase("wal2", 48, 48)]
    [TestCase("io", 1, 0), TestCase("rollback", 4, 0)]
    public void WindowsStorageProjectionRetainsTheExactReviewedBranchPopulation(string name, int original, int modern)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(M19SourceTests.LedgerPath)!,
            "storage-schedules.json")));
        string path = $"test/{name}.test";
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == path);
        var cases = source.GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).ToArray();
        var excluded = source.GetProperty("excluded").EnumerateArray().Select(c => c.GetProperty("id").GetString()!).ToArray();
        Assert.That(cases.Concat(excluded).Count(id => M19Host.WindowsStorageGuard(path, id, "original/native")), Is.EqualTo(original));
        Assert.That(cases.Count(id => M19Host.WindowsStorageGuard(path, id, "Normal/puma")), Is.EqualTo(modern));
        Assert.That(M19Host.WindowsStorageGuard(path, "unrelated-source-1", "Full/puma"), Is.False);
        Assert.That(M19Host.WindowsStorageGuard("test/unrelated.test", cases[0], "Normal/native"), Is.False);
    }

    [Test]
    public void WindowsAttachProjectionExcludesOnlyTheTwoOriginalUnixPermissionAssertions()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(M19SourceTests.LedgerPath));
        var cases = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/attach.test")
            .GetProperty("cases").EnumerateArray()
            .Select(c => (Id: c.GetProperty("id").GetString()!, Occurrence: c.GetProperty("occurrence").GetInt32())).ToArray();
        Assert.That(cases, Has.Length.EqualTo(112));
        Assert.That(cases.Where(c => M19Host.ExcludesAssertion("test/attach.test", c.Id, c.Occurrence, true))
            .Select(c => c.Id), Is.EquivalentTo(new[] { "attach-6.2", "attach-6.2.2" }));
        Assert.That(cases.Any(c => M19Host.ExcludesAssertion("test/attach.test", c.Id, c.Occurrence, false)), Is.False);
        Assert.That(M19Host.ExcludesAssertion("test/attach2.test", "attach-6.2", 1, true), Is.False);
        Assert.That(M19Host.ExcludesAssertion("test/attach.test", "attach-6.2", 2, true), Is.False);
    }

    [TestCase("uri", 16)]
    [TestCase("e_uri", 12)]
    public void WindowsUriProjectionRetainsEveryApplicableOriginalCase(string name, int count)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(M19SourceTests.LedgerPath)!,
            "manual-equivalents.json")));
        string path = $"test/{name}.test";
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == path);
        Assert.That(M19OriginalSchedule.FileHash(Path.Combine(Oracle.Root, "vendor/sqlite/source", path)),
            Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        var cases = source.GetProperty("cases").EnumerateArray().Select(c =>
            (Id: c.GetProperty("id").GetString()!, Occurrence: c.GetProperty("occurrence").GetInt32())).ToArray();
        Assert.That(cases.Count(c => M19Host.ExcludesEquivalentAssertion(path, c.Id, c.Occurrence, true)), Is.EqualTo(count));
        Assert.That(cases.Any(c => M19Host.ExcludesEquivalentAssertion(path, c.Id, c.Occurrence, false)), Is.False);
        Assert.That(cases.Any(c => M19Host.ExcludesEquivalentAssertion(path, c.Id, 2, true)), Is.False);
        Assert.That(cases.Any(c => M19Host.ExcludesEquivalentAssertion("test/other.test", c.Id, c.Occurrence, true)), Is.False);
    }

    [Test]
    public void OriginalCaseNamesPreserveLiteralTclBraces()
    {
        var method = new NUnit.Framework.Internal.MethodWrapper(typeof(M19AdmissionTests),
            nameof(OriginalPopulationAuditRequiresEveryOwnerAndBothExecutions));
        foreach (string token in new[] { "{a}", "{c}", "{m}", "{0}", "{2}", "{a:12}" })
        {
            string name = "M19Source[example:" + token + ":1]";
            var parameters = new NUnit.Framework.Internal.TestCaseParameters(new TestCaseData("complete").SetName(name)
                .SetProperty(LiteralTestCaseSourceAttribute.NameProperty, name));
            var test = new NUnit.Framework.Internal.Builders.NUnitTestCaseBuilder().BuildTestMethod(method, null, parameters);
            LiteralTestCaseSourceAttribute.RestoreName(test);
            Assert.That(test.Name, Is.EqualTo(name));
            Assert.That(test.FullName, Does.EndWith("." + name));
        }
    }

    [TestCase("complete"), TestCase("missing-native"), TestCase("missing-managed")]
    [TestCase("unowned"), TestCase("duplicate"), TestCase("removed-ledger-case")]
    [TestCase("empty-ledger"), TestCase("duplicate-ledger-case")]
    public void OriginalPopulationAuditRequiresEveryOwnerAndBothExecutions(string mutation)
    {
        var admitted = new List<(string, int)> { ("case", 1), ("case", 2) };
        var observed = new List<(string, string, int)>
        {
            ("native", "case", 1), ("native", "case", 2),
            ("puma", "case", 1), ("puma", "case", 2)
        };
        switch (mutation)
        {
            case "missing-native": observed.RemoveAt(0); break;
            case "missing-managed": observed.RemoveAt(2); break;
            case "unowned": observed.Add(("native", "extra", 1)); break;
            case "duplicate": observed.Add(observed[0]); break;
            case "removed-ledger-case": admitted.RemoveAt(1); break;
            case "empty-ledger": admitted.Clear(); observed.Clear(); break;
            case "duplicate-ledger-case": admitted.Add(admitted[0]); break;
        }
        if (mutation == "complete")
            Assert.DoesNotThrow(() => M19SourceTests.AssertCompletePopulation(admitted, observed));
        else
            Assert.Throws<AssertionException>(() => M19SourceTests.AssertCompletePopulation(admitted, observed));
    }

    [Test]
    public void SourceIdentitiesOwnersAndParameterExecutionsAreUnique()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(M19SourceTests.LedgerPath));
        string profiles = Path.Combine(Path.GetDirectoryName(M19SourceTests.LedgerPath)!, "comparison-profiles.json");
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(profiles))),
            Is.EqualTo(ledger.RootElement.GetProperty("comparisonProfilesSha256").GetString()), "Comparison review drift");
        if(ledger.RootElement.TryGetProperty("exclusionsSha256",out var exclusionsHash))
        {
            string exclusions=Path.Combine(Path.GetDirectoryName(M19SourceTests.LedgerPath)!,"exclusions.json");
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(exclusions))),
                Is.EqualTo(exclusionsHash.GetString()),"Scope exclusion review drift");
        }
        var identities = new HashSet<string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray())
        {
            Assert.That(File.Exists(Path.Combine(Oracle.Root, file.GetProperty("owner").GetString()!)), Is.True, "Orphan owner");
            Assert.That(file.GetProperty("setup").GetString(), Is.Not.Empty);
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var assertion in file.GetProperty("cases").EnumerateArray())
            {
                Assert.That(identities.Add(assertion.GetProperty("identity").GetString()!), Is.True, "Duplicate source identity");
                Assert.That(names.Add(assertion.GetProperty("managedTest").GetString()!), Is.True, "Duplicate NUnit owner");
                string id = assertion.GetProperty("id").GetString()!;
                int occurrence = occurrences.GetValueOrDefault(id) + 1;
                occurrences[id] = occurrence;
                Assert.That(assertion.GetProperty("occurrence").GetInt32(), Is.EqualTo(occurrence), "Missing/repeated parameter occurrence");
            }
        }
        Assert.That(names, Is.Not.Empty);
    }

    [Test]
    public void AdmissionRejectsMissingChangedAndFailedEvidence()
        => M19SourceTests.Run("tools/m19/test_admission.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void TclSupervisorOwnsDescendantsAndCountsTheirMemory()
        => M19SourceTests.Run("tools/m19/test_host.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void HostNativeProfilesPreservePinnedSourcesFeaturesAndLimits()
        => M19SourceTests.Run("tools/m19/test_native_profile.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void NativeCrashChildrenRetainActualExitStatusAndRejectUnexpectedFailures()
        => M19SourceTests.Run("tools/m19/test_native_crash_child.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void ExecutionAuditRejectsOrphanOwnersAndUnexplainedSkips()
        => M19SourceTests.Run("tools/m19/test_execution.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void ReleaseReconciliationPreservesEveryHistoricalSpanAndCurrentMapping()
        => M19SourceTests.Run("tools/m19/reconcile.py", ["--check"], TimeSpan.FromMinutes(1));

    [Test]
    public void WholeOptionalSourceReviewsRetainFrozenScopeWithoutExecutionCredit()
        => M19SourceTests.Run("tools/m19/source_boundaries.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void MixedSourcesRetainNamedOwnersAndExplicitLaterMilestoneBoundaries()
        => M19SourceTests.Run("tools/m19/mixed_review.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void QueryAndSchemaSourceSelectionCannotLoseUnregisteredFiles()
        => M19SourceTests.Run("tools/m19/audit_query_schema.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void QueryAndSchemaSourceSelectionRejectsMissingFilesAndFalseClosures()
        => M19SourceTests.Run("tools/m19/test_query_schema.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void BuiltinsAndApiSourceSelectionCannotLoseUnregisteredFiles()
        => M19SourceTests.Run("tools/m19/audit_builtins_api.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void BuiltinsAndApiSourceSelectionRejectsMissingFilesAndFalseClosures()
        => M19SourceTests.Run("tools/m19/test_builtins_api.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void FtsSourceSelectionRetainsAllOriginalsHelpersAndGuards()
        // Revalidate every event in roughly 28 GB of immutable fault evidence.
        // This is an I/O-bound audit, not a one-minute performance assertion.
        => M19SourceTests.Run("tools/m19/audit_fts.py", [], TimeSpan.FromMinutes(10));

    [Test]
    public void FtsReviewsRejectMissingOwnersFalseClosuresAndChangedContracts()
        => M19SourceTests.Run("tools/m19/test_fts.py", [], TimeSpan.FromMinutes(1));

    [Test]
    public void ManualEquivalentsRetainOriginalAssertionsAndSetup()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(M19SourceTests.LedgerPath)!, "manual-equivalents.json")));
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray())
        {
            byte[] source = File.ReadAllBytes(Path.Combine(Oracle.Root, "vendor/sqlite/source", file.GetProperty("path").GetString()!));
            Assert.That(Convert.ToHexStringLower(SHA256.HashData(source)), Is.EqualTo(file.GetProperty("sourceSha256").GetString()));
            Assert.That(File.Exists(Path.Combine(Oracle.Root, file.GetProperty("owner").GetString()!)), Is.True);
            Assert.That(file.GetProperty("adaptation").GetString(), Is.Not.Empty);
            string[] lines = Encoding.UTF8.GetString(source).Split('\n');
            void CheckSpan(JsonElement span)
            {
                string[] ownerLines = lines;
                if (span.TryGetProperty("path", out var helperPath))
                {
                    byte[] helper = File.ReadAllBytes(Path.Combine(Oracle.Root, "vendor/sqlite/source", helperPath.GetString()!));
                    Assert.That(Convert.ToHexStringLower(SHA256.HashData(helper)), Is.EqualTo(span.GetProperty("sourceSha256").GetString()));
                    ownerLines = Encoding.UTF8.GetString(helper).Split('\n');
                }
                int first = span.GetProperty("startLine").GetInt32(), last = span.GetProperty("endLine").GetInt32();
                Assert.That(first, Is.InRange(1, ownerLines.Length));
                Assert.That(last, Is.InRange(first, ownerLines.Length));
                string text = string.Join('\n', ownerLines[(first - 1)..last]) + "\n";
                Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))), Is.EqualTo(span.GetProperty("sha256").GetString()));
            }
            foreach (var span in file.GetProperty("setup").EnumerateArray()) CheckSpan(span);
            foreach (var span in file.GetProperty("helpers").EnumerateArray()) CheckSpan(span);
            foreach (var assertion in file.GetProperty("cases").EnumerateArray())
            {
                CheckSpan(assertion.GetProperty("span"));
                if (assertion.TryGetProperty("originalPlan", out var originalPlan))
                {
                    var span = assertion.GetProperty("span");
                    string original = string.Join('\n', lines[(span.GetProperty("startLine").GetInt32() - 1)..span.GetProperty("endLine").GetInt32()]);
                    string sql = assertion.GetProperty("sql").GetString()!;
                    Assert.That(sql, Is.Not.Empty, "An equivalent must execute the original SQL");
                    Assert.That(originalPlan.GetString(), Does.StartWith("QUERY PLAN"));
                    Assert.That(original, Does.Contain(sql));
                    Assert.That(original, Does.Contain(originalPlan.GetString()));
                }
                foreach (var parameter in assertion.GetProperty("parameters").EnumerateArray())
                    Assert.That(names.Add(parameter.GetProperty("managedTest").GetString()!), Is.True, "Duplicate manual parameter owner");
            }
        }
        Assert.That(names, Is.Not.Empty);
    }
}
