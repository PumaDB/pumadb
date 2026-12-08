using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Fault")]
public sealed class SqlFaultTests
{
    private static DatabaseOptions Options(MemoryVfs fs, Durability mode) => new()
    {
        Vfs = fs,
        Storage = new() { Durability = mode, PageSize = 512, CachePages = 2, UndoMemoryBytes = 512,
            CheckpointOnClose = false, AutoCheckpointPages = 0 }
    };
    private static MemoryVfs Setup(Durability mode, out Database db)
    {
        var fs = new MemoryVfs(); db = Database.Open("/db", Options(fs, mode));
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT UNIQUE); CREATE TABLE audit(id); CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO audit VALUES(new.id); END; BEGIN");
        using (var insert = db.Prepare("INSERT INTO t VALUES(?1,?2)").Statement!)
            for (int i = 1; i <= 12; i++)
            {
                insert.Bind(1, i); insert.BindText(2, "before-" + i + new string('x', 120));
                Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset();
            }
        db.Execute("COMMIT"); Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        return fs;
    }
    private static void Stage(Database db) => db.Execute("BEGIN; UPDATE t SET v='after-'||id; DELETE FROM t WHERE id>6; INSERT INTO t VALUES(13,'after-13'); PRAGMA user_version=2");

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void SqlRowsIndexesAndTriggerEffectsRemainAtomicAtEveryCommitCheckpointFault(Durability mode)
    {
        var traceFs = Setup(mode, out var traceDb); VfsOperation[] trace;
        using (traceDb)
        {
            Stage(traceDb); traceFs.ClearOperations(); traceDb.Execute("COMMIT"); traceDb.Checkpoint(CheckpointMode.Truncate);
            trace = traceFs.Operations.Where(o => o.Kind is VfsOperationKind.Write or VfsOperationKind.Sync or VfsOperationKind.Truncate or VfsOperationKind.DirectorySync).ToArray();
        }
        string directory = StorageTests.NewDirectory();
        try
        {
            foreach (bool after in new[] { false, true })
            for (int index = 0; index < trace.Length; index++)
            {
                var fs = Setup(mode, out var db); Stage(db); fs.ClearOperations();
                VfsOperation point = trace[index];
                bool undo = point.Path.Contains("puma-undo-", StringComparison.Ordinal);
                int skip = trace.Take(index).Count(o => o.Kind == point.Kind && (undo || o.Path == point.Path));
                fs.EnqueueFault(new(point.Kind, Skip: skip, After: after, Path: undo ? null : point.Path));
                bool acknowledged = false, injected = false;
                try { db.Execute("COMMIT"); acknowledged = true; db.Checkpoint(CheckpointMode.Truncate); }
                catch (Exception e) when (e is EngineException or VfsException) { injected = true; }
                Assert.That(injected, Is.True, $"Missed {point.Kind} {point.Path} #{skip} after={after}");
                fs.ClearFaults(); fs.Crash(); try { db.Dispose(); } catch (IOException) { }
                using var recovered = Database.Open("/db", Options(fs, mode));
                bool committed = recovered.Query("PRAGMA user_version")[0][0].Integer == 2;
                Assert.That(recovered.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(committed ? 7 : 12));
                Assert.That(recovered.Query("SELECT count(*) FROM audit")[0][0].Integer, Is.EqualTo(committed ? 13 : 12));
                Assert.That(recovered.Query("SELECT v FROM t WHERE id=1")[0][0].GetText(), Is.EqualTo(committed ? "after-1" : "before-1" + new string('x', 120)));
                Assert.That(recovered.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
                if (mode == Durability.Full && acknowledged) Assert.That(committed, Is.True);
                string nativePath = Path.Combine(directory, "recovered.db"); File.WriteAllBytes(nativePath, recovered.Serialize());
                using (var native = new NativeDatabase(nativePath))
                {
                    Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                    SqlEngineTests.AssertRows(native.Query("SELECT id,v FROM t ORDER BY id").Rows, recovered.Query("SELECT id,v FROM t ORDER BY id"));
                }
                File.Delete(nativePath);
            }
            TestContext.WriteLine($"{mode}: {trace.Length * 2} SQL commit/checkpoint fault histories with native integrity checks.");
        }
        finally { Directory.Delete(directory, true); }
    }
}
