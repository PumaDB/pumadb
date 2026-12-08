using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class WalLogPerformanceTests
{
    private static readonly string Path = System.IO.Path.GetFullPath("/wal-performance/db");
    private const int PageSize = 512;
    private static PagerOptions Options => new() { Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false };

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void RestartSynchronizesEveryWalHeaderButDirectoryOnlyOnce(Durability durability)
    {
        var vfs = new MemoryVfs();
        using IVfsFile database = CreateDatabase(vfs);
        using var wal = new WalLog(vfs, database, PageSize, Options with { Durability = durability });
        byte[] data = WalFormat.EmptyDatabase(PageSize);
        for (int cycle = 0; cycle < 3; cycle++)
        {
            wal.BeginWrite();
            vfs.ClearOperations();
            wal.Append(1, data, 1); wal.Publish(1, data, 1); wal.End(false);
            VfsOperation[] operations = vfs.Operations.ToArray();
            int header = Array.FindIndex(operations, x => x.Path == Path + "-wal" && x.Kind == VfsOperationKind.Write && x.Offset == 0);
            int sync = Array.FindIndex(operations, header + 1, x => x.Path == Path + "-wal" && x.Kind == VfsOperationKind.Sync);
            int frame = Array.FindIndex(operations, x => x.Path == Path + "-wal" && x.Kind == VfsOperationKind.Write && x.Offset == WalFormat.HeaderSize);
            Assert.That(header, Is.GreaterThanOrEqualTo(0));
            Assert.That(sync, Is.GreaterThan(header).And.LessThan(frame), "Every reused WAL header is synchronized before its first frame.");
            Assert.That(operations.Count(x => x.Kind == VfsOperationKind.DirectorySync), Is.EqualTo(cycle == 0 ? 1 : 0));
            Assert.That(wal.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FailedDirectorySyncIsRetriedBeforePublishing(bool after)
    {
        var vfs = new MemoryVfs();
        using IVfsFile database = CreateDatabase(vfs);
        using var wal = new WalLog(vfs, database, PageSize, Options);
        byte[] data = WalFormat.EmptyDatabase(PageSize);
        wal.BeginWrite(); WalHeader savepoint = wal.Savepoint;
        vfs.EnqueueFault(new(VfsOperationKind.DirectorySync, After: after));
        Assert.Throws<VfsException>(() => wal.Append(1, data, 1));
        wal.Restore(savepoint);
        vfs.ClearOperations();
        wal.Append(1, data, 1); wal.Publish(1, data, 1); wal.End(false);
        Assert.That(vfs.Operations.Count(x => x.Kind == VfsOperationKind.DirectorySync), Is.EqualTo(1));
        using IVfsFile file = vfs.Open(Path + "-wal");
        Assert.That(WalLog.Scan(file, PageSize, null, out _).Frames, Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RestoringUnchangedWritePositionDoesNotTruncateWal(bool writtenFrame)
    {
        var vfs = new MemoryVfs();
        using IVfsFile database = CreateDatabase(vfs);
        using var wal = new WalLog(vfs, database, PageSize, Options);
        wal.BeginWrite();
        if (writtenFrame) wal.Append(1, WalFormat.EmptyDatabase(PageSize));
        WalHeader savepoint = wal.Savepoint;
        vfs.ClearOperations();
        wal.Restore(savepoint); wal.Restore(savepoint);
        Assert.That(wal.Savepoint, Is.SameAs(savepoint));
        Assert.That(vfs.Operations.Any(x => x.Path == Path + "-wal" && x.Kind is VfsOperationKind.Truncate or VfsOperationKind.Write), Is.False);
        if (!writtenFrame)
        {
            wal.End(true);
            Assert.That(vfs.Operations.Any(x => x.Kind == VfsOperationKind.Truncate), Is.False);
        }
    }

    [TestCase(VfsFaultKind.TornWrite, 0, false)]
    [TestCase(VfsFaultKind.TornWrite, 1, false)]
    [TestCase(VfsFaultKind.Error, 1, true)]
    public void FailedAppendCleansPossibleCommitTailEvenWhenFrameCountDidNotAdvance(VfsFaultKind fault, int skip, bool after)
    {
        var vfs = new MemoryVfs();
        using IVfsFile database = CreateDatabase(vfs);
        using var wal = new WalLog(vfs, database, PageSize, Options);
        byte[] data = WalFormat.EmptyDatabase(PageSize);
        wal.BeginWrite(); wal.Append(1, data, 1); wal.Publish(1, data, 1); wal.End(false);
        wal.BeginWrite(); WalHeader savepoint = wal.Savepoint;
        data[60] = 41;
        vfs.EnqueueFault(new(VfsOperationKind.Write, fault, ByteCount: 7, Skip: skip, After: after, Path: Path + "-wal"));
        Assert.Throws<VfsException>(() => wal.Append(1, data, 1));
        Assert.That(wal.FrameCount, Is.EqualTo(savepoint.Frames), "Failure occurs before the private frame count advances.");
        // A failed truncate must not allow the next restore to take the fast path.
        vfs.EnqueueFault(new(VfsOperationKind.Truncate, Path: Path + "-wal"));
        Assert.Throws<VfsException>(() => wal.Restore(savepoint));
        wal.Restore(savepoint);
        using IVfsFile file = vfs.Open(Path + "-wal");
        Assert.That(file.Length, Is.EqualTo(WalFormat.FrameOffset(savepoint.Frames + 1, PageSize)));
        Assert.That(WalLog.Scan(file, PageSize, null, out _).Frames, Is.EqualTo(savepoint.Frames));
        data[60] = 72;
        wal.Append(1, data, 1); wal.Publish(1, data, 1); wal.End(false);
        wal.BeginRead(); byte[] actual = new byte[PageSize];
        Assert.That(wal.ReadPage(1, actual), Is.True);
        Assert.That(actual, Is.EqualTo(data));
        wal.End(false);
    }

    [Test]
    public void AppendingAndRestoringDoesNotMutateCapturedOrPublishedHeaders()
    {
        var vfs = new MemoryVfs();
        using IVfsFile database = CreateDatabase(vfs);
        using var wal = new WalLog(vfs, database, PageSize, Options);
        byte[] data = WalFormat.EmptyDatabase(PageSize);
        wal.BeginWrite(); WalHeader empty = wal.Savepoint;
        wal.Append(1, data); WalHeader first = wal.Savepoint;
        WalHeader firstCopy = first with { };
        data[60] = 3; wal.Append(1, data);
        Assert.That(empty.Frames, Is.Zero);
        Assert.That(first, Is.EqualTo(firstCopy));
        wal.Restore(first); wal.Append(1, data, 1); wal.Publish(1, data, 1);
        WalHeader published = wal.Snapshot!, publishedCopy = published with { };
        wal.End(false); wal.BeginWrite();
        data[60] = 4; wal.Append(1, data, 1); wal.Publish(1, data, 1);
        Assert.That(first, Is.EqualTo(firstCopy));
        Assert.That(published, Is.EqualTo(publishedCopy));
        Assert.That(wal.Snapshot!.Frames, Is.EqualTo(published.Frames + 1));
        wal.End(false);
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(25)]
    public void RecoveryRetainsLastCommitChecksumsAndIgnoresValidUncommittedTail(int commits)
    {
        var vfs = new MemoryVfs();
        using IVfsFile database = CreateDatabase(vfs);
        using var wal = new WalLog(vfs, database, PageSize, Options);
        byte[] data = WalFormat.EmptyDatabase(PageSize);
        wal.BeginWrite();
        for (int i = 0; i < commits; i++) { data[60] = (byte)i; wal.Append(1, data, 1); }
        WalHeader committed = wal.Savepoint;
        for (int i = 0; i < 3; i++) { data[60] = (byte)(100 + i); wal.Append(1, data); }
        using IVfsFile file = vfs.Open(Path + "-wal");
        WalHeader recovered = WalLog.Scan(file, PageSize, null, out _);
        Assert.That(recovered.Frames, Is.EqualTo(commits));
        Assert.That(recovered.Pages, Is.EqualTo(commits == 0 ? 0 : 1));
        Assert.That(recovered.Checksum1, Is.EqualTo(committed.Checksum1));
        Assert.That(recovered.Checksum2, Is.EqualTo(committed.Checksum2));
        if (commits > 0)
        {
            Assert.That(recovered.Salt1, Is.EqualTo(committed.Salt1));
            Assert.That(recovered.Salt2, Is.EqualTo(committed.Salt2));
        }
    }

    private static IVfsFile CreateDatabase(MemoryVfs vfs)
    {
        IVfsFile file = vfs.Open(Path);
        file.Write(0, WalFormat.EmptyDatabase(PageSize)); file.Sync();
        vfs.SyncDirectory("/wal-performance");
        return file;
    }
}
