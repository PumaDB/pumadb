using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class WalLockFailureTests
{
    private static PagerOptions Options => new()
    { Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false };

    [TestCase(CheckpointMode.Restart, false)]
    [TestCase(CheckpointMode.Restart, true)]
    [TestCase(CheckpointMode.Truncate, false)]
    [TestCase(CheckpointMode.Truncate, true)]
    public void CheckpointReleasesEarlierReaderSlotsWhenLaterAcquisitionFails(CheckpointMode mode, bool after)
    {
        var vfs = new MemoryVfs();
        using var pager = PagePager.Open("/lock-failure/db", Options, vfs);
        StorageTests.SetVersion(pager, 1); pager.Commit();
        Assert.That(pager.Checkpoint(CheckpointMode.Full).Code, Is.EqualTo(ResultCode.Ok));
        using IVfsFile observer = vfs.Open("/lock-failure/db-shm");
        // CKPT, WRITE, read-1 succeed; read-2 fails.
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Lock, Skip: 3, After: after, Path: "/lock-failure/db-shm"));
        Assert.Throws<VfsException>(() => pager.Checkpoint(mode));
        Assert.That(observer.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        Assert.That(pager.Checkpoint(mode).Code, Is.EqualTo(ResultCode.Ok));
    }

    [TestCase(false), TestCase(true)]
    public void WriterResetReleasesEarlierReaderSlotsWhenLaterAcquisitionFails(bool after)
    {
        var vfs = new MemoryVfs();
        using var pager = PagePager.Open("/lock-failure/db", Options, vfs);
        StorageTests.SetVersion(pager, 1); pager.Commit();
        pager.Checkpoint(CheckpointMode.Full);
        pager.BeginRead();
        using IVfsFile observer = vfs.Open("/lock-failure/db-shm");
        // WRITE and read-1 succeed; read-2 fails while resetting the WAL.
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Lock, Skip: 2, After: after, Path: "/lock-failure/db-shm"));
        Assert.Throws<VfsException>(() => pager.BeginWrite());
        Assert.That(observer.QueryLock(124, 4), Is.EqualTo(VfsLockKind.None));
        Assert.That(observer.QueryLock(120, 1), Is.EqualTo(VfsLockKind.None));
        pager.Rollback();
        StorageTests.SetVersion(pager, 2); pager.Commit();
        Assert.That(StorageTests.Version(pager), Is.EqualTo(2)); pager.Rollback();
    }

    [Test]
    public void ReleasingCheckpointStillUnlocksCheckpointSlotAfterWriterUnlockError()
    {
        var underlying = new MemoryVfs();
        var vfs = new UnlockFaultVfs(underlying);
        using var pager = PagePager.Open("/lock-failure/db", Options, vfs);
        StorageTests.SetVersion(pager, 1); pager.Commit();
        using IVfsFile observer = underlying.Open("/lock-failure/db-shm");
        vfs.FailAfterUnlock = 120;
        Assert.Throws<VfsException>(() => pager.Checkpoint(CheckpointMode.Full));
        Assert.That(observer.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
    }

    [Test]
    public void ReleasingReaderGroupAttemptsEverySlotAfterAnUnlockError()
    {
        var underlying = new MemoryVfs();
        var vfs = new UnlockFaultVfs(underlying);
        using var pager = PagePager.Open("/lock-failure/db", Options, vfs);
        StorageTests.SetVersion(pager, 1); pager.Commit();
        pager.Checkpoint(CheckpointMode.Full);
        using IVfsFile observer = underlying.Open("/lock-failure/db-shm");
        vfs.FailAfterUnlock = 124;
        Assert.That(Assert.Throws<VfsException>(() => pager.Checkpoint(CheckpointMode.Restart))!.ResultCode, Is.EqualTo(10 | (8 << 8)));
        Assert.That(observer.QueryLock(120, 8), Is.EqualTo(VfsLockKind.None));
        Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
    }

    private sealed class UnlockFaultVfs(IVfs inner) : IVfs
    {
        internal long? FailAfterUnlock;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true) => new FaultFile(this, inner.Open(path, readOnly, create));
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;

        private sealed class FaultFile(UnlockFaultVfs owner, IVfsFile file) : IVfsFile
        {
            public string Path => file.Path;
            public bool HasMoved => file.HasMoved;
            public long Length => file.Length;
            public int Read(long offset, Span<byte> destination) => file.Read(offset, destination);
            public void Write(long offset, ReadOnlySpan<byte> source) => file.Write(offset, source);
            public void Truncate(long length) => file.Truncate(length);
            public void Sync(bool fullSync = false) => file.Sync(fullSync);
            public bool TryLock(long offset, long length, bool exclusive) => file.TryLock(offset, length, exclusive);
            public VfsLockKind QueryLock(long offset, long length) => file.QueryLock(offset, length);
            public void Unlock(long offset, long length)
            {
                file.Unlock(offset, length);
                if (Path.EndsWith("-shm", StringComparison.Ordinal) && owner.FailAfterUnlock == offset)
                {
                    owner.FailAfterUnlock = null;
                    throw new VfsException(10 | (8 << 8), 0, "Injected post-unlock error.");
                }
            }
            public IVfsMapping Map(long offset, int length, bool writable) => file.Map(offset, length, writable);
            public void Dispose() => file.Dispose();
        }
    }
}
