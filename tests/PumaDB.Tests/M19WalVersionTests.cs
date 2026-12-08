using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19WalVersionTests
{
    [TestCase(Durability.Normal, VfsOperationKind.Write, false), TestCase(Durability.Normal, VfsOperationKind.Write, true)]
    [TestCase(Durability.Full, VfsOperationKind.Write, false), TestCase(Durability.Full, VfsOperationKind.Write, true)]
    [TestCase(Durability.Normal, VfsOperationKind.Sync, false), TestCase(Durability.Normal, VfsOperationKind.Sync, true)]
    [TestCase(Durability.Full, VfsOperationKind.Sync, false), TestCase(Durability.Full, VfsOperationKind.Sync, true)]
    public void FailedCloseCheckpointPreservesWalButExplicitCheckpointStillReportsError(
        Durability mode, VfsOperationKind operation, bool after)
    {
        var vfs = new MemoryVfs();
        var options = new PagerOptions { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = true };
        var pager = PagePager.Open("/close-fault.db", options, vfs);
        StorageTests.SetVersion(pager, 17); pager.Commit();
        string faultPath = operation == VfsOperationKind.Write ? "/close-fault.db" : "/close-fault.db-wal";
        vfs.EnqueueFault(new(operation, Path: faultPath, After: after));
        Assert.Throws<VfsException>(() => pager.Checkpoint(CheckpointMode.Truncate));
        vfs.EnqueueFault(new(operation, Path: faultPath, After: after));
        Assert.DoesNotThrow(pager.Dispose);
        Assert.That(vfs.Exists("/close-fault.db-wal"), Is.True);
        vfs.ClearFaults();
        using var reopened = PagePager.Open("/close-fault.db", options, vfs);
        Assert.That(StorageTests.Version(reopened), Is.EqualTo(17));
    }

    [TestCase(false), TestCase(true)]
    public void FutureFormatIsRejectedAndClosePreservesCommittedWal(bool indexVersion)
    {
        var vfs = new MemoryVfs();
        var options = new PagerOptions { AutoCheckpointPages = 0, CheckpointOnClose = true };
        var pager = PagePager.Open("/future.db", options, vfs);
        StorageTests.SetVersion(pager, 17); pager.Commit();
        byte[] originalWal;
        using (var wal = vfs.Open("/future.db-wal"))
        {
            originalWal = new byte[checked((int)wal.Length)];
            Assert.That(wal.Read(0, originalWal), Is.EqualTo(originalWal.Length));
            if (!indexVersion)
            {
                byte[] header = originalWal[..32];
                WalFormat.PutBig(header, 4, WalFormat.Version + 1);
                var sum = WalFormat.Checksum(header.AsSpan(0, 24), false);
                WalFormat.PutBig(header, 24, sum.Item1); WalFormat.PutBig(header, 28, sum.Item2);
                wal.Write(0, header);
            }
        }
        using (var shm = vfs.Open("/future.db-shm"))
        {
            byte[] header = new byte[48];
            if (indexVersion)
            {
                Assert.That(shm.Read(0, header), Is.EqualTo(header.Length));
                WalFormat.PutLittle(header, 0, WalFormat.Version + 1);
                var sum = WalFormat.Checksum(header.AsSpan(0, 40), false);
                WalFormat.PutLittle(header, 40, sum.Item1); WalFormat.PutLittle(header, 44, sum.Item2);
            }
            // A bad WAL version requires recovery; invalidate both index
            // copies so no previously validated snapshot can hide that header.
            shm.Write(0, header); shm.Write(48, header);
        }
        try
        {
            var error = Assert.Throws<EngineException>(() => pager.BeginRead());
            Assert.Multiple(() =>
            {
                Assert.That(error!.Code, Is.EqualTo(ResultCode.CannotOpen));
                Assert.That(error.Message, Is.EqualTo("unable to open database file"));
                Assert.DoesNotThrow(pager.Dispose);
            });
            Assert.That(vfs.Exists("/future.db-wal"), Is.True);
            using (var wal = vfs.Open("/future.db-wal"))
            {
                Assert.That(wal.Length, Is.EqualTo(originalWal.Length));
                byte[] retained = new byte[originalWal.Length];
                wal.Read(0, retained);
                Assert.That(retained.AsSpan(32).SequenceEqual(originalWal.AsSpan(32)), Is.True);
                // Restore only the deliberate version change. Recovery must
                // still find the exact committed frame left by failed close.
                wal.Write(0, originalWal.AsSpan(0, 32));
            }
            using var reopened = PagePager.Open("/future.db", options, vfs);
            Assert.That(StorageTests.Version(reopened), Is.EqualTo(17));
        }
        finally { try { pager.Dispose(); } catch (EngineException) { } }
    }
}
