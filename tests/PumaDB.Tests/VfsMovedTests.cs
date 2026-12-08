using System.Diagnostics;
using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture("memory"), TestFixture("posix"), NonParallelizable]
public sealed class VfsMovedTests(string backend)
{
    [Test]
    public void IdentityTracksUnlinkAndReplacementWithoutReopeningTheInode()
    {
        if (backend == "posix" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("POSIX adapter test.");
        IVfs fs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-moved-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "db");
            using IVfsFile original = fs.Open(path);
            original.Write(0, [42]);
            Assert.That(original.HasMoved, Is.False);
            Assert.That(original.TryLock(128, 1, true), Is.True);
            for (int i = 0; i < 10; i++) Assert.That(original.HasMoved, Is.False);
            if (backend == "posix") Assert.That(ProbeExclusive(path), Is.EqualTo("busy"), "Identity probing must not close any descriptor on the locked inode.");
            fs.Delete(path);
            Assert.That(original.HasMoved, Is.True);
            using IVfsFile replacement = fs.Open(path);
            replacement.Write(0, [99]);
            Assert.That(original.HasMoved, Is.True);
            Assert.That(replacement.HasMoved, Is.False);
            Span<byte> value = stackalloc byte[1];
            original.Read(0, value);
            Assert.That(value[0], Is.EqualTo(42), "The open handle still names the original inode.");
            original.Dispose();
            Assert.Throws<ObjectDisposedException>(() => _ = original.HasMoved);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void UnicodeIdentityChecksRemainLiveAndAllocateNoPerCallBuffers()
    {
        if (backend == "posix" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("POSIX adapter test.");
        IVfs fs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-identity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            // Keep each component below NAME_MAX while making the complete
            // UTF-8 path longer than typical interop stack-marshalling buffers.
            string path = Path.Combine(directory, new string('λ', 100) + "-数据.db");
            using IVfsFile original = fs.Open(path);
            original.Write(0, [42]);
            for (int i = 0; i < 100; i++) _ = original.HasMoved;
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool moved = false;
            for (int i = 0; i < 1000; i++) moved |= original.HasMoved;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(moved, Is.False);
            Assert.That(allocated, Is.Zero);
            Assert.That(original.Path.Contains('λ'), Is.True);
            fs.Delete(path);
            Assert.That(original.HasMoved, Is.True, "Caching the encoded pathname must never cache its current inode.");
            using IVfsFile replacement = fs.Open(path);
            replacement.Write(0, [99]);
            Assert.That(original.HasMoved, Is.True);
            Assert.That(replacement.HasMoved, Is.False);
            Assert.Throws<ArgumentException>(() => fs.Open(path + "\0suffix"));
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string ProbeExclusive(string path)
    {
        var start = new ProcessStartInfo("/usr/bin/python3") { RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("-c");
        start.ArgumentList.Add("import fcntl,sys\nf=open(sys.argv[1],'r+b')\ntry:\n fcntl.lockf(f,fcntl.LOCK_EX|fcntl.LOCK_NB,1,128); print('ok')\nexcept BlockingIOError:\n print('busy')\n");
        start.ArgumentList.Add(path);
        using Process child = Process.Start(start)!;
        Assert.That(child.WaitForExit(10000), Is.True);
        Assert.That(child.ExitCode, Is.Zero, child.StandardError.ReadToEnd());
        return child.StandardOutput.ReadToEnd().Trim();
    }
}
