using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class WalIndexOptimizationTests
{
    [TestCase(false), TestCase(true)]
    public void SaturatedCorruptHashNeverReturnsAMissingOrStalePage(bool matchingPage)
    {
        var vfs = new MemoryVfs();
        using var file = vfs.Open("/wal-index/corrupt-chain");
        using var index = new WalIndex(file, writable: true);
        index.Append(1, 7);
        using (var mapping = file.Map(0, 32768, true))
        {
            // wal2-11 fills every hash slot. Include a valid matching slot:
            // even a possible answer cannot make a nonterminating chain valid.
            var hash = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(mapping.Bytes[16384..]);
            hash.Fill(matchingPage ? (ushort)1 : (ushort)400);
            mapping.Barrier();
        }
        Assert.That(Assert.Throws<EngineException>(() => index.Find(7, 1, 1))!.Code, Is.EqualTo(ResultCode.Corrupt));
    }

    [Test]
    public void LongCollisionChainsKeepOldSnapshotsAndSurviveBlockRollover()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open("/wal-index/long-collisions");
        using var writer = new WalIndex(file, writable: true);
        using var reader = new WalIndex(file, writable: false);
        // Repeated small commits to the same page are the growing-WAL hot path.
        // Include wraparound at the last bucket and both sides of block rollover.
        uint page = 8191;
        for (uint frame = 1; frame <= 4100; frame++) writer.Append(frame, page);
        foreach (uint snapshot in new uint[] { 1, 300, 3000, 4061, 4062, 4063, 4100 })
            Assert.That(reader.Find(page, snapshot, 1), Is.EqualTo(snapshot));
        writer.Cleanup(4060);
        for (uint frame = 4061; frame <= 4100; frame++) writer.Append(frame, page + 8192);
        Assert.That(reader.Find(page, 4100, 1), Is.EqualTo(4060));
        Assert.That(reader.Find(page + 8192, 4060, 1), Is.Zero);
        Assert.That(reader.Find(page + 8192, 4100, 1), Is.EqualTo(4100));
    }

    [TestCase(0U)]
    [TestCase(1U)]
    [TestCase(4061U)]
    [TestCase(4062U)]
    [TestCase(4063U)]
    [TestCase(8157U)]
    [TestCase(8158U)]
    [TestCase(8159U)]
    public void NewWriterReplacesAbandonedTailAcrossHashBlockBoundaries(uint committed)
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open("/wal-index/abandoned");
        uint tailEnd = committed + 8;
        using (var abandoned = new WalIndex(file, writable: true))
        {
            for (uint frame = 1; frame <= committed; frame++) abandoned.Append(frame, frame);
            for (uint frame = committed + 1; frame <= tailEnd; frame++)
                abandoned.Append(frame, 100000 + frame);
            abandoned.WriteHeader(new WalHeader(1, committed, 1, 4096, false, 0, 0, 1, 2));
            // A killed writer leaves these tail mappings without publishing them.
        }

        using var next = new WalIndex(file, writable: true);
        for (uint frame = committed + 1; frame <= tailEnd; frame++)
        {
            next.Append(frame, 200000 + frame);
            Assert.That(next.Find(200000 + frame, frame, 1), Is.EqualTo(frame));
            Assert.That(next.Find(100000 + frame, frame, 1), Is.Zero);
            if (committed > 0)
                Assert.That(next.Find(committed, frame, 1), Is.EqualTo(committed), "Committed mappings remain visible.");
        }
        for (uint frame = committed + 1; frame <= tailEnd; frame++)
        {
            Assert.That(next.Find(100000 + frame, tailEnd, 1), Is.Zero);
            Assert.That(next.PageNumber(frame), Is.EqualTo(200000 + frame));
        }
    }

    [Test]
    public void TailCleanupPreservesCommittedCollisionChainsAndRepeatedSavepointReuse()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open("/wal-index/collisions");
        using var index = new WalIndex(file, writable: true);
        for (uint frame = 1; frame <= 20; frame++) index.Append(frame, 1 + 8192 * frame);
        for (int cycle = 0; cycle < 5; cycle++)
        {
            // Simulate a stale tail left by another writer, then append without
            // explicit cleanup. All pages intentionally share a hash bucket.
            for (uint frame = 21; frame <= 30; frame++) index.Append(frame, 1 + 8192 * (100 + frame));
            for (uint frame = 21; frame <= 25; frame++) index.Append(frame, 1 + 8192 * frame);
            for (uint frame = 1; frame <= 25; frame++)
                Assert.That(index.Find(1 + 8192 * frame, 25, 1), Is.EqualTo(frame));
            index.Cleanup(20); // Explicit savepoint rollback remains eager.
            for (uint frame = 21; frame <= 30; frame++)
                Assert.That(index.PageNumber(frame), Is.Zero);
        }
    }

    [Test]
    public void CachedHeadersStillValidateDuplicateCopiesChecksumsAndExternalChanges()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open("/wal-index/header");
        using var index = new WalIndex(file, writable: true);
        using var external = new WalIndex(file, writable: true);
        var original = new WalHeader(1, 2, 3, 4096, false, 4, 5, 6, 7);
        index.WriteHeader(original);
        Assert.That(index.ReadHeader(), Is.SameAs(original));
        foreach (WalHeader changed in new[]
        {
            original with { Change = 9 }, original with { Frames = 9 }, original with { Pages = 9 },
            original with { PageSize = 65536 }, original with { BigChecksum = true },
            original with { Checksum1 = 9 }, original with { Checksum2 = 9 },
            original with { Salt1 = 9 }, original with { Salt2 = 9 },
        })
        {
            external.WriteHeader(changed);
            Assert.That(index.ReadHeader(), Is.EqualTo(changed));
            external.WriteHeader(original);
            Assert.That(index.ReadHeader(), Is.EqualTo(original));
        }
        file.Write(0, [0]); // Both copies must agree before a cached value is used.
        Assert.That(index.ReadHeader(), Is.Null);
        file.Write(48, [0]); // Identical but checksum-invalid copies are not accepted.
        Assert.That(index.ReadHeader(), Is.Null);
        external.WriteHeader(original);
        Assert.That(index.ReadHeader(), Is.EqualTo(original));
    }
}
