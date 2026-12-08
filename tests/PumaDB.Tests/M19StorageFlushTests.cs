using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19StorageFlushTests
{
    [TestCase(false), TestCase(true)]
    public void FailedTailCleanupStaysPendingUntilRetryOrFullRollback(bool rollback)
    {
        const string path = "/flush-cleanup.db";
        var vfs = new MemoryVfs();
        using var db = Database.Open(path, new()
        {
            Vfs = vfs,
            Storage = new() { PageSize = 512, Durability = Durability.Full, AutoCheckpointPages = 0, CheckpointOnClose = false }
        });
        db.Execute("CREATE TABLE t(b); INSERT INTO t VALUES(zeroblob(4000)); BEGIN; UPDATE t SET b=zeroblob(6000)");
        vfs.EnqueueFault(new(VfsOperationKind.Write, Skip: 2, Path: path + "-wal"));
        Assert.That(db.FlushCache(), Is.EqualTo(ResultCode.IoError));
        vfs.EnqueueFault(new(VfsOperationKind.Truncate, Path: path + "-wal"));
        Assert.That(Assert.Throws<EngineException>(() => db.Query("SELECT length(b) FROM t"))!.Code,
            Is.EqualTo(ResultCode.IoError));
        using (var reader = Database.Open(path, new() { Vfs = vfs }))
            Assert.That(reader.Query("SELECT length(b) FROM t")[0][0].Integer, Is.EqualTo(4000));
        vfs.ClearFaults();
        db.Execute(rollback ? "ROLLBACK" : "COMMIT");
        Assert.That(db.AutoCommit, Is.True);
        Assert.That(db.Query("SELECT length(b) FROM t")[0][0].Integer, Is.EqualTo(rollback ? 4000 : 6000));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(Durability.Normal, ResultCode.IoError, 0)]
    [TestCase(Durability.Full, ResultCode.IoError, 2)]
    [TestCase(Durability.Normal, ResultCode.NoMemory, 1)]
    [TestCase(Durability.Full, ResultCode.Full, 3)]
    public void FailedUncommittedFlushCanRecoverItsPrivatePagesAfterFaultClears(Durability mode, ResultCode code, int position)
    {
        const string path = "/flush-recovery.db";
        var vfs = new MemoryVfs();
        using var db = Database.Open(path, new()
        {
            Vfs = vfs,
            Storage = new() { PageSize = 512, Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false }
        });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(4000)); BEGIN; UPDATE t SET b=zeroblob(6000)");
        vfs.EnqueueFault(new(VfsOperationKind.Write, ResultCode: (int)code, Skip: position, Path: path + "-wal"));
        Assert.That(db.FlushCache(), Is.EqualTo(code));
        Assert.That(db.AutoCommit, Is.False, "An explicit flush does not end the SQL transaction");
        vfs.ClearFaults();
        // Flush writes only uncommitted WAL frames. The private page versions
        // remain authoritative; restoring the partial tail must permit retry.
        Assert.That(db.Query("SELECT length(b) FROM t")[0][0].Integer, Is.EqualTo(6000));
        Assert.That(db.FlushCache(), Is.EqualTo(ResultCode.Ok));
        db.Execute("COMMIT");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        using var reopened = Database.Open(path, new() { Vfs = vfs });
        Assert.That(reopened.Query("SELECT length(b) FROM t")[0][0].Integer, Is.EqualTo(6000));
    }
}
