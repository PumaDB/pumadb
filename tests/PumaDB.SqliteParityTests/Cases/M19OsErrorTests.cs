using System.Diagnostics;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Storage")]
internal sealed class M19OsErrorTests
{
    private static string Original()
    {
        const string path = "test/oserror.test";
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        return source;
    }

    [Test, Category("SqliteSlow")]
    public void CompleteNativeOsErrorSourceIncludesDescriptorExhaustionAndEveryLog()
    {
        var cases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(Original(), "native",
            sourceFileName: "oserror.test", nativeProfile: "sqlite-default", retainSqlTrace: false,
            timeoutSeconds: 600, enableOsExhaustion: true));
        string[] required = ["1.1.1", "1.1.2", "1.2.1", "1.2.2", "1.3.1", "1.3.2",
            "1.4.1", "1.4.2", "2.1.1", "2.1.2", "2.1.3"];
        foreach (string id in required) Assert.That(cases.ContainsKey(("oserror-" + id, 1)), Is.True);
        var close = cases[("oserror-1.1.2", 1)].GetProperty("expected").GetString();
        Assert.That(close, Is.AnyOf("0", "1"));
        Assert.That(cases.ContainsKey(("oserror-1.1.3", 1)), Is.EqualTo(close == "1"));
        Assert.That(cases.Count, Is.EqualTo(required.Length + (close == "1" ? 1 : 0)));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full), Category("SqliteSlow")]
    public void AllTwentyThousandOpenAttemptsOrTheActualOsLimitReleaseEveryOwner(Durability mode)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
            Assert.Ignore("This original Unix ENFILE/EMFILE branch requires its real host.");
        _ = Original();
        string output = "artifacts/m19-storage/os-errors/" + Guid.NewGuid().ToString("N");
        var start = new ProcessStartInfo("python3")
            { WorkingDirectory = Oracle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { "tools/m19/run_os_errors.py", "--output", output, "--mode", mode.ToString() })
            start.ArgumentList.Add(arg);
        #if DEBUG
        start.ArgumentList.Add("--configuration"); start.ArgumentList.Add("Debug");
        #endif
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        try
        {
            Assert.That(process.WaitForExit(630_000), Is.True, "Descriptor child exceeded its resource budget");
            Assert.That(process.ExitCode, Is.Zero, stderr.GetAwaiter().GetResult() + " Evidence: " + output);
        }
        finally { if (!process.HasExited) { process.Kill(true); process.WaitForExit(); } }
        using var document = JsonDocument.Parse(stdout.GetAwaiter().GetResult());
        var result = document.RootElement.GetProperty("result");
        Assert.That(result.GetProperty("maximum").GetInt32(), Is.EqualTo(20000));
        int opened = result.GetProperty("opened").GetInt32();
        Assert.That(opened, Is.InRange(1, 20000));
        Assert.That(result.GetProperty("reachedOsLimit").GetBoolean(), Is.EqualTo(opened < 20000));
        Assert.That(result.GetProperty("code").GetInt32(), Is.EqualTo(opened == 20000 ? 0 : 14));
        Assert.That(result.GetProperty("handlesAtLimit").GetInt32(), Is.GreaterThanOrEqualTo(opened));
        Assert.That(result.GetProperty("handlesAfterClose").GetInt32(), Is.Zero);
        Assert.That(result.GetProperty("emptyReadOnlyCode").GetInt32(), Is.EqualTo(8));
        Assert.That(result.GetProperty("integrity").GetString(), Is.EqualTo("ok"));
        Assert.That(result.GetProperty("shutdown").GetString(), Is.EqualTo("Ok"));
        TestContext.Out.WriteLine(File.ReadAllText(Path.Combine(Oracle.Root, output, "receipt.json")));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void FailedPathOpensRetainCanonicalErrorsNativeErrnoAndNoHandles(Durability mode)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux())
        {
            Assert.Ignore("Unix permission and errno branches require their actual host.");
            return;
        }
        _ = Original();
        string folder = Path.Combine(Path.GetTempPath(), "puma-m19-os-paths-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string directory = Path.Combine(folder, "dir.db"), denied = Path.Combine(folder, "denied");
        Directory.CreateDirectory(directory); Directory.CreateDirectory(denied);
        var vfs = new TclWorker.FtsFaultVfs(PlatformVfs.Default);
        try
        {
            File.SetUnixFileMode(denied, UnixFileMode.None);
            foreach (var (path, errno) in new[] { (directory, 21),
                (Path.Combine(folder, "x/y/z/test.db"), 2), (Path.Combine(denied, "test.db"), 13) })
            {
                var opened = Database.TryOpen(path, new() { Vfs = vfs, Storage = new() { Durability = mode } });
                opened.Database?.Dispose();
                Assert.That(opened.Code, Is.EqualTo(ResultCode.CannotOpen), path);
                Assert.That(opened.Error?.Message, Is.EqualTo("unable to open database file"));
                Assert.That(opened.Error?.NativeError, Is.EqualTo(errno));
                Assert.That(vfs.OpenFiles, Is.Zero, "Failed admission releases every partially opened file");
            }
            // ErrorInfo owns the OS errno. Native os_unix.c line-number log
            // strings remain in the unchanged original, not a managed log ABI.
        }
        finally
        {
            File.SetUnixFileMode(denied, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.Delete(folder, true);
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void DirectoryAtOrphanWalPathFailsDeleteBeforePublishingAnEmptyHeader(Durability mode)
    {
        _ = Original();
        string folder = Path.Combine(Path.GetTempPath(), "puma-m19-os-unlink-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        Directory.CreateDirectory(path + "-wal");
        var vfs = new TclWorker.FtsFaultVfs(PlatformVfs.Default);
        try
        {
            var opened = Database.TryOpen(path, new() { Vfs = vfs, Storage = new() { Durability = mode } });
            opened.Database?.Dispose();
            Assert.That((int)opened.Code, Is.EqualTo(10 | (10 << 8)), "SQLITE_IOERR_DELETE");
            Assert.That(opened.Error?.Message, Is.EqualTo("disk I/O error"));
            Assert.That(opened.Error?.NativeError, Is.Positive);
            Assert.That(vfs.OpenFiles, Is.Zero);
            Assert.That(new FileInfo(path).Length, Is.Zero, "Failed deletion must precede new-image publication");
            Assert.That(Directory.Exists(path + "-wal"), Is.True, "Do not remove a directory as a file");
            Directory.Delete(path + "-wal");
            using (var reopened = Database.Open(path, new() { Vfs = vfs, Storage = new() { Durability = mode } }))
            {
                Assert.That(reopened.Query("SELECT * FROM sqlite_schema"), Is.Empty);
                Assert.That(reopened.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            }
            Assert.That(vfs.OpenFiles, Is.Zero);
        }
        finally { Directory.Delete(folder, true); }
    }
}
