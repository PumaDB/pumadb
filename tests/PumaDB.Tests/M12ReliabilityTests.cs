using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

// Real host files and a separate native process: POSIX process-owned locks must
// never be tested by loading two independent engines on the same inode in-process.
[TestFixture, NonParallelizable, Category("Interop"), Category("M12")]
public sealed class M12ReliabilityTests
{
    private static DatabaseOptions Options(Durability mode) => new()
    {
        Storage = new() { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false }
    };

    [TestCase(Durability.Normal, 12001), TestCase(Durability.Full, 12001)]
    [TestCase(Durability.Normal, 12097), TestCase(Durability.Full, 12097)]
    public async Task ReadersWritersCheckpointsAndOpenCloseRacesKeepWholeSnapshots(Durability mode, int seed)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "concurrent.db");
            using var writer = Database.Open(path, Options(mode));
            writer.SetBusyTimeout(5000);
            writer.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,g INT,v TEXT); CREATE INDEX ti ON t(g); INSERT INTO t VALUES(1,0,'0'),(2,0,'0');");
            using var native = new StorageTests.NativeChild(path);
            using var nativeReader = new StorageTests.NativeChild(path);
            native.Run($"PRAGMA synchronous={(mode == Durability.Full ? "FULL" : "NORMAL")}; PRAGMA busy_timeout=5000;");
            var random = new Random(seed);
            for (int generation = 1; generation <= 16; generation++)
            {
                int previous = generation - 1;
                var readers = Enumerable.Range(0, 6).Select(_ => Database.Open(path, Options(mode))).ToArray();
                try
                {
                    foreach (var reader in readers)
                    {
                        reader.Execute("BEGIN");
                        AssertSnapshot(reader, previous);
                    }
                    Assert.That(nativeReader.Run("BEGIN; SELECT g FROM t ORDER BY id;"), Is.EqualTo(new[] { previous.ToString(), previous.ToString() }));
                    int delay = random.Next(4);
                    string update = $"BEGIN IMMEDIATE; UPDATE t SET g={generation},v='{generation}'; COMMIT;";
                    // Readers retain the old snapshot while the other engine writes.
                    var tasks = readers.Select(reader => Task.Run(() =>
                    {
                        for (int i = 0; i < 8; i++) { AssertSnapshot(reader, previous); Thread.Yield(); }
                    })).ToList();
                    tasks.Add(Task.Run(() => { Thread.Sleep(delay); if ((generation & 1) == 0) native.Run(update); else writer.Execute(update); }));
                    tasks.Add(Task.Run(() =>
                    {
                        for (int i = 0; i < 8; i++)
                        {
                            using var transient = OpenTransient(path, mode);
                            transient.SetBusyTimeout(5000);
                            var rows = transient.Query("SELECT min(g),max(g),count(*) FROM t");
                            Assert.That(rows[0][0].Integer, Is.EqualTo(rows[0][1].Integer));
                            Assert.That(rows[0][2].Integer, Is.EqualTo(2));
                        }
                    }));
                    await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(30));
                    foreach (var reader in readers) AssertSnapshot(reader, previous);
                    writer.SetBusyTimeout(0); // This conflict is intentional, not a five-second retry test.
                    Assert.That(writer.Checkpoint(CheckpointMode.Full).Code, Is.EqualTo(ResultCode.Busy));
                    writer.SetBusyTimeout(5000);
                    var stale = Assert.Throws<EngineException>(() => readers[0].Execute("UPDATE t SET g=999"));
                    Assert.That(stale!.Code, Is.EqualTo(ResultCode.BusySnapshot));
                    Assert.That(nativeReader.Run("SELECT g FROM t ORDER BY id; COMMIT;"), Is.EqualTo(new[] { previous.ToString(), previous.ToString() }));
                    foreach (var reader in readers) { reader.Execute("ROLLBACK"); AssertSnapshot(reader, generation); }
                }
                finally { foreach (var reader in readers) reader.Dispose(); }
                // Alternating checkpoint ownership exercises both WAL-index writers.
                if ((generation & 1) == 0) Assert.That(native.Run("PRAGMA wal_checkpoint(TRUNCATE);"), Is.EqualTo(new[] { "0|0|0" }));
                else Assert.That(writer.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            }
            Assert.That(native.Run("PRAGMA integrity_check; SELECT g FROM t WHERE g=16 ORDER BY id;"), Is.EqualTo(new[] { "ok", "16", "16" }));
            Assert.That(writer.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            TestContext.WriteLine($"seed={seed}, {mode}: 16 alternating writers/checkpoints, 96 pinned managed snapshots, 16 native snapshots, 128 open/close cycles.");
        }
        finally { Directory.Delete(directory, true); }
    }

    private static Database OpenTransient(string path, Durability mode)
    {
        // Open can see the two-copy WAL header during publication. The timeout
        // installed after Open cannot cover this separate BUSY boundary.
        long started = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            var opened = Database.TryOpen(path, Options(mode));
            if (opened.Database is not null) return opened.Database;
            if (((int)opened.Code & 255) != (int)ResultCode.Busy ||
                System.Diagnostics.Stopwatch.GetElapsedTime(started) >= TimeSpan.FromSeconds(5))
                throw new EngineException(opened.Code, opened.Error?.Message ?? "Transient open failed.");
            Thread.Sleep(1);
        }
    }

    private static void AssertSnapshot(Database db, int generation)
    {
        var rows = db.Query("SELECT g,v FROM t ORDER BY id");
        Assert.That(rows.Count, Is.EqualTo(2));
        foreach (var row in rows)
        {
            Assert.That(row[0].Integer, Is.EqualTo(generation));
            Assert.That(row[1].GetText(), Is.EqualTo(generation.ToString()));
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public async Task InterruptFromAnotherThreadReleasesReadAndAllowsImmediateReuse(Durability mode)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            using var db = Database.Open(Path.Combine(directory, "interrupt.db"), Options(mode));
            db.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(1),(2),(3)");
            using var entered = new ManualResetEventSlim();
            using var released = new ManualResetEventSlim();
            db.SetProgressHandler(1, () => { entered.Set(); if (!released.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); return false; });
            var executing = Task.Run(() =>
            {
                using var statement = db.Prepare("SELECT a.x,b.x,c.x FROM t a,t b,t c").Statement!;
                ResultCode code;
                do { code = statement.Step(); } while (code == ResultCode.Row);
                return code;
            });
            try { Assert.That(entered.Wait(TimeSpan.FromSeconds(10)), Is.True); db.Interrupt(); }
            finally { released.Set(); }
            Assert.That(await executing.WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo(ResultCode.Interrupt));
            db.SetProgressHandler(0, null);
            db.Execute("INSERT INTO t VALUES(4)");
            Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(4));
            Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void MissingOrDamagedWalIndexIsRebuiltAfterProcessTermination(Durability mode, bool damage)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string original = Path.Combine(directory, "source.db");
            using (var pager = PagePager.Open(original, Options(mode).Storage))
            { StorageTests.SetVersion(pager, 101); pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate); }
            StorageProcessTests.KillAtStage(original, mode, "commit", "acknowledged");
            // No live participants. Never unlink a shared-memory file in use.
            if (damage) File.WriteAllBytes(original + "-shm", new byte[32768]);
            else File.Delete(original + "-shm");
            string managed = StorageProcessTests.CopyImage(original, Path.Combine(directory, "managed"));
            string native = StorageProcessTests.CopyImage(original, Path.Combine(directory, "native"));
            using (var db = Database.Open(managed, Options(mode)))
            {
                Assert.That(db.Query("PRAGMA user_version")[0][0].Integer, Is.EqualTo(202));
                db.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
                Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            }
            using (var oracle = new StorageTests.NativeChild(native))
                Assert.That(oracle.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { "202", "ok" }));
            // A lexical alias must resolve the same identity after clean shutdown.
            using (var oracle = new StorageTests.NativeChild(Path.Combine(Path.GetDirectoryName(managed)!, ".", Path.GetFileName(managed))))
                Assert.That(oracle.Run("SELECT x FROM t; PRAGMA integrity_check;"), Is.EqualTo(new[] { "42", "ok" }));
        }
        finally { Directory.Delete(directory, true); }
    }
}
