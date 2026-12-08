using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19CommitFailureTests
{
    [TestCase(Durability.Normal, ResultCode.Full, "COMMIT")]
    [TestCase(Durability.Full, ResultCode.IoError, "COMMIT")]
    [TestCase(Durability.Normal, ResultCode.NoMemory, "RELEASE outermost")]
    [TestCase(Durability.Full, ResultCode.Full, "RELEASE outermost")]
    public void FailedExplicitCommitRestoresAutocommitAndThePreviousImage(Durability mode, ResultCode code, string commit)
    {
        const string path = "/commit-failure.db";
        var vfs = new MemoryVfs();
        using var db = Database.Open(path, new() { Vfs = vfs, Storage = new()
        {
            PageSize = 512, Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false
        } });
        db.Execute("CREATE TABLE t(id PRIMARY KEY,b); INSERT INTO t VALUES(1,zeroblob(4000))");
        db.Execute(commit == "COMMIT" ? "BEGIN" : "SAVEPOINT outermost");
        db.Execute("UPDATE t SET b=zeroblob(6000); SAVEPOINT inner; DELETE FROM t; ROLLBACK TO inner");
        vfs.EnqueueFault(new(VfsOperationKind.Write, ResultCode: (int)code, Path: path + "-wal"));
        Assert.That(db.TryExecute(commit), Is.EqualTo(code));
        vfs.ClearFaults();
        Assert.That(db.AutoCommit, Is.True);
        Assert.That(db.Query("SELECT length(b) FROM t")[0][0].Integer, Is.EqualTo(4000));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        db.Execute("INSERT INTO t VALUES(2,zeroblob(2000))");
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
    }
}
