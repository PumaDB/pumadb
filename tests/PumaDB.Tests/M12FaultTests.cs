using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Fault"), Category("M12")]
public sealed class M12FaultTests
{
    private static DatabaseOptions Options(MemoryVfs fs, Durability mode) => new()
    {
        Vfs = fs, QueryMemoryBytes = 1024,
        Storage = new() { PageSize = 512, CachePages = 2, UndoMemoryBytes = 512,
            Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false }
    };

    private static (MemoryVfs Fs, Database Db) Setup(Durability mode, bool attached)
    {
        var fs = new MemoryVfs(seed: 12012);
        var db = Database.Open("/m12.db", Options(fs, mode));
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,g INT,v TEXT); CREATE INDEX ti ON t(g); BEGIN");
        for (int i = 1; i <= 24; i++) db.Execute($"INSERT INTO t VALUES({i},0,'{new string((char)('a' + i % 26), 160)}')");
        db.Execute("COMMIT");
        if (attached) db.Execute("ATTACH '/aux.db' AS aux; CREATE TABLE aux.t(id INTEGER PRIMARY KEY,g INT); CREATE INDEX aux.ti ON t(g); INSERT INTO aux.t VALUES(1,0),(2,0)");
        Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        fs.ClearOperations();
        return (fs, db);
    }

    private static void Work(Database db, string workload)
    {
        switch (workload)
        {
            case "commit": db.Execute("BEGIN; UPDATE t SET g=1,v='changed'; COMMIT"); break;
            case "attached": db.Execute("BEGIN; UPDATE main.t SET g=1,v='changed'; UPDATE aux.t SET g=1; COMMIT"); break;
            case "vacuum": db.Execute("VACUUM"); break;
            case "spill": Assert.That(db.Query("SELECT v||id FROM t ORDER BY v||id DESC").Count, Is.EqualTo(24)); break;
            default: throw new ArgumentOutOfRangeException(nameof(workload));
        }
    }

    private static IEnumerable<TestCaseData> Failures()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var workload in new[] { "commit", "attached", "vacuum", "spill" })
        foreach (string fault in new[] { "disk-full", "torn-write", "sync" })
            // Temporary query files are deliberately not synchronized.
            if (workload != "spill" || fault != "sync") yield return new(mode, workload, fault);
    }

    [TestCaseSource(nameof(Failures))]
    public void FailureAtEveryObservedBoundaryLeavesRecoverableDatabasesAndReleasesLocks(Durability mode, string workload, string fault)
    {
        var (traceFs, traceDb) = Setup(mode, workload == "attached");
        VfsOperationKind kind = fault == "sync" ? VfsOperationKind.Sync : VfsOperationKind.Write;
        VfsOperation[] trace;
        using (traceDb)
        {
            Work(traceDb, workload);
            if (workload != "spill") traceDb.Checkpoint(CheckpointMode.Truncate);
            trace = traceFs.Operations.Where(o => o.Kind == kind).ToArray();
        }
        Assert.That(trace, Is.Not.Empty, $"No {kind} was exercised for {workload}");
        for (int index = 0; index < trace.Length; index++)
        {
            var (fs, db) = Setup(mode, workload == "attached");
            fs.EnqueueFault(new(kind, fault == "torn-write" ? VfsFaultKind.TornWrite : VfsFaultKind.Error,
                ByteCount: trace[index].Length / 2, ResultCode: fault == "disk-full" ? 13 : 10, Skip: index));
            bool injected = false;
            try
            {
                Work(db, workload);
                if (workload != "spill") db.Checkpoint(CheckpointMode.Truncate);
            }
            catch (Exception e) when (e is EngineException or VfsException) { injected = true; }
            Assert.That(injected, Is.True, $"Missing {mode}/{workload}/{fault} boundary {index}");
            fs.ClearFaults();
            // Persist even the partial failed write, then lose all other volatile
            // state. A durable WAL must repair torn checkpoint database pages.
            fs.PersistPendingWrites(); fs.Crash();
            try { db.Dispose(); } catch (IOException) { }
            using var recovered = Database.Open("/m12.db", Options(fs, mode));
            Verify(recovered, 24);
            if (workload is "vacuum" or "spill") Assert.That(recovered.Query("SELECT max(g) FROM t")[0][0].Integer, Is.Zero);
            // WAL transactions across attachments are individually atomic, not
            // an atomic group (SQLite lang_attach / vdbe.c multi-file commit).
            if (workload == "attached")
            {
                using var aux = Database.Open("/aux.db", Options(fs, mode));
                Verify(aux, 2);
                aux.Execute("BEGIN IMMEDIATE; ROLLBACK");
            }
            recovered.Execute("BEGIN IMMEDIATE; ROLLBACK");
            Assert.That(recovered.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
        TestContext.WriteLine($"{mode}/{workload}/{fault}: {trace.Length} injected histories; seed=12012.");
    }

    private static void Verify(Database db, int rows)
    {
        var values = db.Query("SELECT min(g),max(g),count(*) FROM t")[0];
        Assert.That(values[0].Integer, Is.EqualTo(values[1].Integer), "Torn logical transaction");
        Assert.That(values[0].Integer, Is.InRange(0, 1));
        Assert.That(values[2].Integer, Is.EqualTo(rows));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, false), TestCase(Durability.Full, true)]
    public void LostAndReorderedUnsynchronizedWalWritesKeepAnAtomicPrefix(Durability mode, bool reverse)
    {
        var (traceFs, traceDb) = Setup(mode, false);
        int writes;
        using (traceDb) { Work(traceDb, "commit"); writes = traceFs.Operations.Count(o => o.Kind == VfsOperationKind.Write); }
        for (int count = 0; count <= writes; count++)
        {
            var (fs, db) = Setup(mode, false);
            // FULL has not acknowledged success: fail the commit fsync before
            // persistence, then simulate any prefix/suffix reaching the media.
            if (mode == Durability.Full) fs.EnqueueFault(new(VfsOperationKind.Sync, Path: "/m12.db-wal"));
            try { Work(db, "commit"); }
            catch (Exception e) when (mode == Durability.Full && e is EngineException or VfsException) { }
            fs.ClearFaults(); fs.PersistPendingWrites(count, reverse); fs.Crash();
            try { db.Dispose(); } catch (IOException) { }
            using var recovered = Database.Open("/m12.db", Options(fs, mode));
            Verify(recovered, 24);
        }
        TestContext.WriteLine($"{mode}/reverse={reverse}: {writes + 1} partial-persistence histories; no successful FULL sync is discarded.");
    }
}
