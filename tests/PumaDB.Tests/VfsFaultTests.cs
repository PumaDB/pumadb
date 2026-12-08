using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture]
public sealed class VfsFaultTests
{
    private const string FilePath = "/vfs-test/db";

    [Test]
    public void CrashDistinguishesWrittenSynchronizedAndDirectorySynchronizedData()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open(FilePath);
        file.Write(0, [1, 2]);
        file.Sync();
        vfs.Crash();
        Assert.That(vfs.Exists(FilePath), Is.False, "File sync alone does not persist a newly created directory entry.");
        using IVfsFile second = vfs.Open(FilePath);
        second.Write(0, [3, 4]);
        vfs.SyncDirectory("/vfs-test");
        second.Sync();
        second.Write(0, [9, 9, 9]);
        vfs.Crash();
        using IVfsFile recovered = vfs.Open(FilePath, create: false);
        Assert.That(Read(recovered), Is.EqualTo(new byte[] { 3, 4 }));
        Assert.Throws<VfsException>(() => _ = second.Length);
    }

    [Test]
    public void DirectorySyncPersistsDeleteWhileUnsyncedDeleteRollsBack()
    {
        MemoryVfs vfs = Seed();
        vfs.Delete(FilePath);
        vfs.Crash();
        Assert.That(vfs.Exists(FilePath), Is.True);
        vfs.Delete(FilePath);
        vfs.SyncDirectory("/vfs-test");
        vfs.Crash();
        Assert.That(vfs.Exists(FilePath), Is.False);
    }

    [Test]
    public void FailedSyncBeforeAndAfterPersistenceHaveDifferentOutcomes()
    {
        foreach (bool after in new[] { false, true })
        {
            MemoryVfs vfs = Seed();
            using IVfsFile file = vfs.Open(FilePath);
            file.Write(0, [8, 8, 8, 8]);
            vfs.EnqueueFault(new VfsFault(VfsOperationKind.Sync, After: after));
            Assert.Throws<VfsException>(() => file.Sync());
            vfs.Crash();
            using IVfsFile recovered = vfs.Open(FilePath);
            Assert.That(Read(recovered), Is.EqualTo(after ? new byte[] { 8, 8, 8, 8 } : new byte[] { 1, 2, 3, 4 }));
        }
    }

    [Test]
    public void TornWriteIsVisibleButOnlyItsPersistedPrefixSurvives()
    {
        MemoryVfs vfs = Seed();
        using IVfsFile file = vfs.Open(FilePath);
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Write, VfsFaultKind.TornWrite, ByteCount: 2, ResultCode: 13));
        Assert.That(Assert.Throws<VfsException>(() => file.Write(0, [9, 9, 9, 9]))!.ResultCode, Is.EqualTo(13));
        Assert.That(Read(file), Is.EqualTo(new byte[] { 9, 9, 3, 4 }));
        vfs.PersistPendingWrites();
        vfs.Crash();
        using IVfsFile recovered = vfs.Open(FilePath);
        Assert.That(Read(recovered), Is.EqualTo(new byte[] { 9, 9, 3, 4 }));
    }

    [Test]
    public void ReorderedPersistenceCanExposeLaterUnsyncedWrites()
    {
        MemoryVfs vfs = Seed();
        using IVfsFile file = vfs.Open(FilePath);
        file.Write(0, [8, 8]);
        file.Write(2, [9, 9]);
        vfs.PersistPendingWrites(count: 1, reverse: true);
        vfs.Crash();
        using IVfsFile recovered = vfs.Open(FilePath);
        Assert.That(Read(recovered), Is.EqualTo(new byte[] { 1, 2, 9, 9 }));
    }

    [Test]
    public void DroppedDeferredShortAndTornSyncFaultsAreDeterministic()
    {
        MemoryVfs vfs = Seed();
        using IVfsFile file = vfs.Open(FilePath);
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Write, VfsFaultKind.DropWrite));
        file.Write(0, [0, 0, 0, 0]);
        Assert.That(Read(file), Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Write, VfsFaultKind.DeferWrite));
        file.Write(0, [8, 8]);
        Assert.That(Read(file), Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
        vfs.FlushDeferredWrites(reverse: true);
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Read, VfsFaultKind.ShortRead, ByteCount: 1));
        byte[] bytes = new byte[4];
        Assert.That(file.Read(0, bytes), Is.EqualTo(1));
        Assert.That(bytes, Is.EqualTo(new byte[] { 8, 0, 0, 0 }));
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Sync, VfsFaultKind.TornSync, ByteCount: 1));
        Assert.Throws<VfsException>(() => file.Sync());
        vfs.Crash();
        using IVfsFile recovered = vfs.Open(FilePath);
        Assert.That(Read(recovered), Is.EqualTo(new byte[] { 8, 2, 3, 4 }));
    }

    [Test]
    public void FaultScheduleCanTargetPathAndNthOperation()
    {
        MemoryVfs vfs = Seed();
        using IVfsFile file = vfs.Open(FilePath);
        using IVfsFile other = vfs.Open("/vfs-test/other");
        vfs.EnqueueFault(new VfsFault(VfsOperationKind.Write, Skip: 1, ResultCode: 13, Path: FilePath));
        other.Write(0, [1]);
        file.Write(0, [2]);
        Assert.That(Assert.Throws<VfsException>(() => file.Write(0, [3]))!.ResultCode, Is.EqualTo(13));
        Assert.That(vfs.Operations.Count(operation => operation.Kind == VfsOperationKind.Write), Is.EqualTo(4));
    }

    [Test]
    public void CrashInvalidatesMappingsAndDropsLocks()
    {
        MemoryVfs vfs = Seed();
        using IVfsFile file = vfs.Open(FilePath);
        using IVfsMapping mapping = file.Map(0, 4, writable: true);
        Assert.That(file.TryLock(0, 1, exclusive: true), Is.True);
        mapping.Bytes[0] = 99;
        file.Sync();
        vfs.Crash();
        Assert.Throws<VfsException>(() => _ = mapping.Bytes.Length);
        using IVfsFile recovered = vfs.Open(FilePath);
        Assert.That(recovered.TryLock(0, 1, exclusive: true), Is.True);
        Assert.That(Read(recovered)[0], Is.EqualTo(99));
    }

    [Test]
    public void StorageBudgetAndSeedAreStable()
    {
        var a = new MemoryVfs(seed: 42, maximumFileBytes: 8);
        var b = new MemoryVfs(seed: 42);
        byte[] x = new byte[64], y = new byte[64];
        a.FillRandom(x);
        b.FillRandom(y);
        Assert.That(x, Is.EqualTo(y));
        using IVfsFile file = a.Open(FilePath);
        Assert.That(Assert.Throws<VfsException>(() => file.Write(8, [1]))!.ResultCode, Is.EqualTo(13));
    }

    private static MemoryVfs Seed()
    {
        var vfs = new MemoryVfs();
        using IVfsFile file = vfs.Open(FilePath);
        file.Write(0, [1, 2, 3, 4]);
        file.Sync();
        vfs.SyncDirectory("/vfs-test");
        return vfs;
    }

    private static byte[] Read(IVfsFile file) { byte[] result = new byte[file.Length]; file.Read(0, result); return result; }
}
