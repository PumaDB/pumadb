using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class PagerRetentionTests
{
    private static PagerOptions Options => new() { Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false, CachePages = 2 };

    [Test]
    public void OwnCommitsAndUnchangedReadTransactionsReuseCachedPages()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(p, 1); p.Commit();
        fs.ClearOperations();
        for (uint i = 2; i <= 25; i++)
        {
            Assert.That(StorageTests.Version(p), Is.EqualTo(i - 1)); p.Rollback();
            StorageTests.SetVersion(p, i); p.Commit();
        }
        Assert.That(fs.Operations.Where(o => o.Kind == VfsOperationKind.Read && (o.Path == System.IO.Path.GetFullPath("/db") || o.Path == System.IO.Path.GetFullPath("/db-wal"))), Is.Empty);
        Assert.That(p.CachedBytes, Is.EqualTo(4096));
    }

    [Test]
    public void PinnedCommittedAndPrivateVersionsSurviveWritesButRollbackClearsPrivateCache()
    {
        using var p = PagePager.CreateMemory(Options with { CachePages = 3 });
        StorageTests.SetVersion(p, 1); p.Commit();
        using var committed = p.ReadPage(1);
        StorageTests.SetVersion(p, 2);
        using var staged = p.ReadPage(1);
        StorageTests.SetVersion(p, 3); p.Commit();
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(committed.Span[60..]), Is.EqualTo(1));
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(staged.Span[60..]), Is.EqualTo(2));
        Assert.That(StorageTests.Version(p), Is.EqualTo(3)); p.Rollback();
        StorageTests.SetVersion(p, 4); p.Rollback();
        Assert.That(StorageTests.Version(p), Is.EqualTo(3)); p.Rollback();
    }

    [Test]
    public void ExternalCommitAndWalResetInvalidateEqualFrameCountSnapshots()
    {
        var fs = new MemoryVfs();
        using var writer = PagePager.Open("/db", Options, fs);
        using var reader = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(writer, 1); writer.Commit();
        Assert.That(StorageTests.Version(reader), Is.EqualTo(1)); reader.Rollback();
        uint frames = writer.Checkpoint(CheckpointMode.Noop).LogFrames;
        writer.Checkpoint(CheckpointMode.Truncate);
        StorageTests.SetVersion(writer, 2); writer.Commit();
        Assert.That(writer.Checkpoint(CheckpointMode.Noop).LogFrames, Is.EqualTo(frames));
        Assert.That(StorageTests.Version(reader), Is.EqualTo(2)); reader.Rollback();
    }

    [Test]
    public void FailedCommitCannotLeaveAReusablePrivateCacheImage()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(p, 7); p.Commit();
        StorageTests.SetVersion(p, 8);
        fs.EnqueueFault(new(VfsOperationKind.Write, VfsFaultKind.TornWrite, ByteCount: 4, Path: "/db-wal"));
        Assert.Throws<VfsException>(p.Commit);
        fs.ClearFaults(); p.Rollback();
        Assert.That(StorageTests.Version(p), Is.EqualTo(7)); p.Rollback();
    }

    [Test]
    public void NativeSchemaChangesCheckpointAndResetInvalidateRetainedCache()
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "db");
            using var p = PagePager.Open(path, Options);
            StorageTests.SetVersion(p, 1); p.Commit();
            using var old = p.ReadPage(1); p.Rollback();
            using var native = new StorageTests.NativeChild(path);
            native.Run("CREATE TABLE t(x); PRAGMA user_version=99; PRAGMA wal_checkpoint(TRUNCATE);");
            Assert.That(StorageTests.Version(p), Is.EqualTo(99));
            Assert.That(p.PageCount, Is.EqualTo(2));
            using (var header = p.ReadPage(1)) Assert.That(BinaryPrimitives.ReadUInt32BigEndian(header.Span[40..]), Is.GreaterThan(BinaryPrimitives.ReadUInt32BigEndian(old.Span[40..])));
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(old.Span[60..]), Is.EqualTo(1));
            p.Rollback();
            native.Run("PRAGMA user_version=101;");
            Assert.That(StorageTests.Version(p), Is.EqualTo(101)); p.Rollback();
            Assert.That(native.Run("PRAGMA integrity_check;"), Is.EqualTo(new[] { "ok" }));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(false), TestCase(true)]
    public void PathReplacementDuringPrivateWriteIsRejectedBeforeAnyWalMutation(bool spill)
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options, fs);
        StorageTests.SetVersion(p, 1); p.Commit();
        StorageTests.SetVersion(p, 2);
        fs.Delete("/db");
        using (var replacement = fs.Open("/db")) replacement.Write(0, [11, 22, 33]);
        fs.ClearOperations();
        Assert.That(Assert.Throws<EngineException>(() => { if (spill) p.Spill(); else p.Commit(); })!.Code, Is.EqualTo(ResultCode.ReadOnlyDatabaseMoved));
        Assert.That(fs.Operations.Any(o => o.Kind == VfsOperationKind.Write), Is.False);
        p.Rollback();
        using var preserved = fs.Open("/db", true, false);
        Assert.That(preserved.Length, Is.EqualTo(3));
    }
}
