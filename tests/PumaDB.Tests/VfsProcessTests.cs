using System.Diagnostics;
using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture]
[NonParallelizable]
public sealed class VfsProcessTests
{
    private static IVfs CreateVfs() => OperatingSystem.IsLinux() ? new LinuxVfs() : new MacOsVfs();

    private string _directory = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("Native POSIX lock interoperability fixture.");
        _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _path = System.IO.Path.Combine(_directory, "db");
    }

    [TearDown]
    public void TearDown() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Test]
    public void ClosingAnyManagedDescriptorPreservesOtherOwnersPosixLocks()
    {
        var vfs = CreateVfs();
        using IVfsFile a = vfs.Open(_path);
        using IVfsFile b = CreateVfs().Open(_path);
        Assert.That(a.TryLock(128, 1, exclusive: false), Is.True);
        Assert.That(b.TryLock(128, 1, exclusive: false), Is.True);
        b.Dispose();
        using (IVfsFile unrelated = vfs.Open(_path)) { }
        Assert.That(Probe("exclusive"), Is.EqualTo("busy"));
        Assert.That(Probe("shared"), Is.EqualTo("ok"));
        a.Unlock(128, 1);
        Assert.That(Probe("exclusive"), Is.EqualTo("ok"));
    }

    [Test]
    public void DatabaseSharedOwnerReusePreservesNativeLocksAndDeferredCloses()
    {
        const long pending = 0x40000000, first = pending + 2, size = 510;
        var vfs = CreateVfs();
        using IVfsFile a = vfs.Open(_path);
        using IVfsFile b = vfs.Open(_path);
        Assert.That(a.TryLockDatabaseShared(), Is.True);
        for (int i = 0; i < 8; i++)
        {
            Assert.That(b.TryLockDatabaseShared(), Is.True);
            b.Unlock(first, size);
        }
        Assert.That(b.TryLockDatabaseShared(), Is.True);
        a.Dispose();
        using (IVfsFile unused = vfs.Open(_path)) { }
        Assert.That(Probe("exclusive", first), Is.EqualTo("busy"));
        b.Unlock(first, size);
        Assert.That(Probe("exclusive", first), Is.EqualTo("ok"));
        using Process holder = Start("/usr/bin/python3", "-c", LockScript, _path, "exclusive", "hold", pending.ToString());
        try
        {
            Assert.That(holder.StandardOutput.ReadLine(), Is.EqualTo("ok"));
            Assert.That(b.TryLockDatabaseShared(), Is.False, "First process owner must honor the kernel pending-byte lock.");
            holder.StandardInput.WriteLine("release"); holder.StandardInput.Flush();
            Assert.That(holder.WaitForExit(10000), Is.True);
            Assert.That(b.TryLockDatabaseShared(), Is.True);
        }
        finally { if (!holder.HasExited) holder.Kill(entireProcessTree: true); }
    }

    [Test]
    public void DatabaseRangeKindReuseStillChangesTheKernelLockOnDowngrade()
    {
        const long first = 0x40000002, size = 510;
        using IVfsFile file = CreateVfs().Open(_path);
        Assert.That(file.TryLock(first, size, true), Is.True);
        Assert.That(file.TryLock(first, size, true), Is.True);
        Assert.That(Probe("shared", first + 17), Is.EqualTo("busy"));
        Assert.That(file.TryLock(first + 17, 1, false), Is.True);
        Assert.That(Probe("shared", first + 17), Is.EqualTo("ok"));
        Assert.That(Probe("shared", first), Is.EqualTo("busy"));
        Assert.That(file.TryLock(first, size, true), Is.True);
        Assert.That(Probe("shared", first + 17), Is.EqualTo("busy"));
        Assert.That(file.TryLock(first, size, false), Is.True);
        Assert.That(file.TryLock(first, size, false), Is.True);
        Assert.That(Probe("shared", first), Is.EqualTo("ok"));
        Assert.That(Probe("exclusive", first), Is.EqualTo("busy"));
        file.Unlock(first, size);
        Assert.That(Probe("exclusive", first), Is.EqualTo("ok"));
    }

    [Test]
    public void ClosingHardLinkDescriptorCannotDropOriginalNamesLock()
    {
        var vfs = CreateVfs();
        using IVfsFile a = vfs.Open(_path);
        string alias = System.IO.Path.Combine(_directory, "alias");
        using (Process link = Start("/bin/ln", _path, alias))
        {
            Assert.That(link.WaitForExit(10000), Is.True);
            Assert.That(link.ExitCode, Is.Zero);
        }
        Assert.That(a.TryLock(128, 1, exclusive: true), Is.True);
        using (IVfsFile b = vfs.Open(alias)) { }
        Assert.That(Probe("shared"), Is.EqualTo("busy"));
        a.Dispose();
        Assert.That(Probe("exclusive"), Is.EqualTo("ok"));
    }

    [TestCase("shared", VfsLockKind.Shared)]
    [TestCase("exclusive", VfsLockKind.Exclusive)]
    public void ManagedVfsObservesNativeProcessLocksAndTheirRelease(string kind, VfsLockKind expected)
    {
        var vfs = CreateVfs();
        using IVfsFile file = vfs.Open(_path);
        using Process holder = Start("/usr/bin/python3", "-c", LockScript, _path, kind, "hold");
        try
        {
            Assert.That(holder.StandardOutput.ReadLine(), Is.EqualTo("ok"));
            Assert.That(file.QueryLock(128, 1), Is.EqualTo(expected));
            Assert.That(file.TryLock(128, 1, exclusive: true), Is.False);
            Assert.That(file.TryLock(128, 1, exclusive: false), Is.EqualTo(expected == VfsLockKind.Shared));
            holder.StandardInput.WriteLine("release");
            holder.StandardInput.Flush();
            Assert.That(holder.WaitForExit(10000), Is.True);
            Assert.That(file.TryLock(128, 1, exclusive: true), Is.True);
            Assert.That(Probe("shared"), Is.EqualTo("busy"));
            Assert.That(file.TryLock(128, 1, exclusive: false), Is.True);
            Assert.That(Probe("shared"), Is.EqualTo("ok"));
            Assert.That(Probe("exclusive"), Is.EqualTo("busy"));
        }
        finally { if (!holder.HasExited) holder.Kill(entireProcessTree: true); }
    }

    [Test]
    public void ConcurrentOpenCloseDoesNotReleaseTheSurvivingOwnersLock()
    {
        var vfs = CreateVfs();
        using IVfsFile survivor = vfs.Open(_path);
        Assert.That(survivor.TryLock(128, 1, exclusive: false), Is.True);
        Parallel.For(0, 100, _ =>
        {
            using IVfsFile transient = CreateVfs().Open(_path);
            Assert.That(transient.TryLock(128, 1, exclusive: false), Is.True);
            transient.Unlock(128, 1);
        });
        Assert.That(Probe("exclusive"), Is.EqualTo("busy"));
        survivor.Dispose();
        Assert.That(Probe("exclusive"), Is.EqualTo("ok"));
    }

    [Test]
    public void NativeUnlockPreservesPartialOverlapsAndAdjacentOwners()
    {
        var vfs = CreateVfs();
        using IVfsFile a = vfs.Open(_path);
        using IVfsFile b = vfs.Open(_path);
        using IVfsFile adjacent = vfs.Open(_path);
        Assert.That(a.TryLock(120, 16, exclusive: false), Is.True);
        Assert.That(b.TryLock(126, 8, exclusive: false), Is.True);
        Assert.That(adjacent.TryLock(136, 1, exclusive: true), Is.True);
        // The overlap path must preserve b's subrange in the native lock table.
        a.Unlock(120, 16);
        Assert.That(Probe("exclusive", 125), Is.EqualTo("ok"));
        Assert.That(Probe("exclusive", 128), Is.EqualTo("busy"));
        Assert.That(Probe("exclusive", 134), Is.EqualTo("ok"));
        Assert.That(Probe("shared", 136), Is.EqualTo("busy"));
        // No-overlap unlocks must leave adjacent locks and deferred descriptors
        // alone, while actually releasing the now-unowned POSIX range.
        using (IVfsFile transient = vfs.Open(_path)) transient.Unlock(134, 2);
        b.Unlock(126, 8);
        Assert.That(Probe("exclusive", 128), Is.EqualTo("ok"));
        Assert.That(Probe("shared", 136), Is.EqualTo("busy"));
        adjacent.Unlock(136, 1);
        Assert.That(Probe("exclusive", 136), Is.EqualTo("ok"));
    }

    [TestCase(4)]
    [TestCase(20)]
    public void FragmentedReconciliationPreservesEveryNativeByteAndDeferredOwner(int owners)
    {
        const long start = 256;
        using IVfsFile outer = CreateVfs().Open(_path);
        var peers = new List<IVfsFile>();
        try
        {
            Assert.That(outer.TryLock(start, owners * 4, false), Is.True);
            for (int i = 0; i < owners; i++)
            {
                var peer = CreateVfs().Open(_path); peers.Add(peer);
                Assert.That(peer.TryLock(start + i * 4 + 1, 2, false), Is.True);
            }
            outer.Unlock(start, owners * 4);
            CheckNativeBytes(false);
            for (int i = 1; i < owners; i += 2) peers[i].Dispose();
            using (IVfsFile unrelated = CreateVfs().Open(_path)) { }
            CheckNativeBytes(true);

            void CheckNativeBytes(bool oddDisposed)
            {
                const string script = """
                    import fcntl, os, sys
                    fd = os.open(sys.argv[1], os.O_RDWR)
                    result = []
                    for at in range(int(sys.argv[2]), int(sys.argv[2]) + int(sys.argv[3])):
                        try:
                            fcntl.lockf(fd, fcntl.LOCK_EX | fcntl.LOCK_NB, 1, at)
                            fcntl.lockf(fd, fcntl.LOCK_UN, 1, at)
                            result.append('.')
                        except BlockingIOError:
                            result.append('B')
                    print(''.join(result), flush=True)
                    os.close(fd)
                    """;
                using Process child = Start("/usr/bin/python3", "-c", script, _path, start.ToString(), (owners * 4).ToString());
                string expected = string.Concat(Enumerable.Range(0, owners)
                    .Select(i => oddDisposed && (i & 1) != 0 ? "...." : ".BB."));
                Assert.That(child.StandardOutput.ReadLine(), Is.EqualTo(expected));
                Assert.That(child.WaitForExit(10000), Is.True);
                Assert.That(child.ExitCode, Is.Zero);
            }
        }
        finally { foreach (IVfsFile peer in peers) peer.Dispose(); }
    }

    [Test]
    public void GenericPendingByteCannotReuseAnotherReadersDatabaseProof()
    {
        const long pending = 0x40000000, first = pending + 2, size = 510;
        using IVfsFile reader = CreateVfs().Open(_path);
        using IVfsFile peer = CreateVfs().Open(_path);
        Assert.That(reader.TryLockDatabaseShared(), Is.True);
        using Process holder = Start("/usr/bin/python3", "-c", LockScript, _path, "exclusive", "hold", pending.ToString());
        try
        {
            Assert.That(holder.StandardOutput.ReadLine(), Is.EqualTo("ok"));
            Assert.That(peer.TryLock(pending, 1, false), Is.False,
                "Generic byte-range locking must observe the external pending-byte owner.");
            Assert.That(peer.TryLockDatabaseShared(), Is.True,
                "The database operation can reuse an existing process reader as unixLock does.");
            peer.Unlock(first, size);
            holder.StandardInput.WriteLine("release"); holder.StandardInput.Flush();
            Assert.That(holder.WaitForExit(10000), Is.True);
            Assert.That(peer.TryLock(pending, 1, false), Is.True);
            peer.Unlock(pending, 1);
        }
        finally { if (!holder.HasExited) holder.Kill(entireProcessTree: true); }
    }

    [Test]
    public void ReusedSharedRangesRemainLockedUntilTheirLastOwnerReleases()
    {
        var vfs = CreateVfs();
        using IVfsFile outer = vfs.Open(_path);
        using IVfsFile inner = vfs.Open(_path);
        Assert.That(outer.TryLock(120, 20, exclusive: false), Is.True);
        for (int repeat = 0; repeat < 3; repeat++)
        {
            Assert.That(outer.TryLock(128, 1, exclusive: false), Is.True);
            Assert.That(inner.TryLock(126, 8, exclusive: false), Is.True);
            inner.Unlock(126, 8);
        }
        Assert.That(Probe("exclusive", 128), Is.EqualTo("busy"));
        Assert.That(inner.TryLock(126, 8, exclusive: false), Is.True);
        outer.Unlock(120, 20);
        Assert.That(Probe("exclusive", 125), Is.EqualTo("ok"));
        Assert.That(Probe("exclusive", 128), Is.EqualTo("busy"));
        inner.Unlock(126, 8);
        Assert.That(Probe("exclusive", 128), Is.EqualTo("ok"));
    }

    [Test]
    public void ReusedExclusiveRangeStillPerformsPartialDowngradeAndUpgrade()
    {
        var vfs = CreateVfs();
        using IVfsFile file = vfs.Open(_path);
        Assert.That(file.TryLock(120, 20, exclusive: true), Is.True);
        Assert.That(file.TryLock(128, 1, exclusive: true), Is.True);
        Assert.That(Probe("shared", 128), Is.EqualTo("busy"));
        Assert.That(file.TryLock(128, 1, exclusive: false), Is.True);
        Assert.That(Probe("shared", 128), Is.EqualTo("ok"));
        Assert.That(Probe("exclusive", 128), Is.EqualTo("busy"));
        Assert.That(Probe("shared", 127), Is.EqualTo("busy"));
        Assert.That(file.TryLock(128, 1, exclusive: true), Is.True);
        Assert.That(Probe("shared", 128), Is.EqualTo("busy"));
        file.Unlock(120, 20);
        Assert.That(Probe("exclusive", 128), Is.EqualTo("ok"));
    }

    [Test]
    public void NativeFileAndDirectoryPermissionFailuresMapToCantOpen()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) return;
        var vfs = CreateVfs();
        using (IVfsFile seed = vfs.Open(_path)) seed.Write(0, [1]);
        UnixFileMode originalFile = File.GetUnixFileMode(_path);
        UnixFileMode originalDirectory = File.GetUnixFileMode(_directory);
        try
        {
            File.SetUnixFileMode(_path, UnixFileMode.UserRead);
            Assert.That(Assert.Throws<VfsException>(() => vfs.Open(_path))!.ResultCode, Is.EqualTo(14));
            using (IVfsFile readOnly = vfs.Open(_path, readOnly: true)) Assert.That(readOnly.Length, Is.EqualTo(1));
            File.SetUnixFileMode(_directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
            Assert.That(Assert.Throws<VfsException>(() => vfs.Open(System.IO.Path.Combine(_directory, "missing")))!.ResultCode, Is.EqualTo(14));
        }
        finally
        {
            File.SetUnixFileMode(_directory, originalDirectory);
            File.SetUnixFileMode(_path, originalFile);
        }
    }

    [Test]
    public void OpenResolvesSymbolicLinksBeforeChoosingSidecarPaths()
    {
        var vfs = CreateVfs();
        using (IVfsFile seed = vfs.Open(_path)) seed.Write(0, [1]);
        string alias = System.IO.Path.Combine(_directory, "symbolic-alias");
        File.CreateSymbolicLink(alias, _path);
        using IVfsFile linked = vfs.Open(alias);
        using IVfsFile original = vfs.Open(_path);
        Assert.That(linked.Path, Is.EqualTo(original.Path));
        Assert.That(linked.Path, Does.Not.EndWith("symbolic-alias"));
    }

    [Test]
    public void MappedPublicationIsVisibleToAnotherProcess()
    {
        var vfs = CreateVfs();
        using IVfsFile file = vfs.Open(_path);
        using IVfsMapping mapping = file.Map(0, 32768, writable: true);
        mapping.Bytes[300] = 77;
        mapping.Barrier();
        const string script = "import mmap,sys; f=open(sys.argv[1],'r+b'); m=mmap.mmap(f.fileno(),32768); print(m[300]); m[301]=88; m.close()";
        using Process reader = Start("/usr/bin/python3", "-c", script, _path);
        Assert.That(reader.WaitForExit(10000), Is.True);
        Assert.That(reader.ExitCode, Is.Zero, reader.StandardError.ReadToEnd());
        Assert.That(reader.StandardOutput.ReadToEnd().Trim(), Is.EqualTo("77"));
        mapping.Barrier();
        Assert.That(mapping.Bytes[301], Is.EqualTo(88));
    }

    private string Probe(string kind, long offset = 128)
    {
        using Process process = Start("/usr/bin/python3", "-c", LockScript, _path, kind, "probe", offset.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.That(process.WaitForExit(10000), Is.True);
        Assert.That(process.ExitCode, Is.Zero, process.StandardError.ReadToEnd());
        return process.StandardOutput.ReadToEnd().Trim();
    }

    private static Process Start(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return Process.Start(start)!;
    }

    private const string LockScript = """
        import errno, fcntl, os, sys
        fd = os.open(sys.argv[1], os.O_RDWR)
        kind = fcntl.LOCK_EX if sys.argv[2] == 'exclusive' else fcntl.LOCK_SH
        try:
            fcntl.lockf(fd, kind | fcntl.LOCK_NB, 1, int(sys.argv[4]) if len(sys.argv)>4 else 128, os.SEEK_SET)
            print('ok', flush=True)
            if sys.argv[3] == 'hold': sys.stdin.readline()
        except OSError as error:
            if error.errno not in (errno.EACCES, errno.EAGAIN): raise
            print('busy', flush=True)
        os.close(fd)
        """;
}
