using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class StorageEdgeTests
{
    private static PagerOptions Options => new() { AutoCheckpointPages = 0, CheckpointOnClose = false, Durability = Durability.Normal };

    [TestCase(0), TestCase(1)]
    public void RecoveryPropagatesUnexpectedShortReadsWithoutDiscardingFullCommit(int skip)
    {
        var fs = new MemoryVfs();
        using (var p = PagePager.Open("/db", Options with { Durability = Durability.Full }, fs))
        { StorageTests.SetVersion(p, 73); p.Commit(); }
        fs.EnqueueFault(new(VfsOperationKind.Read, VfsFaultKind.ShortRead, ByteCount: 1, Skip: skip, Path: "/db-wal"));
        Assert.That(Assert.Throws<EngineException>(() => PagePager.Open("/db", Options, fs))!.Code, Is.EqualTo(ResultCode.IoErrorShortRead));
        using var retry = PagePager.Open("/db", Options, fs);
        Assert.That(StorageTests.Version(retry), Is.EqualTo(73)); retry.Rollback();
    }

    [Test]
    public void ImplausibleWalDatabaseSizeCannotGrowDatabase()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(p, 2); p.Commit();
        using var shm = fs.Open("/db-shm");
        using var index = new WalIndex(shm, true);
        index.WriteHeader(index.ReadHeader()! with { Pages = uint.MaxValue - 1 });
        Assert.That(Assert.Throws<EngineException>(() => p.Checkpoint())!.Code, Is.EqualTo(ResultCode.Corrupt));
        using var main = fs.Open("/db", true, false);
        Assert.That(main.Length, Is.EqualTo(4096));
    }

    [Test]
    public void NoopDoesNotWaitForCheckpointAndReadonlyReturnsCorrectCode()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(p, 8); p.Commit();
        using var lockOwner = fs.Open("/db-shm");
        Assert.That(lockOwner.TryLock(121, 1, true), Is.True);
        Assert.That(p.Checkpoint(CheckpointMode.Noop).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(p.Checkpoint().Code, Is.EqualTo(ResultCode.Busy));
        lockOwner.Unlock(121, 1);
        using var readOnly = PagePager.Open("/db", Options with { ReadOnly = true }, fs);
        Assert.That(Assert.Throws<EngineException>(() => readOnly.Checkpoint(CheckpointMode.Noop))!.Code, Is.EqualTo(ResultCode.ReadOnly));
    }

    [Test]
    public void FailedReadInitializationReleasesWalSlot()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options, fs);
        fs.EnqueueFault(new(VfsOperationKind.Read, Path: "/db"));
        Assert.Throws<VfsException>(() => p.BeginRead());
        Assert.That(p.AutoCommit, Is.True);
        Assert.That(p.TransactionState, Is.EqualTo(PagerTransactionState.None));
        Assert.That(p.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
    }

    [Test]
    public void TruncateRejectsInvalidSizesAndGrowth()
    {
        using var p = PagePager.CreateMemory(Options);
        Assert.Throws<ArgumentOutOfRangeException>(() => p.TruncateImage(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.TruncateImage(uint.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => p.TruncateImage(100)); p.Rollback();
        Assert.That(p.PageCount, Is.EqualTo(1)); p.Rollback();
    }

    [Test]
    public void EmptyMainFileWithRollbackJournalIsNeverInitialized()
    {
        var fs = new MemoryVfs();
        using (fs.Open("/db")) { }
        using (var journal = fs.Open("/db-journal")) journal.Write(0, [1, 2, 3]);
        Assert.That(Assert.Throws<EngineException>(() => PagePager.Open("/db", Options, fs))!.Code, Is.EqualTo(ResultCode.ReadOnlyRollback));
        using var db = fs.Open("/db");
        Assert.That(db.Length, Is.Zero);
    }

    [Test]
    public void FailedImmediateBeginLeavesNoReaderOrTransaction()
    {
        var fs = new MemoryVfs();
        using var first = PagePager.Open("/db", Options, fs);
        using var second = PagePager.Open("/db", Options, fs);
        first.BeginWrite();
        Assert.That(Assert.Throws<EngineException>(() => second.Begin(TransactionMode.Immediate))!.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(second.AutoCommit, Is.True);
        Assert.That(second.TransactionState, Is.EqualTo(PagerTransactionState.None));
        StorageTests.SetVersion(first, 5); first.Commit();
        Assert.That(first.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(StorageTests.Version(second), Is.EqualTo(5)); second.Rollback();
    }

    [Test]
    public void FailedUndoMigrationPreservesSavepointBeforeImages()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options with { UndoMemoryBytes = 4096 }, fs);
        StorageTests.SetVersion(p, 12); p.Savepoint("before-spill");
        fs.EnqueueFault(new(VfsOperationKind.Write, VfsFaultKind.TornWrite, ByteCount: 20));
        Assert.Throws<VfsException>(() => StorageTests.SetVersion(p, 13));
        p.RollbackTo("before-spill");
        Assert.That(StorageTests.Version(p), Is.EqualTo(12)); p.Commit();
        Assert.That(StorageTests.Version(p), Is.EqualTo(12)); p.Rollback();
    }

    [Test]
    public void ExceptionAfterPublicationDoesNotUndoVisibleCommit()
    {
        var fs = new MemoryVfs(); bool inject = true;
        using var p = PagePager.Open("/db", Options with { Observer = point =>
        {
            if (inject && point == "commit-published") throw new InvalidOperationException("observer");
        } }, fs);
        StorageTests.SetVersion(p, 55);
        Assert.Throws<InvalidOperationException>(() => p.Commit()); inject = false;
        Assert.That(p.AutoCommit, Is.True);
        using var second = PagePager.Open("/db", Options, fs);
        Assert.That(StorageTests.Version(second), Is.EqualTo(55)); second.Rollback();
        Assert.That(p.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
    }

    [TestCase(VfsFaultKind.TornWrite), TestCase(VfsFaultKind.DropWrite), TestCase(VfsFaultKind.DeferWrite)]
    public void InvalidUnsyncedTailCannotDestroyEarlierFullCommit(VfsFaultKind fault)
    {
        var fs = new MemoryVfs();
        var first = PagePager.Open("/db", Options with { Durability = Durability.Full }, fs);
        StorageTests.SetVersion(first, 41); first.Commit(); first.Dispose();
        var second = PagePager.Open("/db", Options, fs);
        fs.EnqueueFault(new(VfsOperationKind.Write, fault, ByteCount: 7, Path: "/db-wal"));
        try { StorageTests.SetVersion(second, 42); second.Commit(); } catch (VfsException) { }
        fs.ClearFaults();
        fs.PersistPendingWrites(int.MaxValue, reverse: true);
        fs.Crash(); try { second.Dispose(); } catch (IOException) { }
        using var recovered = PagePager.Open("/db", Options, fs);
        Assert.That(StorageTests.Version(recovered), Is.EqualTo(41U).Or.EqualTo(42U)); recovered.Rollback();
    }

    [Test]
    public void CleanRollbackHeaderReadonlyAndTemporaryFileLifecycle()
    {
        var fs = new MemoryVfs();
        using (var p = PagePager.Open("/db", Options, fs)) { StorageTests.SetVersion(p, 6); p.Commit(); p.Checkpoint(CheckpointMode.Truncate); }
        using (var raw = fs.Open("/db")) raw.Write(18, [1, 1]);
        Assert.That(Assert.Throws<EngineException>(() => PagePager.Open("/db", Options, fs))!.Code, Is.EqualTo(ResultCode.ReadOnly));
        using (var read = PagePager.Open("/db", Options with { ReadOnly = true }, fs))
        { Assert.That(StorageTests.Version(read), Is.EqualTo(6)); read.Rollback(); }
        string name;
        using (var temp = PagePager.CreateTemporary(Options, fs))
        { name = temp.Path; StorageTests.SetVersion(temp, 8); temp.Commit(); Assert.That(StorageTests.Version(temp), Is.EqualTo(8)); temp.Rollback(); }
        Assert.That(fs.Exists(name), Is.False);
        Assert.That(fs.Exists(name + "-wal"), Is.False);
    }

    [TestCase(512), TestCase(65536)]
    public void NativeAcceptsSmallAndMaximumPageFormats(int size)
    {
        string dir = StorageTests.NewDirectory();
        try
        {
            string path = System.IO.Path.Combine(dir, "db");
            using var pager = PagePager.Open(path, Options with { PageSize = size });
            StorageTests.SetVersion(pager, 111); pager.Commit();
            using var native = new StorageTests.NativeChild(path);
            Assert.That(native.Run("PRAGMA page_size; PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { size.ToString(), "111", "ok" }));
        }
        finally { Directory.Delete(dir, true); }
    }
}
