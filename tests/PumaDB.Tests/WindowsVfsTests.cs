using NUnit.Framework;
using System.Diagnostics;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class WindowsVfsTests
{
    private string _directory = null!;
    [SetUp] public void SetUp()
    {
        if (!OperatingSystem.IsWindows()) Assert.Ignore("Win32 adapter semantics.");
        _directory = StorageTests.NewDirectory();
    }
    [TearDown] public void TearDown() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Test]
    public void DefaultVfsAndTemporaryPagersUseWindowsAndCleanUp()
    {
        Assert.That(PlatformVfs.Default, Is.TypeOf<WindowsVfs>());
        string path;
        using (var pager = PagePager.CreateTemporary())
        {
            path = pager.Path;
            StorageTests.SetVersion(pager, 17); pager.Commit();
            Assert.That(StorageTests.Version(pager), Is.EqualTo(17));
        }
        foreach (string suffix in new[] { "", "-wal", "-shm" }) Assert.That(File.Exists(path + suffix), Is.False);
        using var memory = Database.Open(":memory:", new() { QueryMemoryBytes = 1024 });
        memory.Execute("CREATE TABLE t(x); WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<2000) INSERT INTO t SELECT x FROM s");
        using var statement = memory.Prepare("SELECT x FROM t ORDER BY x DESC").Statement!;
        for (int expected = 2000; expected > 0; expected--)
        { Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(statement.GetInt64(0), Is.EqualTo(expected)); }
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
    }

    [Test]
    public void OpenHandlesPreventDeletionAndReplacementAndIdentityQueriesPreserveLocks()
    {
        var vfs = new WindowsVfs(); string path = Path.Combine(_directory, "café-数据.db");
        using IVfsFile file = vfs.Open(path);
        using IVfsFile peer = vfs.Open(path);
        Assert.That(file.TryLock(128, 1, true), Is.True);
        for (int i = 0; i < 20; i++) Assert.That(file.HasMoved, Is.False);
        Assert.That(peer.TryLock(128, 1, false), Is.False);
        var failure = Assert.Throws<VfsException>(() => vfs.Delete(path))!;
        Assert.That(failure.ResultCode, Is.EqualTo(10 | (10 << 8)));
        Assert.That(failure.NativeError, Is.EqualTo(32));
        Assert.Throws<IOException>(() => File.Move(path, path + ".renamed"));
        file.Dispose(); peer.Dispose(); vfs.Delete(path);
        Assert.That(vfs.Exists(path), Is.False);
    }

    [Test]
    public void UnalignedViewsCrossAllocationGranularityAndRemainValidAcrossGrowth()
    {
        using IVfsFile file = new WindowsVfs().Open(Path.Combine(_directory, "mapped"));
        using IVfsMapping first = file.Map(32768, 32768, true);
        first.Bytes[32767] = 41;
        using IVfsMapping crossing = file.Map(65535, 65538, true);
        crossing.Barrier(); Assert.That(crossing.Bytes[0], Is.EqualTo(41));
        crossing.Bytes[65537] = 73; crossing.Barrier();
        using IVfsMapping last = file.Map(131072, 1, false);
        Assert.That(last.Bytes[0], Is.EqualTo(73));
        var failure = Assert.Throws<VfsException>(() => file.Truncate(0))!;
        Assert.That(failure.NativeError, Is.EqualTo(1224));
        last.Dispose(); crossing.Dispose(); first.Dispose();
        file.Truncate(0); Assert.That(file.Length, Is.Zero);
    }

    [Test]
    public void LongUnicodePathsAndReadOnlyHandlesWork()
    {
        string folder = _directory;
        for (int i = 0; i < 5; i++) folder = Path.Combine(folder, new string('λ', 55));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "数据.db");
        var vfs = new WindowsVfs();
        using (var file = vfs.Open(path))
        {
            file.Write(7, [1, 2, 3]); file.Sync(true);
            Assert.That(file.HasMoved, Is.False);
        }
        // URI decoding can retain forward slashes after an extended prefix.
        using (var extended = vfs.Open(@"\\?\" + path.Replace('\\', '/'), true, false))
        {
            byte[] data = new byte[3];
            Assert.That(extended.Read(7, data), Is.EqualTo(3));
            Assert.That(data, Is.EqualTo(new byte[] { 1, 2, 3 }));
        }
        using var readOnly = vfs.Open(path, true, false);
        byte[] bytes = new byte[4]; Assert.That(readOnly.Read(7, bytes), Is.EqualTo(3));
        Assert.That(bytes, Is.EqualTo(new byte[] { 1, 2, 3, 0 }));
        Assert.That(Assert.Throws<VfsException>(() => readOnly.Write(0, [5]))!.ResultCode, Is.EqualTo(8));
        Assert.That(Assert.Throws<VfsException>(() => vfs.Open(folder))!.ResultCode, Is.EqualTo(14));
    }

    [Test]
    public void DeadmanInitializationInvalidatesAnOrphanedMappedHeader()
    {
        var vfs = new WindowsVfs();
        using var first = vfs.Open(Path.Combine(_directory, "index-shm"));
        using var mapping = first.Map(0, 32768, true);
        mapping.Bytes[..48].Fill(77); mapping.Barrier();
        first.Dispose();
        using var initializer = vfs.Open(Path.Combine(_directory, "index-shm"));
        Assert.That(initializer.TryLock(128, 1, true), Is.True);
        initializer.ResetSharedMemory();
        mapping.Barrier(); Assert.That(mapping.Bytes[..8].ToArray(), Is.All.Zero);
        Assert.That(initializer.TryLock(128, 1, false), Is.True);
    }

    [TestCase("shared", VfsLockKind.Shared), TestCase("exclusive", VfsLockKind.Exclusive)]
    public void IndependentWin32ProcessLocksConflictAndRecoverAfterTermination(string kind, VfsLockKind expected)
    {
        var vfs = new WindowsVfs(); string path = Path.Combine(_directory, "locks.db");
        using var file = vfs.Open(path);
        using Process child = StartLockProbe(path, kind, "hold");
        try
        {
            Assert.That(child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult(), Is.EqualTo("ok"));
            Assert.That(file.QueryLock(128, 1), Is.EqualTo(expected));
            Assert.That(file.TryLock(128, 1, true), Is.False);
            Assert.That(file.TryLock(128, 1, false), Is.EqualTo(kind == "shared"));
            file.Unlock(128, 1);
            child.Kill(true); Assert.That(child.WaitForExit(10000), Is.True);
            Assert.That(file.TryLock(128, 1, true), Is.True);
            using (var sibling = vfs.Open(path)) { }
            using Process probe = StartLockProbe(path, "shared", "probe");
            Assert.That(probe.WaitForExit(10000), Is.True);
            Assert.That(probe.ExitCode, Is.Zero, probe.StandardError.ReadToEnd());
            Assert.That(probe.StandardOutput.ReadToEnd().Trim(), Is.EqualTo("busy"));
            Assert.That(file.TryLock(128, 1, false), Is.True);
            file.Unlock(128, 1);
        }
        finally { if (!child.HasExited) { child.Kill(true); child.WaitForExit(10000); } }
    }

    private static Process StartLockProbe(string path, string kind, string operation)
    {
        const string script = """
            import ctypes as c, sys
            from ctypes import wintypes as w
            class O(c.Structure):
                _fields_=[('internal',c.c_size_t),('high',c.c_size_t),('offset',w.DWORD),('offsetHigh',w.DWORD),('event',w.HANDLE)]
            k=c.WinDLL('kernel32',use_last_error=True)
            k.CreateFileW.argtypes=[w.LPCWSTR,w.DWORD,w.DWORD,c.c_void_p,w.DWORD,w.DWORD,w.HANDLE]; k.CreateFileW.restype=w.HANDLE
            k.LockFileEx.argtypes=[w.HANDLE,w.DWORD,w.DWORD,w.DWORD,w.DWORD,c.POINTER(O)]; k.LockFileEx.restype=w.BOOL
            k.UnlockFileEx.argtypes=[w.HANDLE,w.DWORD,w.DWORD,w.DWORD,c.POINTER(O)]; k.UnlockFileEx.restype=w.BOOL
            k.CloseHandle.argtypes=[w.HANDLE]; k.CloseHandle.restype=w.BOOL
            h=k.CreateFileW(sys.argv[1],0xc0000000,3,None,3,0x80,None)
            if h==w.HANDLE(-1).value: raise c.WinError(c.get_last_error())
            o=O(); o.offset=128
            held=k.LockFileEx(h,3 if sys.argv[2]=='exclusive' else 1,0,1,0,c.byref(o))
            if not held and c.get_last_error()!=33: raise c.WinError(c.get_last_error())
            print('ok' if held else 'busy',flush=True)
            if held:
                if sys.argv[3]=='hold': sys.stdin.readline()
                assert k.UnlockFileEx(h,0,1,0,c.byref(o))
            assert k.CloseHandle(h)
            """;
        var start = new ProcessStartInfo("python") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "-c", script, path, kind, operation }) start.ArgumentList.Add(argument);
        return Process.Start(start)!;
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void NativeWriterAndManagedReaderShareWalSnapshots(Durability mode)
    {
        string path = Path.Combine(_directory, "wal-数据.db");
        using var native = new StorageTests.NativeChild(path);
        native.Run($"PRAGMA journal_mode=WAL; PRAGMA synchronous={(int)mode}; CREATE TABLE t(x); INSERT INTO t VALUES(1);");
        using var managed = PagePager.Open(path, new() { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false });
        Assert.That(StorageTests.Version(managed), Is.Zero);
        native.Run("PRAGMA user_version=88;");
        Assert.That(StorageTests.Version(managed), Is.Zero);
        managed.Rollback(); Assert.That(StorageTests.Version(managed), Is.EqualTo(88)); managed.Rollback();
        StorageTests.SetVersion(managed, 99); managed.Commit();
        Assert.That(native.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { "99", "ok" }));
    }
}
