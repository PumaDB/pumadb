using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

// Exercises the actual engine and host bindings in JIT, trimmed and NativeAOT
// builds. No reference to native SQLite, reflection or test-runner dependencies.
string folder = Path.Combine(Path.GetTempPath(), "pumadb-platform-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
try
{
    foreach (Durability mode in new[] { Durability.Normal, Durability.Full })
    {
        string path = Path.Combine(folder, "café-数据-" + mode + ".db");
        var options = new DatabaseOptions { QueryMemoryBytes = 1024, Storage = new() { Durability = mode, AutoCheckpointPages = 0 } };
        int destroyed = 0, calls = 0, updates = 0;
        using (var db = Database.Open(path, options))
        {
            using var registration = db.RegisterScalar("twice", 1, (context, values) =>
            { calls++; context.SetResult(values[0].ToInteger() * 2); }, destroy: _ => destroyed++);
            db.SetUpdateHook(_ => updates++);
            db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT,b BLOB); CREATE INDEX ti ON t(k)");
            using (var insert = db.Prepare("INSERT INTO t VALUES(?1,?2,zeroblob(8))").Statement!)
            {
                db.Execute("BEGIN");
                for (int i = 1; i <= 100; i++)
                {
                    Check(insert.Bind(1, i) == ResultCode.Ok && insert.BindText(2, "key-" + i) == ResultCode.Ok, "bind");
                    Check(insert.Step() == ResultCode.Done && insert.Reset() == ResultCode.Ok, "insert/reset");
                }
                db.Execute("COMMIT");
            }
            GC.Collect(); GC.WaitForPendingFinalizers();
            Check(db.Query("SELECT twice(id) FROM t WHERE k='key-50'")[0][0].Integer == 100 && calls == 1, "index and callback");
            using (var blob = db.OpenBlob("t", "b", 1, true)) blob.Write(2, [11, 22, 33]);
            Check(db.Query("SELECT hex(b) FROM t WHERE id=1")[0][0].GetText() == "00000B1621000000", "blob");
            using (var reader = Database.Open(path, options))
            {
                reader.Execute("BEGIN"); Check(reader.Query("SELECT count(*) FROM t")[0][0].Integer == 100, "initial snapshot");
                db.Execute("INSERT INTO t VALUES(101,'new',NULL)");
                Check(reader.Query("SELECT count(*) FROM t")[0][0].Integer == 100, "WAL snapshot");
                reader.Execute("COMMIT"); Check(reader.Query("SELECT count(*) FROM t")[0][0].Integer == 101, "new snapshot");
            }
            db.Execute("BEGIN; DELETE FROM t; ROLLBACK");
            Check(db.Query("SELECT count(*) FROM t")[0][0].Integer == 101, "rollback");
            Check(db.Query("SELECT id FROM t ORDER BY id%7,k DESC").Count == 101, "sort");
            db.Execute("CREATE VIRTUAL TABLE f4 USING fts4(body); INSERT INTO f4 VALUES('alpha beta'); CREATE VIRTUAL TABLE f5 USING fts5(body); INSERT INTO f5 VALUES('alpha beta'); CREATE VIRTUAL TABLE r USING rtree(id,x0,x1); INSERT INTO r VALUES(1,0,10)");
            Check(db.Query("SELECT rowid FROM f4 WHERE f4 MATCH 'alpha'")[0][0].Integer == 1, "FTS4");
            Check(db.Query("SELECT rowid FROM f5 WHERE f5 MATCH 'beta'")[0][0].Integer == 1, "FTS5");
            Check(db.Query("SELECT id FROM r WHERE x0<=5 AND x1>=5")[0][0].Integer == 1, "RTREE");
            Check(db.Query("SELECT json_extract('{\"x\":42}','$.x')")[0][0].Integer == 42, "JSON");
            Check(db.Query("PRAGMA integrity_check")[0][0].GetText() == "ok", "integrity");
            db.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
            Check(updates >= 101, "update hook");
        }
        Check(destroyed == 1, "callback destruction");
        using (var reopened = Database.Open(path, options)) Check(reopened.Query("SELECT count(*) FROM t")[0][0].Integer == 101, "reopen");
        // A shared lock leaked by close can still permit a successful reopen.
        // Probe the entire SQLite lock region to detect it in trimmed builds too.
        using (var unlocked = PlatformVfs.Default.Open(path, create: false))
            Check(unlocked.TryLock(0x40000000, 512, exclusive: true), "last close releases all database locks");
        Console.WriteLine($"{mode}: CRUD, index, WAL snapshots, rollback, blob, callbacks, sort, JSON, FTS4/5, RTREE, checkpoint and reopen passed.");
        ApiQualification.Run(folder, mode);
        ExtensionCallbackQualification.Run(folder, mode);
    }
    Console.WriteLine($"Platform smoke passed: {RuntimeInformation.OSDescription}; {RuntimeInformation.ProcessArchitecture}; {PlatformVfs.Default.GetType().Name}; dynamicCode={RuntimeFeature.IsDynamicCodeSupported}");
    return 0;
}
finally { Directory.Delete(folder, true); }

static void Check(bool condition, string operation)
{ if (!condition) throw new InvalidOperationException("Platform smoke failed: " + operation); }
