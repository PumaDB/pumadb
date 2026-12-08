using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19WalOpenBusyTests
{
    [TestCase(0), TestCase(1000)]
    public void AttachHonorsTheConfiguredTimeoutDuringEagerRecovery(int timeout)
    {
        var vfs = new MemoryVfs();
        const string path = "/attach-recovery.db";
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { CheckpointOnClose = false } };
        using (var seed = Database.Open(path, options)) seed.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
        using var recovery = vfs.Open(path + "-shm");
        recovery.Truncate(0);
        Assert.That(recovery.TryLock(128, 1, false), Is.True);
        Assert.That(recovery.TryLock(120, 1, true), Is.True);
        using var db = Database.Open("/attach-main.db", options);
        db.SetBusyTimeout(timeout);
        using var release = new ManualResetEventSlim();
        var worker = Task.Factory.StartNew(() =>
        {
            release.Wait();
            Thread.Sleep(50);
            recovery.Unlock(120, 1);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            release.Set();
            Assert.That(db.TryExecute($"ATTACH '{path}' AS aux"),
                Is.EqualTo(timeout == 0 ? ResultCode.BusyRecovery : ResultCode.Ok));
        }
        finally { release.Set(); worker.GetAwaiter().GetResult(); }
        if (timeout == 0) db.Execute($"ATTACH '{path}' AS aux");
        Assert.That(db.Query("SELECT x FROM aux.t")[0][0].Integer, Is.EqualTo(42));
    }

    [TestCase(false), TestCase(true)]
    public void OpenRetriesRecoveryContentionWithoutResettingAnotherOwnersIndex(bool decline)
    {
        var vfs = new MemoryVfs();
        const string path = "/recovery-busy.db";
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { CheckpointOnClose = false } };
        using (var seed = Database.Open(path, options)) seed.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
        using var recovery = vfs.Open(path + "-shm");
        recovery.Truncate(0);
        Assert.That(recovery.TryLock(128, 1, false), Is.True);
        Assert.That(recovery.TryLock(120, 1, true), Is.True);
        var attempts = new List<int>();
        var opened = Database.TryOpen(path, options with { Storage = options.Storage with { BusyHandler = attempt =>
        {
            attempts.Add(attempt);
            if (decline) return false;
            if (attempt == 2) recovery.Unlock(120, 1);
            return true;
        } } });
        using var db = opened.Database;
        Assert.That(attempts, Is.EqualTo(decline ? new[] { 0 } : new[] { 0, 1, 2 }));
        Assert.That(opened.Code, Is.EqualTo(decline ? ResultCode.BusyRecovery : ResultCode.Ok));
        if (decline)
        {
            Assert.That(opened.Error?.Message, Is.EqualTo("database is locked"));
            using var observer = vfs.Open(path + "-shm");
            Assert.That(observer.QueryLock(120, 1), Is.EqualTo(VfsLockKind.Exclusive));
            recovery.Unlock(120, 1);
            using var retry = Database.Open(path, options);
            Assert.That(retry.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
        }
        else Assert.That(db!.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
    }

    [TestCase(false), TestCase(true)]
    public void OpenRetriesDatabaseSharedLockWhileLastConnectionCloses(bool decline)
    {
        var vfs = new MemoryVfs();
        const string path = "/close-busy.db";
        var options = new DatabaseOptions { Vfs = vfs };
        using (var seed = Database.Open(path, options)) seed.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
        using var closing = vfs.Open(path);
        const long pendingByte = 0x40000000;
        Assert.That(closing.TryLock(pendingByte, 1, true), Is.True);
        var attempts = new List<int>();
        var opened = Database.TryOpen(path, options with { Storage = options.Storage with { BusyHandler = attempt =>
        {
            attempts.Add(attempt);
            if (decline) return false;
            if (attempt == 2) closing.Unlock(pendingByte, 1);
            return true;
        } } });
        using var db = opened.Database;
        Assert.That(attempts, Is.EqualTo(decline ? new[] { 0 } : new[] { 0, 1, 2 }));
        Assert.That(opened.Code, Is.EqualTo(decline ? ResultCode.Busy : ResultCode.Ok));
        if (decline) closing.Unlock(pendingByte, 1);
        else Assert.That(db!.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
    }

    [TestCase(false), TestCase(true)]
    public void OpenHonorsBusyHandlerWhileAnotherOwnerInitializesSharedMemory(bool decline)
    {
        var vfs = new MemoryVfs();
        const string path = "/open-busy.db";
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { Durability = Durability.Normal, CheckpointOnClose = false } };
        using (var seed = Database.Open(path, options)) seed.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
        using var initializer = vfs.Open(path + "-shm");
        Assert.That(initializer.TryLock(128, 1, true), Is.True);
        var attempts = new List<int>();
        var opened = Database.TryOpen(path, options with { Storage = options.Storage with { BusyHandler = attempt =>
        {
            attempts.Add(attempt);
            if (decline) return false;
            if (attempt == 2) initializer.Unlock(128, 1);
            return true;
        } } });
        using var db = opened.Database;
        Assert.That(attempts, Is.EqualTo(decline ? new[] { 0 } : new[] { 0, 1, 2 }));
        if (decline)
        {
            Assert.That(opened.Code, Is.EqualTo(ResultCode.Busy));
            using var observer = vfs.Open(path + "-shm");
            Assert.That(observer.QueryLock(128, 1), Is.EqualTo(VfsLockKind.Exclusive));
            initializer.Unlock(128, 1);
            using var retry = Database.Open(path, options);
            Assert.That(retry.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
        }
        else
        {
            Assert.That(opened.Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(db!.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
        }
    }
}
