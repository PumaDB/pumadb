using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static class M19Host
{
    internal static void RequireWindowsTcl32BitLong()
        => Assert.That(WindowsTclHas32BitLong.Value, Is.True);

    private static readonly Lazy<bool> WindowsTclHas32BitLong = new(() =>
    {
        // Win64 Tcl uses LLP64: an eight-byte pointer does not imply an
        // eight-byte Tcl word. Verify the prerequisite rather than faking it.
        var events = M19TclAdapterTests.Run("""
            do_test m19-windows-tcl-abi {
              list $::tcl_platform(platform) $::tcl_platform(wordSize) $::tcl_platform(pointerSize)
            } {windows 4 8}
            finish_test
            """, "native");
        Assert.That(M19OriginalSchedule.Assertions(events).Keys,
            Is.EqualTo(new[] { ("m19-windows-tcl-abi", 1) }));
        return true;
    });

    private static readonly Lazy<Dictionary<string, JsonElement>> WindowsStorageContracts = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-windows-contracts.json")));
        return document.RootElement.GetProperty("files").EnumerateArray()
            .ToDictionary(item => item.GetProperty("path").GetString()!, item => item.Clone());
    });

    internal static string AdaptStorageSource(string source, string path, bool windows)
    {
        if (!windows || !WindowsStorageContracts.Value.TryGetValue(path, out var owner)) return source;
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(owner.GetProperty("modernSourceSha256").GetString()),
            "Windows storage input drift");
        foreach (var patch in owner.GetProperty("patches").EnumerateArray())
        {
            string before = patch.GetProperty("old").GetString()!;
            Assert.That(source.Split(before).Length - 1, Is.EqualTo(patch.GetProperty("count").GetInt32()));
            source = source.Replace(before, patch.GetProperty("new").GetString(), StringComparison.Ordinal);
        }
        return source;
    }

    internal static bool CheckWindowsStorageAssertion(string path, string id, string profile,
        JsonElement actual, JsonElement canonical)
    {
        if (!OperatingSystem.IsWindows() || !WindowsStorageContracts.Value.TryGetValue(path, out var owner)) return false;
        foreach (var assertion in owner.GetProperty("assertions").EnumerateArray())
        {
            if (assertion.GetProperty("id").GetString() != id ||
                !assertion.GetProperty("profiles").EnumerateArray().Any(p => p.GetString() == profile)) continue;
            string expected = assertion.TryGetProperty("expected", out var golden)
                ? golden.GetString()! : M19JsonText.Get(canonical.GetProperty("expected"));
            Assert.That(M19JsonText.Get(actual.GetProperty("expected")), Is.EqualTo(expected));
            string command = M19JsonText.Get(actual.GetProperty("command"));
            if (assertion.TryGetProperty("commandRemove", out var removed))
            {
                string change = removed.GetString()!;
                Assert.That(command.Split(change).Length - 1, Is.EqualTo(1));
                command = command.Replace(change, "", StringComparison.Ordinal);
            }
            Assert.That(M19OriginalSchedule.Hash(command), Is.EqualTo(canonical.GetProperty("commandSha256").GetString()));
            return true;
        }
        return false;
    }

    internal static (int Line, string Expected)? WindowsTclGolden(string source, string id, int occurrence)
        => (source, id, occurrence) switch
        {
            // Tcl's long is 32 bits on Windows. These original assertions
            // deliberately select wideInt instead of the LP64 int branch.
            ("test/types3.test", "types3-1.3", 1) => (32, "wideInt integer"),
            ("test/types3.test", "types3-2.3", 1) => (75, "wideInt"),
            _ => null
        };

    internal static bool ExcludesAssertion(string source, string id, int occurrence, bool windows)
        => windows && source == "test/attach.test" && occurrence == 1 && id is "attach-6.2" or "attach-6.2.2";

    internal static bool ExcludesEquivalentAssertion(string source, string id, int occurrence, bool windows)
    {
        if (!windows || occurrence != 1) return false;
        // Original URI guards retain Unix-only filenames (including ':' and
        // '?') and URI-configuration probes. Both complete native and modern
        // schedules execute these guards on the real host.
        return source switch
        {
            "test/uri.test" => Regex.IsMatch(id, @"^uri-(?:1\.(?:12|15|16)\.[1-4]|2\.(?:13|14)\.[12])$", RegexOptions.CultureInvariant),
            "test/e_uri.test" => Regex.IsMatch(id, @"^e_uri-(?:1\.[1-8]|2\.[1-4])$", RegexOptions.CultureInvariant),
            _ => false
        };
    }

    internal static void RequireAssertion(string source, string id, int occurrence)
    {
        RequireSource(source);
        if (ExcludesAssertion(source, id, occurrence, OperatingSystem.IsWindows()))
            Assert.Ignore($"{source}:{id} is inside the original Unix-only permission branch (lines 762–781).");
    }

    internal static bool WindowsStorageGuard(string source, string id, string profile)
    {
        // Only explicit guards in the pinned originals. Modern scripts retain
        // these guards unless their entire rollback-only block was removed.
        string? pattern = source switch
        {
            "test/avtrans.test" => @"^avtrans-9\.\d+\.[45]-\d+$", // 906–921
            "test/trans.test" => @"^trans-9\.\d+\.[45]-\d+$", // 974–989
            "test/crash8.test" => @"^crash8-5\.[1-9]\.[12]$", // 359–419
            "test/exclusive.test" => @"^exclusive-3\.[0-6]$", // 255–321
            "test/lock.test" => @"^lock-1\.22$", // 148–156
            "test/nockpt.test" => @"^nockpt-2\.[0-5]$", // 64–141
            "test/shared6.test" => @"^shared6-2\.(?:[1-5]|X)$", // 142–180
            "test/wal2.test" => @"^wal2-1[23]\.", // 1041–1213
            "test/pager1.test" => @"^pager1-(?:13\.[12]\.2\.\d+\.[1-4]|13\.2\.1|31\.1|33\.[12])$",
            "test/io.test" when profile == "original/native" => @"^io-4\.2\.2$",
            "test/rollback.test" when profile == "original/native" => @"^rollback-2\.[1-4]$",
            _ => null
        };
        if (pattern is not null && Regex.IsMatch(id, pattern, RegexOptions.CultureInvariant)) return true;
        return source == "test/pager1.test" && profile == "original/native" &&
            Regex.IsMatch(id, @"^pager1\.4\.2\.[2-5]$", RegexOptions.CultureInvariant);
    }

    internal static void RequireSource(string source)
    {
        if (!OperatingSystem.IsWindows()) return;
        string name = Path.GetFileName(source);
        if (name is "fts5bigpl.test" or "fts5dlidx.test" or "fts5corruptbig.test")
        {
            Assert.That(WindowsTclHas32BitLong.Value, Is.True);
            Assert.Ignore($"The pinned {name} returns before its assertions when Tcl wordSize is below 8; the actual Windows Tcl ABI is wordSize=4, pointerSize=8.");
        }
        // These originals return before their first assertion on Windows.
        // Keep each NUnit identity visible as an explicit host exclusion.
        if (name is "chunksize.test" or "external_reader.test" or "readonly.test" or
            "pager4.test" or "symlink.test" or "syscall.test" or "walrestart.test" or
            "walro.test" or "sync2.test" or "journal1.test" or "journal3.test" or "pagerfault.test")
            Assert.Ignore($"The pinned {name} source explicitly excludes Windows before running its assertions.");
        if (name is "sysfault.test" or "oserror.test" or "mmap2.test")
            Assert.Ignore($"The pinned {name} source requires SQLite's Unix test_syscall helper, which is absent from its Windows fixture.");
    }

    internal static void ConfigureTcl(ProcessStartInfo start, string nativeFolder, string executable = "testfixture")
    {
        start.FileName = Path.Combine(nativeFolder, executable + (OperatingSystem.IsWindows() ? ".exe" : ""));
        Assert.That(File.Exists(start.FileName), Is.True, "Build the pinned Tcl fixture with tools/m19/build.py or build_windows.py.");
        if (OperatingSystem.IsWindows())
        {
            string library = Path.Combine(nativeFolder, "tcl8.6");
            Assert.That(Directory.Exists(library), Is.True, "The frozen harness must include the Tcl runtime.");
            start.Environment["TCL_LIBRARY"] = library.Replace('\\', '/');
        }
        start.Environment["PYTHONUTF8"] = "1";
    }
}
