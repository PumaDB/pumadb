using System.Security.AccessControl;
using System.Security.Principal;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("ParityHarness"), Category("SqliteFast"), Category("SqliteFastShard00")]
internal sealed class WorkerSamplingTests
{
    [Test]
    public void ReplacingFixtureDirectoriesKeepsStableSiblingFilesInTheSample()
    {
        string root = Path.Combine(Path.GetTempPath(), "parity-sampling-" + Guid.NewGuid().ToString("N"));
        string sibling = Path.Combine(root, "stable", "nested");
        Directory.CreateDirectory(sibling);
        File.WriteAllBytes(Path.Combine(sibling, "owned.bin"), new byte[1234]);
        File.WriteAllBytes(Path.Combine(root, "owned.bin"), new byte[321]);
        using var stop = new CancellationTokenSource();
        using var started = new ManualResetEventSlim();
        int cycles = 0, samples = 0;
        var writer = Task.Run(() =>
        {
            started.Set();
            for (int i = 0; i < 4000 && !stop.IsCancellationRequested; i++)
            {
                foreach (string leaf in new[] { "native", "puma" })
                {
                    string folder = Path.Combine(root, leaf);
                    Directory.CreateDirectory(folder);
                    Thread.SpinWait(100);
                    Directory.Delete(folder);
                }
                Interlocked.Increment(ref cycles);
            }
        });
        try
        {
            Assert.That(started.Wait(TimeSpan.FromSeconds(10)), Is.True);
            do
            {
                Assert.That(WorkerClient.SampleOwnedFiles(root), Is.EqualTo((1555L, 2)));
                samples++;
            } while (!writer.IsCompleted || samples < 100);
            writer.GetAwaiter().GetResult();
            Assert.That(cycles, Is.EqualTo(4000));
            TestContext.Out.WriteLine($"samplingCycles={cycles}; samples={samples}; stableBytes=1555; stableFiles=2");
        }
        finally
        {
            stop.Cancel();
            try { writer.GetAwaiter().GetResult(); }
            finally { Directory.Delete(root, true); }
        }
    }

    [Test]
    public void PersistentDirectoryAccessDenialRemainsASamplingError()
    {
        string root = Path.Combine(Path.GetTempPath(), "parity-sampling-denied-" + Guid.NewGuid().ToString("N"));
        string denied = Path.Combine(root, "denied");
        Directory.CreateDirectory(denied);
        File.WriteAllBytes(Path.Combine(denied, "owned.bin"), new byte[1234]);
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var directory = new DirectoryInfo(denied);
                byte[] original = directory.GetAccessControl().GetSecurityDescriptorBinaryForm();
                var restricted = directory.GetAccessControl();
                var identity = WindowsIdentity.GetCurrent();
                using (identity)
                {
                    restricted.AddAccessRule(new FileSystemAccessRule(identity.User!,
                        FileSystemRights.ListDirectory, AccessControlType.Deny));
                }
                try
                {
                    directory.SetAccessControl(restricted);
                    Assert.That(File.GetAttributes(denied).HasFlag(FileAttributes.Directory), Is.True);
                    Assert.Throws<UnauthorizedAccessException>(() => WorkerClient.SampleOwnedFiles(root));
                }
                finally
                {
                    // A freshly read ACL has no modified sections. Mark the
                    // saved access rules explicitly so restoration persists.
                    var restored = new DirectorySecurity();
                    restored.SetSecurityDescriptorBinaryForm(original, AccessControlSections.Access);
                    directory.SetAccessControl(restored);
                }
            }
            else
            {
                var original = File.GetUnixFileMode(denied);
                try
                {
                    File.SetUnixFileMode(denied, UnixFileMode.None);
                    Assert.That(File.GetAttributes(denied).HasFlag(FileAttributes.Directory), Is.True);
                    Assert.Throws<UnauthorizedAccessException>(() => WorkerClient.SampleOwnedFiles(root));
                }
                finally { File.SetUnixFileMode(denied, original); }
            }
            Assert.That(WorkerClient.SampleOwnedFiles(root), Is.EqualTo((1234L, 1)));
        }
        finally { Directory.Delete(root, true); }
    }
}
