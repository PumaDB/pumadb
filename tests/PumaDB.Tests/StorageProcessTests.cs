using System.Diagnostics;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Interop"), Category("ProcessCrash")]
public sealed class StorageProcessTests
{
    // SIGKILL leaves the OS cache running. These tests do not model power-loss durability.
    [TestCase(Durability.Normal, "spill", "frame-header-written", 101U)]
    [TestCase(Durability.Full, "spill", "frame-written", 101U)]
    [TestCase(Durability.Normal, "spill", "spilled", 101U)]
    [TestCase(Durability.Full, "spill", "spilled", 101U)]
    [TestCase(Durability.Normal, "commit", "frame-header-written", 101U)]
    [TestCase(Durability.Full, "commit", "frame-header-written", 101U)]
    [TestCase(Durability.Normal, "commit", "frame-written", 202U)]
    [TestCase(Durability.Full, "commit", "frame-written", 202U)]
    [TestCase(Durability.Full, "commit", "commit-synced", 202U)]
    [TestCase(Durability.Normal, "commit", "commit-published", 202U)]
    [TestCase(Durability.Full, "commit", "commit-published", 202U)]
    [TestCase(Durability.Normal, "commit", "acknowledged", 202U)]
    [TestCase(Durability.Full, "commit", "acknowledged", 202U)]
    [TestCase(Durability.Normal, "checkpoint", "checkpoint-page-written", 202U)]
    [TestCase(Durability.Full, "checkpoint", "checkpoint-page-written", 202U)]
    public void KilledWorkerRecoversIdenticallyInManagedAndNativeEngines(Durability mode, string operation, string stage, uint expected)
    {
        string directory = StorageTests.NewDirectory();
        var options = new PagerOptions { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false };
        try
        {
            string original = Path.Combine(directory, "original.db");
            using (var pager = PagePager.Open(original, options))
            {
                StorageTests.SetVersion(pager, 101);
                pager.Commit();
                Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            }
            KillAtStage(original, mode, operation, stage);

            // Independent copies prevent one engine's recovery from repairing the other's input.
            string managedPath = CopyImage(original, Path.Combine(directory, "managed"));
            string nativePath = CopyImage(original, Path.Combine(directory, "native"));
            using (var recovered = PagePager.Open(managedPath, options))
            {
                Assert.That(StorageTests.Version(recovered), Is.EqualTo(expected), "Managed recovery");
                recovered.Rollback();
                Assert.That(recovered.AutoCommit, Is.True);
                Assert.That(recovered.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            }
            using (var native = new StorageTests.NativeChild(nativePath))
                Assert.That(native.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { expected.ToString(), "ok" }), "Native recovery of untouched crash image");
            using (var native = new StorageTests.NativeChild(managedPath))
                Assert.That(native.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { expected.ToString(), "ok" }), "Native verification after managed recovery/checkpoint");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    internal static string CopyImage(string source, string directory)
    {
        Directory.CreateDirectory(directory);
        string destination = Path.Combine(directory, "db");
        foreach (string suffix in new[] { "", "-wal", "-shm" })
            if (File.Exists(source + suffix)) File.Copy(source + suffix, destination + suffix);
        return destination;
    }

    internal static void KillAtStage(string path, Durability durability, string operation, string stage)
    {
        string? root = TestContext.CurrentContext.TestDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName;
        Assert.That(root, Is.Not.Null);
        string configuration = typeof(StorageProcessTests).Assembly.GetCustomAttributes(
            typeof(System.Reflection.AssemblyConfigurationAttribute), false)
            .Cast<System.Reflection.AssemblyConfigurationAttribute>().Single().Configuration;
        string worker = Path.Combine(TestContext.CurrentContext.TestDirectory, "storage-worker/PumaDB.StorageWorker.dll");
        if (!File.Exists(worker))
            worker = Path.Combine(root!, "tools/PumaDB.StorageWorker/bin", configuration, "net10.0/PumaDB.StorageWorker.dll");
        Assert.That(File.Exists(worker), Is.True, "Worker must be built by the test project's ProjectReference.");
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (string argument in new[] { worker, path, durability.ToString(), operation, stage }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            string? line = process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
            if (line is null) Assert.Fail("Worker exited before requested stage: " + errors.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult());
            Assert.That(line, Is.EqualTo("PAUSED " + stage));
            Assert.That(process.HasExited, Is.False);
            process.Kill(entireProcessTree: true);
            Assert.That(process.WaitForExit(5000), Is.True, "Killed worker did not exit within timeout.");
            Assert.That(process.ExitCode, Is.Not.Zero, "Crash must not be a graceful close.");
            Assert.That(errors.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult(), Is.Empty);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
    }
}
