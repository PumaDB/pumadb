using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19CheckpointTests
{
    [TestCase(false), TestCase(true)]
    public void HeldWriterCheckpointReturnsCanonicalDiagnosticAndRetainsTransaction(bool sql)
    {
        using var db = Database.Open("/locked", Options(new MemoryVfs()));
        db.Execute("CREATE TABLE t(v); BEGIN; INSERT INTO t VALUES(7)");
        var result = sql ? db.TryExecute("PRAGMA wal_checkpoint") : db.TryCheckpoint().Code;
        Assert.That(result, Is.EqualTo(ResultCode.Locked));
        Assert.That(db.LastError?.Message, Is.EqualTo("database table is locked"));
        Assert.That(db.AutoCommit, Is.False);
        db.Execute("COMMIT");
        Assert.That(db.TryCheckpoint().Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(db.LastError, Is.Null);
        Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(7));
    }

    [TestCase(false), TestCase(true)]
    public void InterruptedCheckpointDoesNotPublishBackfillAndCanBeRetried(bool sql)
    {
        Database? connection = null;
        int remaining = 0;
        using var db = Database.Open("/interrupt.db", new()
        {
            Vfs = new MemoryVfs(), Storage = new()
            {
                PageSize = 512, AutoCheckpointPages = 0, CheckpointOnClose = false,
                Observer = point =>
                {
                    if (point == "checkpoint-page-written" && remaining > 0 && --remaining == 0)
                        connection!.Interrupt();
                }
            }
        });
        connection = db;
        db.Execute("CREATE TABLE t(v); WITH RECURSIVE s(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<100) INSERT INTO t SELECT zeroblob(1000) FROM s");
        uint frames = db.Checkpoint(CheckpointMode.Noop).LogFrames;
        foreach (int delay in new[] { 5, 10, 15, 20 })
        {
            remaining = delay;
            var result = sql ? db.TryExecute("PRAGMA wal_checkpoint(TRUNCATE)") : db.TryCheckpoint(CheckpointMode.Truncate).Code;
            Assert.That(result, Is.EqualTo(ResultCode.Interrupt));
            Assert.That(remaining, Is.Zero);
            if (!sql) Assert.That(db.IsInterrupted, Is.False, "An idle API call clears interruption on return");
            Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(100));
            Assert.That(db.Checkpoint(CheckpointMode.Noop), Is.EqualTo(new CheckpointResult(ResultCode.Ok, frames, 0)));
        }
        Assert.That(db.Checkpoint(CheckpointMode.Truncate), Is.EqualTo(new CheckpointResult(ResultCode.Ok, 0, 0)));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void NestedCheckpointReleasesIdleMainReadButInterruptsActiveTempCursor()
    {
        Database? connection = null;
        bool interrupt = false;
        using var db = Database.Open("/nested.db", new()
        {
            Vfs = new MemoryVfs(), Storage = new()
            {
                AutoCheckpointPages = 0, CheckpointOnClose = false,
                Observer = point => { if (interrupt && point == "checkpoint-page-written") connection!.Interrupt(); }
            }
        });
        connection = db;
        db.Execute("CREATE TABLE t(v); INSERT INTO t VALUES(zeroblob(20000)); CREATE TEMP TABLE z(v); INSERT INTO z VALUES(1),(2),(3)");
        using var cursor = db.Prepare("SELECT * FROM z").Statement!;
        Assert.That(cursor.Step(), Is.EqualTo(ResultCode.Row));
        interrupt = true;
        Assert.That(db.TryCheckpoint(CheckpointMode.Truncate, "main").Code, Is.EqualTo(ResultCode.Interrupt));
        Assert.That(db.IsInterrupted, Is.True);
        Assert.That(cursor.Step(), Is.EqualTo(ResultCode.Interrupt));
        interrupt = false;
        Assert.That(db.Query("SELECT count(*) FROM z")[0][0].Integer, Is.EqualTo(3));
        Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
    }

    [Test]
    public void CloseInterruptedDuringBackfillRetainsARecoverableWal()
    {
        var vfs = new MemoryVfs();
        Database? connection = null;
        bool interrupt = false;
        var db = Database.Open("/close-interrupt.db", new()
        {
            Vfs = vfs, Storage = new()
            {
                AutoCheckpointPages = 0,
                Observer = point => { if (interrupt && point == "checkpoint-page-written") connection!.Interrupt(); }
            }
        });
        connection = db;
        db.Execute("CREATE TABLE t(v); INSERT INTO t VALUES(zeroblob(20000))");
        interrupt = true;
        Assert.That(db.TryClose(), Is.EqualTo(ResultCode.Ok));
        Assert.That(vfs.Exists("/close-interrupt.db-wal"), Is.True);
        using (var reopened = Database.Open("/close-interrupt.db", new() { Vfs = vfs }))
        {
            Assert.That(reopened.Query("SELECT length(v) FROM t")[0][0].Integer, Is.EqualTo(20000));
            Assert.That(reopened.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        Assert.That(vfs.Exists("/close-interrupt.db-wal"), Is.False);
    }

    [TestCase(false), TestCase(true)]
    public void UnnamedCheckpointProcessesEverySchemaAndReportsMainFrames(bool sql)
    {
        using var db = Database.Open("/main", Options(new MemoryVfs()));
        db.Execute("ATTACH '/aux' AS aux;CREATE TABLE main.t(v);CREATE TABLE aux.t(v);INSERT INTO aux.t VALUES(1),(2)");
        var main = db.Checkpoint(CheckpointMode.Noop, "main");
        var aux = db.Checkpoint(CheckpointMode.Noop, "aux");
        Assert.That(main.LogFrames, Is.Positive);
        Assert.That(aux.LogFrames, Is.Positive);
        Assert.That(aux.CheckpointedFrames, Is.Zero);
        if (sql)
        {
            var result = db.Query("PRAGMA wal_checkpoint")[0];
            Assert.That(result.Select(x => x.Integer), Is.EqualTo(new long[] { 0, main.LogFrames, main.LogFrames }));
        }
        else
        {
            var result = db.Checkpoint();
            Assert.That(result, Is.EqualTo(new CheckpointResult(ResultCode.Ok, main.LogFrames, main.LogFrames)));
        }
        Assert.That(db.Checkpoint(CheckpointMode.Noop, "aux").CheckpointedFrames, Is.EqualTo(aux.LogFrames));
    }

    [Test]
    public void BusyMainDoesNotPreventCheckpointingAttachedSchemasAndSetsLastError()
    {
        var options = Options(new MemoryVfs());
        using var db = Database.Open("/main", options);
        db.Execute("ATTACH '/aux' AS aux;CREATE TABLE main.t(v);CREATE TABLE aux.t(v)");
        using var peer = Database.Open("/main", options);
        peer.Execute("BEGIN IMMEDIATE;INSERT INTO t VALUES(1)");
        var main = db.Checkpoint(CheckpointMode.Noop, "main");
        var aux = db.Checkpoint(CheckpointMode.Noop, "aux");
        var result = db.TryCheckpoint(CheckpointMode.Full);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(result.LogFrames, Is.EqualTo(main.LogFrames));
        Assert.That(db.LastError?.Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(db.Checkpoint(CheckpointMode.Noop, "aux").CheckpointedFrames, Is.EqualTo(aux.LogFrames));
        peer.Execute("ROLLBACK");
        Assert.That(db.TryCheckpoint().Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(db.LastError, Is.Null);
    }

    [Test]
    public void SuccessfulCheckpointClearsAnEarlierApiError()
    {
        using var db = Database.Open("/main", Options(new MemoryVfs()));
        db.Execute("CREATE TABLE t(v)");
        Assert.That(db.TryCheckpoint(schema: "missing").Code, Is.EqualTo(ResultCode.Error));
        Assert.That(db.LastError, Is.Not.Null);
        Assert.That(db.TryCheckpoint(schema: "main").Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(db.LastError, Is.Null);
    }

    [TestCase(CheckpointMode.Restart), TestCase(CheckpointMode.Truncate)]
    public void BusyAttemptsIncreaseAcrossWriterReaderAndRestartLocks(CheckpointMode mode)
    {
        var options = Options(new MemoryVfs());
        using var db = Database.Open("/main", options);
        db.Execute("CREATE TABLE t(v);INSERT INTO t VALUES(1)");
        using var writer = Database.Open("/main", options);
        using var oldReader = Database.Open("/main", options);
        writer.Execute("BEGIN IMMEDIATE;INSERT INTO t VALUES(2)");
        oldReader.Execute("BEGIN;SELECT * FROM t");
        var attempts = new List<int>();
        bool writerReleased = false;
        db.SetBusyHandler(attempt =>
        {
            attempts.Add(attempt);
            if (attempts.Count > 8) return false;
            if (attempt == 1 && !writerReleased)
            {
                writer.Execute("COMMIT;BEGIN;SELECT * FROM t");
                writerReleased = true;
            }
            if (attempt == 2) oldReader.Execute("COMMIT");
            if (attempt == 3) writer.Execute("COMMIT");
            return true;
        });
        Assert.That(db.Checkpoint(mode).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(attempts, Is.EqualTo(new[] { 0, 1, 2, 3 }));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
    }

    private static DatabaseOptions Options(MemoryVfs vfs) => new()
    {
        Vfs = vfs, Storage = new() { Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false }
    };
}
