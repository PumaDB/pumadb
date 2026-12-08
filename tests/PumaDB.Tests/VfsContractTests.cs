using System.Diagnostics;
using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture("memory")]
[TestFixture("native")]
public sealed class VfsContractTests(string backend)
{
    private IVfs _vfs = null!;
    private string _directory = null!;
    private string _path = null!;

    [SetUp]
    public void SetUp()
    {
        if (backend == "native" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) Assert.Ignore("Native adapter requires macOS, Windows or Linux.");
        _vfs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-vfs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _path = System.IO.Path.Combine(_directory, "café-数据.db");
    }

    [TearDown]
    public void TearDown() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Test]
    public void PositionalIoFillsShortReadsAndPreservesOffsets()
    {
        using IVfsFile file = _vfs.Open(_path);
        file.Write(3, [11, 22, 33]);
        byte[] bytes = Enumerable.Repeat((byte)255, 10).ToArray();
        Assert.That(file.Read(0, bytes), Is.EqualTo(6));
        Assert.That(bytes, Is.EqualTo(new byte[] { 0, 0, 0, 11, 22, 33, 0, 0, 0, 0 }));
        Assert.That(file.Length, Is.EqualTo(6));
        Assert.That(file.Read(100, bytes), Is.Zero);
        Assert.That(bytes, Is.All.Zero);
        file.Truncate(4);
        file.Truncate(8);
        Assert.That(file.Read(0, bytes), Is.EqualTo(8));
        Assert.That(bytes, Is.EqualTo(new byte[] { 0, 0, 0, 11, 0, 0, 0, 0, 0, 0 }));
        file.Sync();
        file.Sync(fullSync: true);
        _vfs.SyncDirectory(_directory);
    }

    [Test]
    public void EmptyWritesDoNotExtendFiles()
    {
        using IVfsFile file = _vfs.Open(_path);
        file.Write(100, []);
        Assert.That(file.Length, Is.Zero);
    }

    [Test]
    public void ExternalLockObservationDoesNotCountOrReleaseLocalOwners()
    {
        using IVfsFile file = _vfs.Open(_path);
        using IVfsFile peer = _vfs.Open(_path);
        Assert.That(file.TryLock(123, 5, false), Is.True);
        Assert.That(peer.QueryLock(123, 5), Is.EqualTo(VfsLockKind.Shared));
        if ((_vfs.Capabilities & VfsCapabilities.ExternalLockQuery) == 0)
            Assert.That(peer.QueryExternalLock(123, 5), Is.Null);
        else
            Assert.That(peer.QueryExternalLock(123, 5), Is.EqualTo(VfsLockKind.None));
        Assert.That(peer.TryLock(123, 5, true), Is.False, "The advisory query must retain the local reader lock");
    }

    [TestCase("/"), TestCase("//")]
    public void DatabasePathsDiscardTrailingSeparatorsWithoutCreatingAnotherFile(string suffix)
    {
        using var owner = _vfs.Open(_path);
        owner.Write(0, [42]);
        using var peer = _vfs.Open(_path + suffix, create: false);
        byte[] value = new byte[1];
        Assert.That(peer.Path, Is.EqualTo(owner.Path));
        Assert.That(peer.Read(0, value), Is.EqualTo(1));
        Assert.That(value[0], Is.EqualTo(42));
        Assert.That(owner.TryLock(100, 1, true), Is.True);
        Assert.That(peer.TryLock(100, 1, true), Is.False, "Both paths must retain one inode's lock ownership");
    }

    [Test]
    public void GatheredWritesPreserveOffsetsEmptyBuffersAndErrors()
    {
        using IVfsFile file = _vfs.Open(_path);
        byte[] page = Enumerable.Range(0, 65536).Select(i => (byte)(i * 17)).ToArray();
        file.WriteGathered(3, [11, 22, 33], page);
        byte[] bytes = new byte[page.Length + 6];
        Assert.That(file.Read(0, bytes), Is.EqualTo(bytes.Length));
        Assert.That(bytes.AsSpan(0, 6).ToArray(), Is.EqualTo(new byte[] { 0, 0, 0, 11, 22, 33 }));
        Assert.That(bytes.AsSpan(6).ToArray(), Is.EqualTo(page));
        file.WriteGathered(3, [], [44]); file.WriteGathered(4, [55], []);
        file.WriteGathered(bytes.Length + 10, [], []);
        Assert.That(file.Length, Is.EqualTo(bytes.Length));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.WriteGathered(-1, [1], [2]));
        Assert.Throws<OverflowException>(() => file.WriteGathered(long.MaxValue, [1], [2]));
        file.Read(0, bytes);
        Assert.That(bytes.AsSpan(3, 3).ToArray(), Is.EqualTo(new byte[] { 44, 55, 33 }));
        using IVfsFile readOnly = _vfs.Open(_path, readOnly: true);
        Assert.That(Assert.Throws<VfsException>(() => readOnly.WriteGathered(0, [1], [2]))!.ResultCode, Is.EqualTo(8));
    }

    [Test]
    public void ReadOnlyAndMissingFilesHaveExplicitErrors()
    {
        Assert.That(Assert.Throws<VfsException>(() => _vfs.Open(_path, create: false))!.ResultCode, Is.EqualTo(14));
        using (IVfsFile initial = _vfs.Open(_path)) initial.Write(0, [1, 2, 3]);
        using IVfsFile readOnly = _vfs.Open(_path, readOnly: true);
        Assert.That(Assert.Throws<VfsException>(() => readOnly.Write(0, [4]))!.ResultCode, Is.EqualTo(8));
        Assert.That(Assert.Throws<VfsException>(() => readOnly.Truncate(2))!.ResultCode, Is.EqualTo(8));
        Assert.That(Assert.Throws<VfsException>(() => readOnly.Map(0, 3, writable: true))!.ResultCode, Is.EqualTo(8));
        using IVfsMapping mapping = readOnly.Map(0, 3, writable: false);
        Assert.That(mapping.Bytes.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.Throws<ArgumentException>(() => _vfs.Open("invalid\0path"));
    }

    [TestCase(false), TestCase(true)]
    public void RepeatedOpensWhileLockedReuseDescriptorsWithoutLosingLocks(bool readOnly)
    {
        using IVfsFile holder = _vfs.Open(_path);
        holder.Write(0, [42]);
        Assert.That(holder.TryLock(100, 10, exclusive: false), Is.True);
        // readonly.test uses 20,000 opens. Closing a POSIX descriptor drops
        // every process lock on that inode, so closed peers must be reusable.
        byte[] value = new byte[1];
        for (int i = 0; i < 20000; i++)
        {
            using IVfsFile peer = _vfs.Open(_path, readOnly, create: false);
            Assert.That(peer.Read(0, value), Is.EqualTo(1));
            Assert.That(value[0], Is.EqualTo(42));
            Assert.That(peer.QueryLock(100, 10), Is.EqualTo(VfsLockKind.Shared));
        }
        using IVfsFile writer = _vfs.Open(_path);
        Assert.That(writer.TryLock(100, 10, exclusive: true), Is.False);
        holder.Unlock(100, 10);
        Assert.That(writer.TryLock(100, 10, exclusive: true), Is.True);
    }

    [Test]
    public void SharedMappingsAliasFileBytesAndSurviveDescriptorClose()
    {
        IVfsFile first = _vfs.Open(_path);
        using IVfsMapping a = first.Map(3, 32768, writable: true);
        using IVfsFile second = _vfs.Open(_path);
        using IVfsMapping b = second.Map(16, 32768, writable: true);
        a.Bytes[13] = 42;
        a.Barrier();
        b.Barrier();
        Assert.That(b.Bytes[0], Is.EqualTo(42));
        second.Write(17, [99]);
        Assert.That(a.Bytes[14], Is.EqualTo(99));
        first.Dispose();
        Assert.That(a.Bytes[13], Is.EqualTo(42));
        a.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = a.Bytes.Length);
    }

    [Test]
    public void SharedOwnersUpgradeDowngradeAndUnlockIndependently()
    {
        using IVfsFile a = _vfs.Open(_path);
        using IVfsFile b = _vfs.Open(_path);
        Assert.That(a.TryLock(100, 10, exclusive: false), Is.True);
        Assert.That(b.QueryLock(100, 10), Is.EqualTo(VfsLockKind.Shared));
        Assert.That(a.QueryLock(100, 10), Is.EqualTo(VfsLockKind.None));
        Assert.That(b.TryLock(105, 10, exclusive: false), Is.True);
        Assert.That(a.TryLock(100, 10, exclusive: true), Is.False);
        b.Unlock(105, 10);
        Assert.That(a.TryLock(100, 10, exclusive: true), Is.True);
        Assert.That(b.QueryLock(100, 10), Is.EqualTo(VfsLockKind.Exclusive));
        Assert.That(b.TryLock(105, 2, exclusive: false), Is.False);
        Assert.That(a.TryLock(102, 5, exclusive: false), Is.True);
        Assert.That(b.TryLock(102, 5, exclusive: false), Is.True);
        Assert.That(b.TryLock(100, 1, exclusive: false), Is.False);
        a.Unlock(100, 10);
        Assert.That(a.TryLock(101, 3, exclusive: true), Is.False);
        b.Dispose();
        Assert.That(a.TryLock(101, 3, exclusive: true), Is.True);
    }

    [Test]
    public void DatabaseSharedLockRespectsPendingOwnersPartialUnlockAndDisposal()
    {
        const long pending = 0x40000000, first = pending + 2, size = 510;
        using IVfsFile a = _vfs.Open(_path);
        using IVfsFile b = _vfs.Open(_path);
        using IVfsFile c = _vfs.Open(_path);
        Assert.That(a.TryLockDatabaseShared(), Is.True);
        Assert.That(a.TryLockDatabaseShared(), Is.True);
        Assert.That(b.TryLockDatabaseShared(), Is.True);
        Assert.That(c.TryLock(first, size, true), Is.False);
        b.Unlock(first, size);
        Assert.That(c.TryLock(pending, 1, true), Is.True);
        Assert.That(b.TryLockDatabaseShared(), Is.False, "A managed pending owner must block new readers.");
        c.Unlock(pending, 1);
        a.Unlock(first, 1);
        Assert.That(c.TryLock(first, 1, true), Is.True);
        Assert.That(a.TryLockDatabaseShared(), Is.False, "Partial unlock must invalidate the already-held shortcut.");
        c.Unlock(first, 1);
        Assert.That(a.TryLockDatabaseShared(), Is.True);
        Assert.That(b.TryLockDatabaseShared(), Is.True);
        a.Dispose();
        Assert.Throws<ObjectDisposedException>(() => a.TryLockDatabaseShared());
        Assert.That(c.TryLock(first, size, true), Is.False);
        b.Unlock(first, size);
        Assert.That(c.TryLock(first, size, true), Is.True);
    }

    [Test]
    public void SharedOwnerChurnPreservesWiderRangesAndPendingConflicts()
    {
        const long pending = 0x40000000, first = pending + 2, size = 510;
        using IVfsFile a = _vfs.Open(_path);
        using IVfsFile b = _vfs.Open(_path);
        using IVfsFile c = _vfs.Open(_path);
        // An existing generic lock may extend outside the database range.
        Assert.That(a.TryLock(first - 1, size + 2, false), Is.True);
        for (int i = 0; i < 20; i++)
        {
            Assert.That(b.TryLockDatabaseShared(), Is.True);
            b.Unlock(first, size);
            Assert.That(c.TryLock(first - 1, 1, true), Is.False);
            Assert.That(c.TryLock(pending, 1, true), Is.True);
            Assert.That(b.TryLockDatabaseShared(), Is.False);
            c.Unlock(pending, 1);
        }
        Assert.That(b.TryLockDatabaseShared(), Is.True);
        a.Unlock(first, size);
        Assert.That(c.TryLock(first, size, true), Is.False);
        b.Unlock(first, size);
        Assert.That(c.TryLock(first, size, true), Is.True);
        Assert.That(c.TryLock(first - 1, 1, true), Is.False);
        Assert.That(c.TryLock(first + size, 1, true), Is.False);
    }

    [Test]
    public void RepeatedDatabaseRangeRequestsPreserveExactKindAndPartialChanges()
    {
        const long first = 0x40000002, size = 510;
        using IVfsFile a = _vfs.Open(_path);
        using IVfsFile b = _vfs.Open(_path);
        Assert.That(a.TryLock(first, size, false), Is.True);
        Assert.That(a.TryLock(first, size, false), Is.True);
        Assert.That(a.TryLock(first + 17, 1, true), Is.True);
        Assert.That(b.TryLock(first + 17, 1, false), Is.False);
        Assert.That(a.TryLock(first, size, false), Is.True, "A full shared request must downgrade the changed subrange.");
        Assert.That(b.TryLock(first + 17, 1, false), Is.True);
        Assert.That(a.TryLock(first, size, true), Is.False);
        b.Unlock(first + 17, 1);
        Assert.That(a.TryLock(first, size, true), Is.True);
        Assert.That(a.TryLock(first, size, true), Is.True);
        Assert.That(a.TryLock(first + 17, 1, false), Is.True);
        Assert.That(b.TryLock(first + 17, 1, false), Is.True);
        Assert.That(a.TryLock(first, size, true), Is.False, "A partial downgrade must retire an exclusive-kind proof.");
        b.Unlock(first + 17, 1);
        Assert.That(a.TryLock(first, size, true), Is.True);
        a.Unlock(first + 17, 1);
        Assert.That(b.TryLock(first + 17, 1, true), Is.True);
        Assert.That(a.TryLock(first, size, true), Is.False, "Partial unlock must retire both kind proofs.");
        b.Unlock(first + 17, 1);
        Assert.That(a.TryLock(first, size, false), Is.True);
        a.Dispose();
        Assert.Throws<ObjectDisposedException>(() => a.TryLock(first, size, false));
    }

    [Test]
    public void AliasesAndHardLinksShareIdentityAndIndependentHandleLifetime()
    {
        using IVfsFile a = _vfs.Open(_path);
        string alias = System.IO.Path.Combine(_directory, "hard-link.db");
        if (_vfs is MemoryVfs memory) memory.CreateHardLink(_path, alias);
        else if (OperatingSystem.IsWindows()) Run("cmd.exe", "/d", "/c", "mklink", "/H", alias, _path);
        else Run("/bin/ln", _path, alias);
        using IVfsFile b = _vfs.Open(alias);
        Assert.That(b.Path, Is.EqualTo(a.Path), "Same-process aliases must select the same WAL sidecar pathname.");
        Assert.That(a.TryLock(128, 1, exclusive: true), Is.True);
        Assert.That(b.TryLock(128, 1, exclusive: false), Is.False);
        b.Dispose();
        using IVfsFile c = _vfs.Open(System.IO.Path.Combine(_directory, ".", "café-数据.db"));
        Assert.That(c.TryLock(128, 1, exclusive: false), Is.False);
        a.Dispose();
        Assert.That(c.TryLock(128, 1, exclusive: true), Is.True);
    }

    [Test]
    public void DisposedHandlesAndMappingsRejectOperations()
    {
        IVfsFile file = _vfs.Open(_path);
        file.Dispose();
        file.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = file.Length);
        Assert.Throws<ObjectDisposedException>(() => file.Read(0, new byte[1]));
        Assert.Throws<ObjectDisposedException>(() => file.TryLock(0, 1, false));
        Assert.Throws<ObjectDisposedException>(() => file.QueryLock(0, 1));
    }

    [Test]
    public void RandomnessAndTimeAreAvailable()
    {
        byte[] data = new byte[64];
        _vfs.FillRandom(data);
        Assert.That(data, Is.Not.All.Zero);
        Assert.That(_vfs.UtcNow, Is.GreaterThanOrEqualTo(DateTimeOffset.UnixEpoch));
    }

    private static void Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using Process child = Process.Start(start)!;
        Assert.That(child.WaitForExit(10000), Is.True);
        Assert.That(child.ExitCode, Is.Zero, child.StandardError.ReadToEnd());
    }
}
