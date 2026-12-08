using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19BackupErrorTests
{
    [TestCase(Durability.Normal, 512), TestCase(Durability.Full, 512)]
    [TestCase(Durability.Normal, 1024), TestCase(Durability.Full, 1024)]
    [TestCase(Durability.Normal, 4096), TestCase(Durability.Full, 4096)]
    public void IncrementalBackupSkipsTheReservedLockPage(Durability durability, int destinationSize)
    {
        var vfs = new MemoryVfs();
        var options = new DatabaseOptions { Vfs = vfs,
            Storage = new() { Durability = durability, PageSize = 1024, TestPendingByte = 65536 } };
        using var source = Database.Open("backup-reserved-source.db", options);
        using var destination = Database.Open("backup-reserved-destination.db",
            options with { Storage = options.Storage with { PageSize = destinationSize } });
        source.Execute("""
            CREATE TABLE t(a,b);
            WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<64)
            INSERT INTO t SELECT x,zeroblob(999) FROM c;
            CREATE INDEX i ON t(b);
            """);
        using var backup = source.BeginBackup(destination);
        Assert.That(backup.PageCount, Is.GreaterThan(65));
        Assert.That(backup.TryStep(64), Is.EqualTo(ResultCode.Ok));
        uint remaining = backup.RemainingPages;
        Assert.That(backup.TryStep(1), Is.EqualTo(ResultCode.Ok));
        Assert.That(backup.RemainingPages, Is.EqualTo(remaining - 1));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Done));
        Assert.That(backup.Finish(), Is.EqualTo(ResultCode.Ok));
        Assert.That(destination.Query("SELECT count(*),sum(a),sum(length(b)) FROM t")[0]
            .Select(value => value.Integer), Is.EqualTo(new long[] { 64, 2080, 63936 }));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void FailedStepPreservesDestinationErrorUntilFinish(Durability durability)
    {
        var vfs = new MemoryVfs();
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { Durability = durability, PageSize = 1024 } };
        string sourcePath = Path.GetFullPath("backup-source.db");
        string destinationPath = Path.GetFullPath("backup-destination.db");
        using var source = Database.Open(sourcePath, options);
        using var destination = Database.Open(destinationPath, options);
        source.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(zeroblob(8000))");
        destination.Execute("CREATE TABLE old(x); INSERT INTO old VALUES(42)");
        using var backup = source.BeginBackup(destination);
        Assert.That(destination.LastError, Is.Null);
        vfs.EnqueueFault(new(VfsOperationKind.Write, Path: destinationPath + "-wal"));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.IoError));
        Assert.That(vfs.PendingFaultCount, Is.Zero);
        // backup.c keeps the error on the backup handle, including repeated
        // calls to step. Only finish publishes it to the destination handle.
        Assert.That(destination.LastError, Is.Null);
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.IoError));
        Assert.That(backup.Finish(), Is.EqualTo(ResultCode.IoError));
        Assert.That(destination.LastError?.Code, Is.EqualTo(ResultCode.IoError));
        Assert.That(destination.LastError?.Message, Is.EqualTo("disk I/O error"));
        Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Misuse));
        Assert.That(destination.Query("SELECT x FROM old")[0][0].Integer, Is.EqualTo(42));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }
}
