using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19WalSizeLimitTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CrashImmediatelyAfterSizeLimitTruncationCannotReplayAnOldCommit(Durability mode)
    {
        var disk = new MemoryVfs();
        var vfs = new TruncateObserver(disk);
        var options = new PagerOptions { PageSize = 1024, Durability = mode, AutoCheckpointPages = 0,
            JournalSizeLimit = 4096, CheckpointOnClose = false };
        using var pager = PagePager.Open("/limit.db", options, vfs);
        for (uint version = 1; version <= 24; version++)
        {
            StorageTests.SetVersion(pager, version);
            pager.Commit();
        }
        pager.Checkpoint(CheckpointMode.Passive);
        var cuts = new List<MemoryVfs>();
        vfs.AfterTruncate = () =>
        {
            var image = new MemoryVfs();
            foreach (string path in new[] { "/limit.db", "/limit.db-wal" })
            {
                using var input = disk.Open(path, true, false);
                byte[] bytes = new byte[checked((int)input.Length)];
                Assert.That(input.Read(0, bytes), Is.EqualTo(bytes.Length));
                using var output = image.Open(path);
                output.Write(0, bytes);
            }
            cuts.Add(image);
        };
        disk.ClearOperations();
        StorageTests.SetVersion(pager, 25);
        pager.Commit();
        Assert.That(cuts, Has.Count.EqualTo(1), "The capped restart must perform a real WAL truncate");
        using var recovered = PagePager.Open("/limit.db", options, cuts[0]);
        Assert.That(StorageTests.Version(recovered), Is.AnyOf(24, 25),
            "A surviving old WAL prefix must never overwrite the fully checkpointed version 24");
        var operations = disk.Operations.ToList();
        int header = operations.FindIndex(o => o.Kind == VfsOperationKind.Write && o.Path.EndsWith("-wal") && o.Offset == 0);
        int sync = operations.FindIndex(header + 1, o => o.Kind == VfsOperationKind.Sync && o.Path.EndsWith("-wal"));
        int truncate = operations.FindIndex(o => o.Kind == VfsOperationKind.Truncate && o.Path.EndsWith("-wal"));
        Assert.That(header, Is.GreaterThanOrEqualTo(0));
        Assert.That(sync, Is.GreaterThan(header));
        Assert.That(truncate, Is.GreaterThan(sync), "walFrames invalidates and syncs the old header before limiting WAL size");
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, false), TestCase(Durability.Full, true)]
    public void OptionalSizeLimitFailureDoesNotFailTheCommit(Durability mode, bool after)
    {
        var disk = new MemoryVfs();
        var vfs = new TruncateObserver(disk);
        using var pager = PagePager.Open("/limit.db", new() { PageSize = 1024, Durability = mode,
            AutoCheckpointPages = 0, JournalSizeLimit = 4096, CheckpointOnClose = false }, vfs);
        for (uint version = 1; version <= 24; version++) { StorageTests.SetVersion(pager, version); pager.Commit(); }
        pager.Checkpoint(CheckpointMode.Passive);
        int injected = 0;
        Action fail = () => { injected++; throw new VfsException(10, 0, "Size-limit fault"); };
        if (after) vfs.AfterTruncate = fail; else vfs.BeforeTruncate = fail;
        StorageTests.SetVersion(pager, 25);
        Assert.DoesNotThrow(pager.Commit, "wal.c:walLimitSize treats this optimization as benign");
        Assert.That(injected, Is.EqualTo(1));
        Assert.That(StorageTests.Version(pager), Is.EqualTo(25));
    }

    private sealed class TruncateObserver(IVfs inner) : IVfs
    {
        internal Action? BeforeTruncate, AfterTruncate;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
            => new File(inner.Open(path, readOnly, create), this);
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> bytes) => inner.FillRandom(bytes);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;
        private sealed class File(IVfsFile inner, TruncateObserver owner) : IVfsFile
        {
            public string Path => inner.Path;
            public bool HasMoved => inner.HasMoved;
            public long Length => inner.Length;
            public int SectorSize => inner.SectorSize;
            public int Read(long offset, Span<byte> bytes) => inner.Read(offset, bytes);
            public void Write(long offset, ReadOnlySpan<byte> bytes) => inner.Write(offset, bytes);
            public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) => inner.WriteGathered(offset, first, second);
            public void Truncate(long length)
            {
                bool wal = Path.EndsWith("-wal", StringComparison.Ordinal);
                if (wal) owner.BeforeTruncate?.Invoke();
                inner.Truncate(length);
                if (wal) owner.AfterTruncate?.Invoke();
            }
            public void Sync(bool fullSync = false) => inner.Sync(fullSync);
            public bool TryLock(long offset, long length, bool exclusive) => inner.TryLock(offset, length, exclusive);
            public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
            public void Unlock(long offset, long length) => inner.Unlock(offset, length);
            public IVfsMapping Map(long offset, int length, bool writable) => inner.Map(offset, length, writable);
            public void Dispose() => inner.Dispose();
        }
    }
}
