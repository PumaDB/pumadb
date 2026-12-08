using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class WalRecoveryTests
{
    [Test]
    public void RebuildKeepsCommittedMappingsVisibleAcrossBlockBoundaries()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open("/wal-recovery/index");
        using var index = new WalIndex(file, writable: true);
        const uint frames = 4100;
        for (uint frame = 1; frame <= frames; frame++) index.Append(frame, frame);
        var header = new WalHeader(7, frames, frames, 4096, false, 10, 20, 30, 40);
        index.WriteHeader(header);
        index.Set(96, 19); index.Set(104, 2000); index.Set(128, 99);
        byte[] beforeHeader = new byte[136];
        file.Read(0, beforeHeader);

        using (WalIndex.Rebuilder rebuild = index.BeginRebuild())
        {
            for (uint frame = 1; frame <= frames; frame++)
            {
                rebuild.Append(frame, frame);
                Assert.That(index.Find(1, frames, 1), Is.EqualTo(1));
                Assert.That(index.Find(4062, frames, 1), Is.EqualTo(4062));
                Assert.That(index.Find(4063, frames, 1), Is.EqualTo(4063));
                Assert.That(index.Find(frames, frames, 1), Is.EqualTo(frames));
            }
            rebuild.Finish();
        }

        byte[] afterHeader = new byte[136];
        file.Read(0, afterHeader);
        Assert.That(afterHeader, Is.EqualTo(beforeHeader), "Recovery copies data/hash areas without overwriting live header/read marks.");
        Assert.That(index.ReadHeader(), Is.EqualTo(header));
    }

    [Test]
    public void AbandoningPartialRebuildLeavesExistingReaderMappingsUntouched()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open("/wal-recovery/partial");
        using var index = new WalIndex(file, writable: true);
        index.Append(1, 1);
        index.Append(2, 8193); // Same hash bucket as page 1.
        using (WalIndex.Rebuilder rebuild = index.BeginRebuild()) rebuild.Append(1, 1);
        Assert.That(index.Find(8193, 2, 1), Is.EqualTo(2));
    }

    [Test]
    public void PagerReaderCanReadDuringEveryFrameOfAnotherConnectionsRecovery()
    {
        var underlying = new MemoryVfs();
        var vfs = new ObserveReadsVfs(underlying);
        var options = new PagerOptions
        {
            Durability = Durability.Normal, CheckpointOnClose = false,
            AutoCheckpointPages = 0, CachePages = 1,
        };
        using var writer = PagePager.Open("/wal-recovery/db", options, vfs);
        byte[] pageOne;
        using (PageReadLease lease = writer.ReadPage(1)) pageOne = lease.Span.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(pageOne.AsSpan(60), 42);
        writer.WritePage(1, pageOne);
        byte[] pageTwo = new byte[4096]; pageTwo[0] = 77;
        writer.WritePage(2, pageTwo);
        writer.Commit();

        using var reader = PagePager.Open("/wal-recovery/db", options, vfs);
        using (PageReadLease lease = reader.ReadPage(1)) Assert.That(BinaryPrimitives.ReadUInt32BigEndian(lease.Span[60..]), Is.EqualTo(42));
        using (IVfsFile shm = underlying.Open("/wal-recovery/db-shm"))
        {
            shm.Write(12, [0]); // Invalidate both header copies; retain existing data/hash.
            shm.Write(60, [0]);
        }
        int observations = 0;
        vfs.AfterRecoveryFrameRead = () =>
        {
            using (PageReadLease second = reader.ReadPage(2)) Assert.That(second.Span[0], Is.EqualTo(77));
            using (PageReadLease first = reader.ReadPage(1)) Assert.That(BinaryPrimitives.ReadUInt32BigEndian(first.Span[60..]), Is.EqualTo(42));
            observations++;
        };
        using (PagePager recovered = PagePager.Open("/wal-recovery/db", options, vfs))
        {
            vfs.AfterRecoveryFrameRead = null;
            using PageReadLease lease = recovered.ReadPage(2);
            Assert.That(lease.Span[0], Is.EqualTo(77));
        }
        Assert.That(observations, Is.GreaterThanOrEqualTo(2));
    }

    private sealed class ObserveReadsVfs(IVfs inner) : IVfs
    {
        internal Action? AfterRecoveryFrameRead;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true) => new ObservedFile(this, inner.Open(path, readOnly, create));
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;

        private sealed class ObservedFile(ObserveReadsVfs owner, IVfsFile file) : IVfsFile
        {
            public string Path => file.Path;
            public bool HasMoved => file.HasMoved;
            public long Length => file.Length;
            public int Read(long offset, Span<byte> destination)
            {
                int read = file.Read(offset, destination);
                // Frame scanner reads header+page together; ordinary reader I/O
                // uses exactly the page size and must not recursively observe.
                if (Path.EndsWith("-wal", StringComparison.Ordinal) && offset >= 32 && destination.Length == 4096 + 24)
                    owner.AfterRecoveryFrameRead?.Invoke();
                return read;
            }
            public void Write(long offset, ReadOnlySpan<byte> source) => file.Write(offset, source);
            public void Truncate(long length) => file.Truncate(length);
            public void Sync(bool fullSync = false) => file.Sync(fullSync);
            public bool TryLock(long offset, long length, bool exclusive) => file.TryLock(offset, length, exclusive);
            public VfsLockKind QueryLock(long offset, long length) => file.QueryLock(offset, length);
            public void Unlock(long offset, long length) => file.Unlock(offset, length);
            public IVfsMapping Map(long offset, int length, bool writable) => file.Map(offset, length, writable);
            public void Dispose() => file.Dispose();
        }
    }
}
