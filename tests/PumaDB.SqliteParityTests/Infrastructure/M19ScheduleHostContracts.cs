using System.Text.Json;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

// Only source-defined host branches and runtime-generated native goldens live
// here. SQL results, command hashes and complete executed populations still pass
// the original Tcl checks before any comparison is adapted.
internal static class M19ScheduleHostContracts
{
    private static readonly Lazy<Dictionary<string, string>> Date3Commands = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(M19SourceTests.LedgerPath));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/date3.test");
        string reportPath = Path.Combine(Oracle.Root, source.GetProperty("executionReport").GetString()!);
        static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        }
        Assert.That(HashFile(reportPath), Is.EqualTo(source.GetProperty("executionReportSha256").GetString()));
        using var report = JsonDocument.Parse(File.ReadAllText(reportPath));
        var native = report.RootElement.GetProperty("runs").EnumerateArray()
            .Single(r => r.GetProperty("path").GetString() == "test/date3.test")
            .GetProperty("backends").EnumerateArray().Single(b => b.GetProperty("backend").GetString() == "native");
        string events = Path.Combine(Oracle.Root, native.GetProperty("events").GetString()!);
        Assert.That(HashFile(events), Is.EqualTo(native.GetProperty("eventsSha256").GetString()));
        var commands = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(events))
        {
            using var entry = JsonDocument.Parse(line);
            var row = entry.RootElement;
            if (row.GetProperty("kind").GetString() != "assertion-end") continue;
            string id = row.GetProperty("id").GetString()!;
            if (!Date3RandomIdentity(id)) continue;
            Assert.That(row.GetProperty("status").GetString(), Is.EqualTo("passed"));
            using var detail = JsonDocument.Parse(row.GetProperty("detail").GetString()!);
            commands.Add(id, M19JsonText.Get(detail.RootElement.GetProperty("command")));
        }
        Assert.That(commands, Has.Count.EqualTo(100));
        return commands;
    });

    private static bool Date3RandomIdentity(string id)
        => Regex.IsMatch(id, @"\Adate3-1\.7\.(?:[1-9]|[1-9][0-9]|100)\z", RegexOptions.CultureInvariant);

    internal static bool AssertGeneratedSourceCommand(string path, string id, int occurrence,
        string actual, JsonElement assertion)
    {
        if (!OperatingSystem.IsWindows() || path != "test/date3.test" || occurrence != 1 || !Date3RandomIdentity(id))
            return false;
        M19Host.RequireWindowsTcl32BitLong();
        string canonical = Date3Commands.Value[id];
        Assert.That(M19JsonText.Hash(canonical), Is.EqualTo(assertion.GetProperty("commandSha256").GetString()));
        Assert.That(actual, Is.EqualTo(WindowsDate3Command(canonical)),
            "The original Tcl int() narrows to a 32-bit long before subtracting 0xffffffff");
        return true;
    }

    internal static string WindowsDate3Command(string canonical)
    {
        var match = Regex.Match(canonical,
            """\A\n    execsql "SELECT coalesce\(unixepoch\((-?[0-9]+),'unixepoch'\)==\1,'NULL'\)"\n  \z""",
            RegexOptions.CultureInvariant);
        Assert.That(match.Success, Is.True, "Original date3 random-command template changed");
        string text = match.Groups[1].Value;
        long value = long.Parse(text, CultureInfo.InvariantCulture);
        Assert.That(value, Is.InRange(-4_294_967_295L, 64_424_509_439L));
        long narrowed = unchecked((int)(value + uint.MaxValue)) - (long)uint.MaxValue;
        return canonical.Replace(text, narrowed.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    internal static void AssertNativePopulation(JsonElement source,
        Dictionary<(string Id, int Occurrence), JsonElement> actual, int excluded)
    {
        string path = source.GetProperty("path").GetString()!;
        if (path == "test/trans.test")
        {
            Assert.That(excluded, Is.Zero);
            AssertTransactionPopulation(source, actual.Keys, OperatingSystem.IsWindows());
            return;
        }
        if (path == "test/fts3expr3.test")
        {
            Assert.That(excluded, Is.Zero);
            AssertExpressionMallocPopulation(actual,
                source.GetProperty("cases").EnumerateArray().Concat(source.GetProperty("excluded").EnumerateArray())
                    .Select(c => (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32())));
            return;
        }
        if (path == "test/tableapi.test")
        {
            string helper = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/malloc_common.tcl"));
            const string start = "do_test ${tn}.${zRepeat}.${::n} {";
            int first = helper.IndexOf(start, StringComparison.Ordinal) + start.Length;
            Assert.That(first, Is.GreaterThan(start.Length));
            int end = helper.IndexOf("} {1 1}", first, StringComparison.Ordinal);
            Assert.That(end, Is.GreaterThan(first));
            AssertMallocPopulation(actual, source.GetProperty("cases").EnumerateArray()
                .Select(c => (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32())), helper[first..end]);
            return;
        }

        string[] hostExtras = OperatingSystem.IsWindows() ? path switch
        {
            "test/filectrl.test" => ["filectrl-2.1", "filectrl-2.2"],
            "test/pragma.test" => Enumerable.Range(1, 8).Select(i => $"pragma-20.{i}").ToArray(),
            _ => []
        } : [];
        foreach (string id in hostExtras)
            Assert.That(actual.ContainsKey((id, 1)), Is.True, "Missing original Windows branch: " + id);
        Assert.That(actual, Has.Count.EqualTo(source.GetProperty("originalCount").GetInt32() - excluded + hostExtras.Length));
    }

    internal static void AssertTransactionPopulation(JsonElement source,
        IEnumerable<(string Id, int Occurrence)> actual, bool windows)
    {
        Assert.That(source.GetProperty("path").GetString(), Is.EqualTo("test/trans.test"));
        Assert.That(source.GetProperty("originalCount").GetInt32(), Is.EqualTo(328));
        Assert.That(source.GetProperty("retainedCount").GetInt32(), Is.EqualTo(246));
        var expected = source.GetProperty("cases").EnumerateArray()
            .Select(c => (Id: c.GetProperty("id").GetString()!, Occurrence: c.GetProperty("occurrence").GetInt32()))
            .ToHashSet();
        Assert.That(expected, Has.Count.EqualTo(246));
        // Section 8 belongs to the separate crash schedules in the WAL port,
        // but its six assertions still execute in this independent original.
        foreach (int step in Enumerable.Range(1, 6))
            Assert.That(expected.Add(($"trans-8.{step}", 1)), Is.True);

        var iterations = new HashSet<int>();
        foreach (var key in expected.ToArray())
        {
            var match = Regex.Match(key.Id, @"\Atrans-9\.([0-9]+)\.3-([0-9]+)\z", RegexOptions.CultureInvariant);
            if (!match.Success) continue;
            Assert.That(key.Occurrence, Is.EqualTo(1));
            int iteration = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.That(iterations.Add(iteration), Is.True);
            // The unchanged original guards only .4/.5 with platform==unix.
            // All 40 rollback/growth iterations and their row counts remain.
            if (!windows)
                foreach (int step in new[] { 4, 5 })
                    Assert.That(expected.Add(($"trans-9.{iteration}.{step}-{match.Groups[2].Value}", 1)), Is.True);
        }
        Assert.That(iterations, Is.EquivalentTo(Enumerable.Range(2, 38)));
        Assert.That(actual, Is.EquivalentTo(expected));
    }

    internal static void AssertMallocPopulation(Dictionary<(string Id, int Occurrence), JsonElement> actual,
        IEnumerable<(string Id, int Occurrence)> regular, string originalCommand)
    {
        var faults = actual.Where(p => p.Key.Id.StartsWith("tableapi-7.", StringComparison.Ordinal)).ToArray();
        Assert.That(actual.Keys.Except(faults.Select(p => p.Key)), Is.EquivalentTo(regular));
        foreach (var (key, value) in faults)
        {
            Assert.That(key.Occurrence, Is.EqualTo(1));
            Assert.That(key.Id, Does.Match(@"^tableapi-7\.(transient|persistent)\.(0|[1-9][0-9]*)$"));
            Assert.That(M19JsonText.Get(value.GetProperty("expected")), Is.EqualTo("1 1"));
            Assert.That(M19JsonText.Get(value.GetProperty("command")), Is.EqualTo(originalCommand));
        }
        foreach (string profile in new[] { "transient", "persistent" })
        {
            string prefix = $"tableapi-7.{profile}.";
            int[] positions = faults.Where(p => p.Key.Id.StartsWith(prefix, StringComparison.Ordinal))
                .Select(p => int.Parse(p.Key.Id[prefix.Length..])).Order().ToArray();
            // The unchanged helper stops after its first nFail==0. Reaching
            // its 50,000-position cap would not prove natural completion.
            Assert.That(positions.Length, Is.InRange(2, 50000));
            Assert.That(positions, Is.EqualTo(Enumerable.Range(0, positions.Length)));
        }
    }

    internal static void AssertExpressionMallocPopulation(Dictionary<(string Id, int Occurrence), JsonElement> actual,
        IEnumerable<(string Id, int Occurrence)> canonical)
    {
        const string prefix = "fts3expr3-fault-1-oom-";
        var faults = actual.Where(p => p.Key.Id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        Assert.That(actual.Keys.Except(faults.Select(p => p.Key)),
            Is.EquivalentTo(canonical.Where(k => !k.Id.StartsWith(prefix, StringComparison.Ordinal))));
        foreach (var (key, value) in faults)
        {
            Assert.That(key.Occurrence, Is.EqualTo(1));
            Assert.That(key.Id, Does.Match(@"\Afts3expr3-fault-1-oom-(transient|persistent)\.[1-9][0-9]*\z"));
            // The unchanged malloc_common.tcl helper emits this only after
            // the original faultsim_test_result accepts the actual result.
            Assert.That(M19JsonText.Get(value.GetProperty("command")), Is.EqualTo("list 0 ok"));
            Assert.That(M19JsonText.Get(value.GetProperty("expected")), Is.EqualTo("0 ok"));
        }
        foreach (string profile in new[] { "transient", "persistent" })
        {
            string stem = prefix + profile + ".";
            int[] positions = faults.Where(p => p.Key.Id.StartsWith(stem, StringComparison.Ordinal))
                .Select(p => int.Parse(p.Key.Id[stem.Length..], CultureInfo.InvariantCulture)).Order().ToArray();
            Assert.That(positions.Length, Is.GreaterThan(1));
            Assert.That(positions, Is.EqualTo(Enumerable.Range(1, positions.Length)));
        }
        // There is no fixed -end in this original schedule. Its complete
        // execution reaches the final ordinary tests only after nfail==0
        // ends both allocator loops; the position count varies by host.
    }

    internal static void CheckOriginal(string path, JsonElement actual, JsonElement item)
    {
        if (M19FtsRankContracts.CheckGolden(path, actual, item, modern: false)) return;
        string id = item.GetProperty("id").GetString()!;
        string expected = M19JsonText.Get(actual.GetProperty("expected"));
        if (path == "test/vtab2.test" && id == "vtab2-2.3")
        {
            // The original constructs its golden from Tcl's own sorted tcl_*
            // variables, including its version and host package directories.
            Assert.That(expected, Does.Contain("tcl_patchLevel ").And.Contain("tcl_version "));
        }
        else if (path == "test/dbstatus.test" && id == "dbstatus-1.2")
        {
            // BASESZ + 10*PAGESZ is measured by the original native script;
            // allocator/header sizes are not portable numeric constants.
            Assert.That(long.TryParse(expected, out long bytes) && bytes > 10 * 1024, Is.True);
        }
        else if (OperatingSystem.IsWindows() && path == "test/backup2.test" && id == "backup2-10")
            Assert.That(expected, Is.EqualTo("1 {cannot open source database: unable to open database file}"));
        else if (OperatingSystem.IsWindows() && path == "test/capi3.test" && id == "capi3-3.5")
            Assert.That(expected, Is.EqualTo("3 SQLITE_OK"), "Win32 ERROR_PATH_NOT_FOUND survives until close");
        else
            Assert.That(expected, Is.EqualTo(M19JsonText.Get(item.GetProperty("originalExpected"))));
        Assert.That(M19OriginalSchedule.Hash(M19JsonText.Get(actual.GetProperty("command"))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
    }

    internal static string AdaptModern(string path, string source)
    {
        if (!OperatingSystem.IsWindows()) return source;
        if (path is "test/capi3.test" or "test/capi3c.test")
        {
            const string errnoBefore = "if {[sqlite3_system_errno $database]!=2} {error {Failed open lost its native ENOENT diagnostic}}";
            const string errnoAfter = "if {[sqlite3_system_errno $database]!=3} {error {Failed open lost its native ERROR_PATH_NOT_FOUND diagnostic}}";
            Assert.That(source.Split(errnoBefore).Length - 1, Is.EqualTo(1), "Pinned missing-directory helper drift");
            return source.Replace(errnoBefore, errnoAfter, StringComparison.Ordinal);
        }
        if (path != "test/backup2.test") return source;
        const string before = "if {$::m19_backend eq \"puma\"} {set expected {1 {cannot open source database: unable to open database file}}}";
        const string after = "if {$::m19_backend eq \"puma\" || $::tcl_platform(os) eq \"Windows NT\"} {set expected {1 {cannot open source database: unable to open database file}}}";
        Assert.That(source.Split(before).Length - 1, Is.EqualTo(1), "Pinned backup directory-error helper drift");
        return source.Replace(before, after, StringComparison.Ordinal);
    }
}

[TestFixture, Category("ParityHarness"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ScheduleHostContractTests
{
    [Test]
    public void WindowsDateRandomCommandsRetainTheOriginalIntegerWidthAndSql()
    {
        static string Command(long value) =>
            $"\n    execsql \"SELECT coalesce(unixepoch({value},'unixepoch')=={value},'NULL')\"\n  ";
        foreach (var (original, windows) in new[]
        {
            (-3_369_345_183L, -3_369_345_183L), (22_034_133_996L, -3_735_669_780L),
            (24_199_748_621L, -5_865_022_451L)
        })
            Assert.That(M19ScheduleHostContracts.WindowsDate3Command(Command(original)), Is.EqualTo(Command(windows)));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.WindowsDate3Command(Command(1).Replace("==1", "==2")));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.WindowsDate3Command(Command(1).Replace("unixepoch", "julianday")));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.WindowsDate3Command(Command(long.MaxValue)));
    }

    [Test]
    public void PrefixCounterOwnershipKeepsQueryBindingsAndColumnIdentityStrict()
    {
        const string path = "ext/fts5/test/fts5prefix.test", id = "fts5prefix-3.3.0.1.a.highlight";
        static JsonElement Parameters(string type, string index, string query = "61203A2078612A") =>
            JsonSerializer.SerializeToElement(new[]
            {
                new { Name = "$idx", Value = new { Type = type, Value = index } },
                new { Name = "$query", Value = new { Type = "text-utf8", Value = query } }
            });
        var expected = Parameters("text-utf8", "30");
        var actual = Parameters("integer", "0");
        Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, actual, expected), Is.True);
        Assert.That(actual[0].GetProperty("Value").GetProperty("Type").GetString(), Is.EqualTo("integer"));
        Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, Parameters("integer", "1"), expected), Is.False);
        Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, Parameters("real", "0"), expected), Is.False);
        Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, Parameters("integer", "0", "wrong"), expected), Is.False);
        Assert.That(M19FtsContracts.CounterBindingsMatch(path, id.Replace("highlight", "rowid"), actual, expected), Is.False);
        Assert.That(M19FtsContracts.CounterBindingsMatch("test/other.test", id, actual, expected), Is.False);
    }

    [Test]
    public void LanguageCounterOwnershipAllowsOnlyTheOriginalTclLiteral()
    {
        static JsonElement Parameters(string type, string value, string name = "$lid") =>
            JsonSerializer.SerializeToElement(new[] { new { Name = name, Value = new { Type = type, Value = value } } });
        const string path = "test/fts4langid.test";
        var expected = Parameters("text-utf8", "34");
        var actual = Parameters("integer", "4");
        foreach (string id in new[] { "fts4langid-5.4.4.2", "fts4langid-5.4.4.4" })
        {
            Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, actual, expected), Is.True);
            Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, Parameters("integer", "5"), expected), Is.False);
            Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, Parameters("real", "4"), expected), Is.False);
            Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, Parameters("integer", "4", "$other"), expected), Is.False);
            Assert.That(M19FtsContracts.CounterBindingsMatch(path, id, actual, Parameters("text-utf8", "3034")), Is.False);
            Assert.That(M19FtsContracts.CounterBindingsMatch("test/other.test", id, actual, expected), Is.False);
        }
        Assert.That(M19FtsContracts.CounterBindingsMatch(path, "fts4langid-5.4.4.3", actual, expected), Is.False);
    }

    [Test]
    public void RankRoundingKeepsEveryCallbackAndTheCompleteScoreOrder()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(s => s.GetProperty("path").GetString() == M19FtsRankContracts.Source);
        foreach (var golden in source.GetProperty("cases").EnumerateArray())
        foreach (bool modern in new[] { false, true })
        {
            string value = golden.GetProperty(modern ? "modernExpected" : "originalExpected").GetString()!;
            M19FtsRankContracts.CheckGolden(M19FtsRankContracts.Source, Actual(value), golden, modern);
        }
        var item = source.GetProperty("cases").EnumerateArray()
            .Single(c => c.GetProperty("id").GetString() == "fts5ag-full-3.0.1");
        string expected = item.GetProperty("modernExpected").GetString()!;
        static JsonElement Actual(string list) => JsonSerializer.SerializeToElement(new { command = "set {} {" + list + "}", expected = list });
        Assert.That(M19FtsRankContracts.CheckGolden(M19FtsRankContracts.Source, Actual(expected), item, true), Is.True);
        Assert.Throws<AssertionException>(() => M19FtsRankContracts.CheckGolden(M19FtsRankContracts.Source,
            Actual(expected.Replace("rowcount 50", "rowcount 49", StringComparison.Ordinal)), item, true));
        Assert.Throws<AssertionException>(() => M19FtsRankContracts.CanonicalList(expected, "a AND b", true, true));
        Assert.Throws<AssertionException>(() => M19FtsRankContracts.CanonicalList(expected + " " + expected, "a AND b", false, true));
        Assert.Throws<AssertionException>(() => M19FtsRankContracts.CanonicalList(expected, "a OR z", false, true));
        Assert.Throws<AssertionException>(() => M19FtsRankContracts.CheckGolden(M19FtsRankContracts.Source,
            Actual(""), item, true));
        Assert.Throws<AssertionException>(() => M19FtsRankContracts.CheckGolden(M19FtsRankContracts.Source,
            JsonSerializer.SerializeToElement(new { command = "set other {" + expected + "}", expected }), item, true));
    }

    [Test]
    public void NativeShellCountsHonorOnlyTheOriginalWindowsGuards()
    {
        Assert.That(M19MixedSourceTests.OriginalHostCount("test/shell3.test", 16, false), Is.EqualTo(16));
        Assert.That(M19MixedSourceTests.OriginalHostCount("test/shell3.test", 16, true), Is.Zero);
        Assert.That(M19MixedSourceTests.OriginalHostCount("test/shell5.test", 52, false), Is.EqualTo(52));
        Assert.That(M19MixedSourceTests.OriginalHostCount("test/shell5.test", 52, true), Is.EqualTo(51));
        Assert.That(M19MixedSourceTests.OriginalHostCount("test/shell.test", 52, true), Is.EqualTo(52));
        Assert.Throws<AssertionException>(() => M19MixedSourceTests.OriginalHostCount("test/shell3.test", 15, true));
        Assert.Throws<AssertionException>(() => M19MixedSourceTests.OriginalHostCount("test/shell5.test", 51, true));
    }

    [Test]
    public void TransactionPopulationRetainsEveryIterationAndOnlyTheOriginalUnixGuards()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(s => s.GetProperty("path").GetString() == "test/trans.test");
        var retained = source.GetProperty("cases").EnumerateArray()
            .Select(c => (Id: c.GetProperty("id").GetString()!, Occurrence: c.GetProperty("occurrence").GetInt32()))
            .ToArray();
        var windows = retained.Concat(Enumerable.Range(1, 6).Select(i => ($"trans-8.{i}", 1))).ToArray();
        var guards = retained.Where(k => Regex.IsMatch(k.Id, @"\Atrans-9\.[0-9]+\.3-[0-9]+\z"))
            .SelectMany(k => new[] { (k.Id.Replace(".3-", ".4-", StringComparison.Ordinal), 1),
                (k.Id.Replace(".3-", ".5-", StringComparison.Ordinal), 1) }).ToArray();
        var unix = windows.Concat(guards).ToArray();
        Assert.That(guards, Has.Length.EqualTo(76));
        M19ScheduleHostContracts.AssertTransactionPopulation(source, windows, true);
        M19ScheduleHostContracts.AssertTransactionPopulation(source, unix, false);
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(source, unix, true));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(source, windows, false));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(source, windows.Skip(1), true));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(source, retained, true));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(source,
            windows.Append(("unowned", 1)), true));
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(source,
            windows.Append(windows[0]), true));
        var wrong = JsonSerializer.SerializeToElement(new { path = "test/trans.test", originalCount = 327,
            retainedCount = 246, cases = source.GetProperty("cases") });
        Assert.Throws<AssertionException>(() => M19ScheduleHostContracts.AssertTransactionPopulation(wrong, windows, true));
    }

    [Test]
    public void ExpressionMallocPopulationRetainsEveryHostPositionAndOriginalGolden()
    {
        var regular = new[] { (Id: "fts3expr3-1.1", Occurrence: 1), (Id: "fts3expr3-5.1.1", Occurrence: 1) };
        Dictionary<(string Id, int Occurrence), JsonElement> Complete(int length)
        {
            var rows = regular.ToDictionary(k => k,
                _ => JsonSerializer.SerializeToElement(new { command = "original", expected = "original" }));
            foreach (string profile in new[] { "transient", "persistent" })
            for (int i = 1; i <= length; i++)
                rows.Add(($"fts3expr3-fault-1-oom-{profile}.{i}", 1),
                    JsonSerializer.SerializeToElement(new { command = "list 0 ok", expected = "0 ok" }));
            return rows;
        }
        void Check(Dictionary<(string Id, int Occurrence), JsonElement> rows)
            => M19ScheduleHostContracts.AssertExpressionMallocPopulation(rows, regular);
        Check(Complete(3));
        Check(Complete(5));
        var gap = Complete(3);
        gap.Remove(("fts3expr3-fault-1-oom-transient.2", 1));
        Assert.Throws<AssertionException>(() => Check(gap));
        var missingProfile = Complete(3).Where(p => !p.Key.Id.Contains("persistent", StringComparison.Ordinal))
            .ToDictionary();
        Assert.Throws<AssertionException>(() => Check(missingProfile));
        var missingRegular = Complete(3);
        missingRegular.Remove(regular[1]);
        Assert.Throws<AssertionException>(() => Check(missingRegular));
        foreach (var replacement in new[]
        {
            ("list 1 ok", "0 ok"), ("list 0 ok", "1 ok"), ("list 0 other", "0 ok")
        })
        {
            var changed = Complete(3);
            changed[("fts3expr3-fault-1-oom-transient.2", 1)] =
                JsonSerializer.SerializeToElement(new { command = replacement.Item1, expected = replacement.Item2 });
            Assert.Throws<AssertionException>(() => Check(changed));
        }
        var repeated = Complete(3);
        repeated.Add(("fts3expr3-fault-1-oom-transient.2", 2), repeated[("fts3expr3-fault-1-oom-transient.2", 1)]);
        Assert.Throws<AssertionException>(() => Check(repeated));
        var extra = Complete(3);
        extra.Add(("fts3expr3-fault-1-ioerr.1", 1), extra[regular[0]]);
        Assert.Throws<AssertionException>(() => Check(extra));
    }

    [Test]
    public void NativeMallocPopulationRejectsGapsExtraOwnersAndChangedAssertions()
    {
        const string body = "original allocator loop";
        Dictionary<(string Id, int Occurrence), JsonElement> Complete()
        {
            var result = new Dictionary<(string, int), JsonElement>
            {
                [("tableapi-1.0", 1)] = JsonSerializer.SerializeToElement(new { expected = "", command = "regular" })
            };
            foreach (string profile in new[] { "transient", "persistent" })
            for (int position = 0; position < 3; position++)
                result.Add(($"tableapi-7.{profile}.{position}", 1),
                    JsonSerializer.SerializeToElement(new { expected = "1 1", command = body }));
            return result;
        }
        void Check(Dictionary<(string, int), JsonElement> actual) =>
            M19ScheduleHostContracts.AssertMallocPopulation(actual, [("tableapi-1.0", 1)], body);
        Check(Complete());
        var missing = Complete(); missing.Remove(("tableapi-7.transient.1", 1));
        Assert.Throws<AssertionException>(() => Check(missing));
        var missingProfile = Complete();
        foreach (var key in missingProfile.Keys.Where(k => k.Id.Contains("persistent")).ToArray()) missingProfile.Remove(key);
        Assert.Throws<AssertionException>(() => Check(missingProfile));
        var extra = Complete(); extra.Add(("unowned", 1), extra[("tableapi-1.0", 1)]);
        Assert.Throws<AssertionException>(() => Check(extra));
        var changed = Complete();
        changed[("tableapi-7.transient.1", 1)] = JsonSerializer.SerializeToElement(new { expected = "1 1", command = "changed" });
        Assert.Throws<AssertionException>(() => Check(changed));
    }
}
