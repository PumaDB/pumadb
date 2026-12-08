using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class StorageHeaderBoundsTests
{
    private static PagerOptions Options => new()
    {
        AutoCheckpointPages = 0, CheckpointOnClose = false, Durability = Durability.Normal
    };

    [Test]
    public void ReservedDatabasePageCountIsRejectedBeforeOpeningWal()
    {
        var fs = new MemoryVfs();
        byte[] page = WalFormat.EmptyDatabase(4096);
        WalFormat.PutBig(page, 28, uint.MaxValue);
        using (var file = fs.Open("/db")) file.Write(0, page);
        Assert.That(Assert.Throws<EngineException>(() => PagePager.Open("/db", Options, fs))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
        Assert.That(fs.Exists("/db-wal"), Is.False);
    }

    [Test]
    public void MaximumLegalCountRemainsValidAndStaleCountsUsePhysicalSize()
    {
        byte[] page = WalFormat.EmptyDatabase(4096);
        WalFormat.PutBig(page, 28, DatabaseConstants.MaximumPageCount);
        Assert.That(WalFormat.DatabaseHeader(page, 4096).Pages, Is.EqualTo(DatabaseConstants.MaximumPageCount));

        WalFormat.PutBig(page, 28, uint.MaxValue);
        WalFormat.PutBig(page, 92, 2); // A mismatched version-valid-for field invalidates the count.
        Assert.That(WalFormat.DatabaseHeader(page, 4096).Pages, Is.EqualTo(1));

        WalFormat.PutBig(page, 28, 0);
        Assert.That(WalFormat.DatabaseHeader(page, (long)DatabaseConstants.MaximumPageCount * 4096).Pages,
            Is.EqualTo(DatabaseConstants.MaximumPageCount));
    }

    [TestCase(0L), TestCase(100L), TestCase(-4096L), TestCase(17_592_186_040_320L), TestCase(long.MaxValue)]
    public void InvalidPhysicalCountReturnsCorruptInsteadOfOverflow(long length)
    {
        byte[] page = WalFormat.EmptyDatabase(4096);
        WalFormat.PutBig(page, 28, 0);
        Assert.That(Assert.Throws<EngineException>(() => WalFormat.DatabaseHeader(page, length))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
    }

    [TestCase(uint.MaxValue, 1u), TestCase(1u, uint.MaxValue), TestCase(0u, uint.MaxValue)]
    public void InvalidWalIndexCountsAreRejectedBeforeStartingRead(uint frames, uint pages)
    {
        var fs = new MemoryVfs();
        using var pager = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(pager, 2); pager.Commit();
        using var shm = fs.Open("/db-shm");
        using var index = new WalIndex(shm, true);
        index.WriteHeader(index.ReadHeader()! with { Frames = frames, Pages = pages });
        Assert.That(Assert.Throws<EngineException>(() => pager.BeginRead())!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(pager.AutoCommit, Is.True);
        Assert.That(pager.TransactionState, Is.EqualTo(PagerTransactionState.None));
    }
}
