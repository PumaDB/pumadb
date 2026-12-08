using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19WalSectorTests
{
    [TestCase(512, Durability.Normal), TestCase(512, Durability.Full)]
    [TestCase(1024, Durability.Normal), TestCase(1024, Durability.Full)]
    [TestCase(2048, Durability.Normal), TestCase(2048, Durability.Full)]
    public void CheckpointSectorDamagePreservesUnmodifiedNeighborPages(int pageSize, Durability durability)
    {
        var memory = new MemoryVfs();
        var options = new PagerOptions { PageSize = pageSize, Durability = durability,
            AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var pager = PagePager.Open("/checkpoint-sector.db", options, new SectorVfs(memory, 4096));
        int pages = 8192 / pageSize;
        uint changed = (uint)(4096 / pageSize + 1);
        pager.BeginWrite();
        for (uint page = 2; page <= pages; page++) pager.WritePage(page, Enumerable.Repeat((byte)page, pageSize).ToArray());
        pager.Commit();
        Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(PumaDB.Core.ResultCode.Ok));

        // A savepoint rollback must not publish its discarded page version.
        pager.BeginWrite();
        pager.Savepoint("discard");
        pager.WritePage(changed + 1, new byte[pageSize]);
        pager.Spill();
        pager.RollbackTo("discard");
        pager.ReleaseSavepoint("discard");
        pager.WritePage(changed, Enumerable.Repeat((byte)99, pageSize).ToArray());
        pager.Commit();

        // At the database-sync cut, the WAL is durable but a main-file write
        // may trash its entire sector. Recover without any surviving SHM/cache.
        var recovered = new MemoryVfs();
        foreach (string path in new[] { "/checkpoint-sector.db", "/checkpoint-sector.db-wal" })
        {
            using var input = memory.Open(path, true, false);
            byte[] bytes = new byte[checked((int)input.Length)];
            input.Read(0, bytes);
            if (!path.EndsWith("-wal", StringComparison.Ordinal)) bytes.AsSpan(4096, 4096).Fill(0xa5);
            using var output = recovered.Open(path);
            output.Write(0, bytes);
        }
        using var reader = PagePager.Open("/checkpoint-sector.db", options, recovered);
        Assert.That(reader.PageCount, Is.EqualTo(pages));
        for (uint page = 2; page <= pages; page++)
        {
            using var lease = reader.ReadPage(page);
            Assert.That(lease.Span.ToArray(), Is.EqualTo(Enumerable.Repeat(page == changed ? (byte)99 : (byte)page, pageSize).ToArray()), $"page {page}");
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CommittedWalHeaderRecoversTornMainHeaderButRejectsUncommittedOrInvalidWal(Durability durability)
    {
        var memory = new MemoryVfs();
        var options = new PagerOptions { PageSize = 1024, Durability = durability,
            AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var pager = PagePager.Open("/header.db", options, memory);
        StorageTests.SetVersion(pager, 123); pager.Commit();
        foreach (string variation in new[] { "committed", "uncommitted", "checksum" })
        {
            var recovered = new MemoryVfs();
            using (var output = recovered.Open("/header.db")) output.Write(0, Enumerable.Repeat((byte)0xa5, 4096).ToArray());
            using (var input = memory.Open("/header.db-wal", true, false))
            using (var output = recovered.Open("/header.db-wal"))
            {
                byte[] bytes = new byte[checked((int)input.Length)]; input.Read(0, bytes);
                if (variation == "uncommitted")
                {
                    // A complete checksum-valid noncommit frame cannot rescue
                    // the main header. Include only that frame, not FULL padding.
                    Array.Resize(ref bytes, 32 + 24 + 1024);
                    bytes.AsSpan(36, 4).Clear();
                    var sum = WalFormat.Checksum(bytes.AsSpan(32, 8), false, WalFormat.Big(bytes, 24), WalFormat.Big(bytes, 28));
                    sum = WalFormat.Checksum(bytes.AsSpan(56, 1024), false, sum.Item1, sum.Item2);
                    WalFormat.PutBig(bytes, 48, sum.Item1); WalFormat.PutBig(bytes, 52, sum.Item2);
                }
                if (variation == "checksum") bytes[56] ^= 1;
                output.Write(0, bytes);
            }
            if (variation != "committed")
            {
                Assert.Throws<PumaDB.Core.EngineException>(() => PagePager.Open("/header.db", options, recovered), variation);
                continue;
            }
            using var reader = PagePager.Open("/header.db", options, recovered);
            Assert.That(StorageTests.Version(reader), Is.EqualTo(123));
            reader.Rollback();
            Assert.That(reader.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(PumaDB.Core.ResultCode.Ok));
            using var persisted = recovered.Open("/header.db", true, false);
            byte[] header = new byte[100]; persisted.Read(0, header);
            Assert.That(header.AsSpan(0, 16).ToArray(), Is.EqualTo("SQLite format 3\0"u8.ToArray()));
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void SectorProtectionReusesEarlierWalImagesUntilRestart(Durability durability)
    {
        var memory = new MemoryVfs();
        var options = new PagerOptions { PageSize = 1024, Durability = durability,
            AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var pager = PagePager.Open("/reuse-sector.db", options, memory);
        pager.BeginWrite();
        for (uint page = 2; page <= 8; page++) pager.WritePage(page, Enumerable.Repeat((byte)page, 1024).ToArray());
        pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
        for (int restart = 0; restart < 2; restart++)
        {
            pager.BeginWrite(); pager.WritePage(5, Enumerable.Repeat((byte)55, 1024).ToArray()); pager.Commit();
            uint before = pager.LastCommitFrames;
            pager.BeginWrite(); pager.WritePage(6, Enumerable.Repeat((byte)66, 1024).ToArray()); pager.Commit();
            uint growth = pager.LastCommitFrames - before;
            Assert.That(growth, Is.EqualTo(durability == Durability.Normal ? 1u : 4u),
                "Earlier durable WAL copies already protect unchanged sector neighbors; FULL adds only its padding.");
            var recovered = new MemoryVfs();
            foreach (string path in new[] { "/reuse-sector.db", "/reuse-sector.db-wal" })
            {
                using var input = memory.Open(path, true, false);
                byte[] bytes = new byte[checked((int)input.Length)]; input.Read(0, bytes);
                if (!path.EndsWith("-wal", StringComparison.Ordinal)) bytes.AsSpan(4096, 4096).Fill(0xa5);
                using var output = recovered.Open(path); output.Write(0, bytes);
            }
            using var reader = PagePager.Open("/reuse-sector.db", options, recovered);
            for (uint page = 5; page <= 8; page++)
            {
                using var lease = reader.ReadPage(page);
                Assert.That(lease.Span.ToArray(), Is.EqualTo(Enumerable.Repeat(page == 5 ? (byte)55 : page == 6 ? (byte)66 : (byte)page, 1024).ToArray()));
            }
            Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(PumaDB.Core.ResultCode.Ok));
        }
    }

    [TestCase(128), TestCase(256), TestCase(512), TestCase(1024)]
    [TestCase(2048), TestCase(4096), TestCase(8192), TestCase(65536)]
    public void FullCommitSurvivesDamageToEverySectorOverlappedByTheNextWrite(int sectorSize)
    {
        var memory = new MemoryVfs();
        var vfs = new SectorVfs(memory, sectorSize);
        var options = new PagerOptions { PageSize = 512, Durability = Durability.Full,
            AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var pager = PagePager.Open("/sector.db", options, vfs);
        StorageTests.SetVersion(pager, 123);
        pager.Commit();
        long committedLength;
        using (var wal = memory.Open("/sector.db-wal", true, false)) committedLength = wal.Length;
        long boundary = ((32L + 536 + sectorSize - 1) / sectorSize) * sectorSize;

        StorageTests.SetVersion(pager, 456);
        pager.Spill();
        var recovered = new MemoryVfs();
        foreach (string path in new[] { "/sector.db", "/sector.db-wal" })
        {
            using var input = memory.Open(path, true, false);
            byte[] bytes = new byte[checked((int)input.Length)];
            input.Read(0, bytes);
            if (path.EndsWith("-wal", StringComparison.Ordinal))
            {
                // test6.c may trash the whole sector touched by an unsynced
                // write, including bytes preceding that write. Padding must
                // protect a complete earlier commit from this real damage.
                int start = checked((int)(committedLength / sectorSize * sectorSize));
                bytes.AsSpan(start).Fill(0xa5);
            }
            using var output = recovered.Open(path);
            output.Write(0, bytes);
        }
        using var reader = PagePager.Open("/sector.db", options, recovered);
        Assert.That(StorageTests.Version(reader), Is.EqualTo(123));
        Assert.That(committedLength, Is.InRange(boundary, boundary + 535), "wal.c:walFrames sector padding");
    }

    [TestCase(512), TestCase(8192)]
    public void NormalDoesNotAddFullCommitPadding(int sectorSize)
    {
        var memory = new MemoryVfs();
        using var pager = PagePager.Open("/normal.db", new PagerOptions { PageSize = 512,
            Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false }, new SectorVfs(memory, sectorSize));
        StorageTests.SetVersion(pager, 123); pager.Commit();
        using var wal = memory.Open("/normal.db-wal", true, false);
        Assert.That(wal.Length, Is.EqualTo(32 + 536));
    }

    [TestCase(true, false), TestCase(false, true)]
    public void PaddingUsesMainFileCapabilityInsteadOfWalCapability(bool mainPsow, bool walPsow)
    {
        var memory = new MemoryVfs();
        var options = new PagerOptions { AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var pager = PagePager.Open("/capability.db", options,
            new SectorVfs(memory, 4096, mainPsow, walPsow));
        StorageTests.SetVersion(pager, 123);
        pager.Commit();
        using var wal = memory.Open("/capability.db-wal", true, false);
        Assert.That(wal.Length, Is.EqualTo(32 + (mainPsow ? 1 : 2) * 4120));
    }

    private sealed class SectorVfs(IVfs inner, int sectorSize, bool mainPsow = false, bool walPsow = false) : IVfs
    {
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
            => new SectorFile(inner.Open(path, readOnly, create), sectorSize, path.EndsWith("-wal", StringComparison.Ordinal) ? walPsow : mainPsow);
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> bytes) => inner.FillRandom(bytes);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;
    }

    private sealed class SectorFile(IVfsFile inner, int sectorSize, bool psow) : IVfsFile
    {
        public string Path => inner.Path;
        public bool HasMoved => inner.HasMoved;
        public long Length => inner.Length;
        public int SectorSize => sectorSize;
        public bool PowerSafeOverwrite => psow;
        public int Read(long offset, Span<byte> bytes) => inner.Read(offset, bytes);
        public void Write(long offset, ReadOnlySpan<byte> bytes) => inner.Write(offset, bytes);
        public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) => inner.WriteGathered(offset, first, second);
        public void Truncate(long length) => inner.Truncate(length);
        public void Sync(bool fullSync = false) => inner.Sync(fullSync);
        public bool TryLock(long offset, long length, bool exclusive) => inner.TryLock(offset, length, exclusive);
        public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
        public void Unlock(long offset, long length) => inner.Unlock(offset, length);
        public IVfsMapping Map(long offset, int length, bool writable) => inner.Map(offset, length, writable);
        public void Dispose() => inner.Dispose();
    }
}
