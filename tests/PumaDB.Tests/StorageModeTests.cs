using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class StorageModeTests
{
    [TestCase(TransactionMode.Deferred), TestCase(TransactionMode.Immediate), TestCase(TransactionMode.Exclusive)]
    public void WalTransactionModesPreserveReaderVisibility(TransactionMode mode)
    {
        var fs = new MemoryVfs();
        var options = new PagerOptions { AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var writer = PagePager.Open("/db", options, fs);
        using var reader = PagePager.Open("/db", options, fs);
        using var contender = PagePager.Open("/db", options, fs);
        writer.Begin(mode);
        Assert.That(writer.AutoCommit, Is.False);
        Assert.That(writer.TransactionState, Is.EqualTo(mode == TransactionMode.Deferred ? PagerTransactionState.None : PagerTransactionState.Write));
        StorageTests.SetVersion(writer, 81);
        Assert.That(StorageTests.Version(reader), Is.Zero);
        Assert.That(Assert.Throws<EngineException>(() => contender.Begin(TransactionMode.Immediate))!.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(contender.AutoCommit, Is.True);
        writer.Commit();
        Assert.That(StorageTests.Version(reader), Is.Zero);
        reader.Rollback();
        Assert.That(StorageTests.Version(reader), Is.EqualTo(81)); reader.Rollback();
    }

    [TestCase(Durability.Normal, false, false), TestCase(Durability.Normal, false, true), TestCase(Durability.Normal, true, false),
     TestCase(Durability.Full, false, false), TestCase(Durability.Full, false, true), TestCase(Durability.Full, true, false)]
    public void CommitAndCheckpointPropagateIndependentSyncControls(Durability durability, bool fullSync, bool checkpointSync)
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", new() { Durability = durability, FullFileSync = fullSync,
            CheckpointFullFileSync = checkpointSync, AutoCheckpointPages = 0, CheckpointOnClose = false }, fs);
        // Establish a reusable WAL so the measured second commit has no header initialization sync.
        StorageTests.SetVersion(p, 1); p.Commit(); fs.ClearOperations();
        StorageTests.SetVersion(p, 2); p.Commit();
        var commit = fs.Operations.Where(o => o.Kind == VfsOperationKind.Sync).ToArray();
        Assert.That(commit.Length, Is.EqualTo(durability == Durability.Full ? 1 : 0));
        if (commit.Length != 0)
        {
            Assert.That(commit[0].Path, Is.EqualTo(System.IO.Path.GetFullPath("/db-wal")));
            Assert.That(commit[0].FullSync, Is.EqualTo(fullSync));
        }
        fs.ClearOperations();
        Assert.That(p.Checkpoint(CheckpointMode.Full).Code, Is.EqualTo(ResultCode.Ok));
        var checkpoint = fs.Operations.Where(o => o.Kind == VfsOperationKind.Sync).ToArray();
        Assert.That(checkpoint.Select(o => o.Path), Is.EqualTo(new[] { System.IO.Path.GetFullPath("/db-wal"), System.IO.Path.GetFullPath("/db") }));
        Assert.That(checkpoint.All(o => o.FullSync == (fullSync || checkpointSync)), Is.True);
    }
}
