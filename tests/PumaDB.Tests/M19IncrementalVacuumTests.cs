using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19IncrementalVacuumTests
{
    [TestCase("2147483649"), TestCase("9223372036854775807"), TestCase("-1"), TestCase("0")]
    [TestCase("'1'"), TestCase("'+3'"), TestCase("'3tail'"), TestCase("'0x4'"), TestCase("'bogus'"), TestCase("1e2")]
    public void SqlPageLimitUsesNativeIntegerParsingAndOutOfRangeVacuumAll(string argument)
    {
        using var native = new NativeDatabase();
        native.Execute("PRAGMA page_size=512");
        using var db = Database.Open(":memory:", new() { Storage = new() { PageSize = 512 } });
        const string setup = """
            PRAGMA auto_vacuum=2;
            CREATE TABLE t(x);
            WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<32)
            INSERT INTO t SELECT zeroblob(400) FROM s;
            DELETE FROM t;
            """;
        native.Execute(setup); db.Execute(setup);
        Assert.That(db.Query("PRAGMA freelist_count")[0][0].Integer, Is.GreaterThanOrEqualTo(32));
        native.Execute("PRAGMA incremental_vacuum=" + argument);
        Assert.That(db.TryExecute("PRAGMA incremental_vacuum=" + argument), Is.EqualTo(ResultCode.Ok));
        foreach (string sql in new[] { "PRAGMA page_count", "PRAGMA freelist_count", "PRAGMA integrity_check" })
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PreparedAutoVacuumCannotChangeAFormatInitializedByAnotherOwner(Durability mode)
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode } });
            using var setter = db.Prepare("PRAGMA auto_vacuum=2").Statement!;
            using (var peer = Database.Open(Path.Combine(folder, "managed.db")))
                peer.Execute("PRAGMA auto_vacuum=0; PRAGMA default_cache_size=1024");
            Assert.That(setter.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(db.Query("PRAGMA auto_vacuum")[0][0].Integer, Is.Zero);
            Assert.That(db.Query("PRAGMA default_cache_size")[0][0].Integer, Is.EqualTo(1024));
            // The request is still available to a subsequent explicit rebuild.
            db.Execute("VACUUM");
            Assert.That(db.Query("PRAGMA auto_vacuum")[0][0].Integer, Is.EqualTo(2));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, false), TestCase(Durability.Full, true)]
    public void PartialVacuumFaultsKeepFreelistAndRelocatedRowsConsistent(Durability mode, bool liveTail)
    {
        DatabaseOptions Options(MemoryVfs disk) => new() { Vfs = disk, Storage = new()
        { PageSize = 512, Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false,
            CachePages = 2, UndoMemoryBytes = 1024 } };
        (MemoryVfs, Database) Fixture()
        {
            var disk = new MemoryVfs();
            var db = Database.Open("/partial.db", Options(disk));
            db.Execute("PRAGMA auto_vacuum=2;CREATE TABLE t(id INTEGER PRIMARY KEY,b);" +
                "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<512) " +
                "INSERT INTO t SELECT i,zeroblob(400) FROM s;DELETE FROM t" + (liveTail ? " WHERE id<=400" : ""));
            db.Checkpoint(CheckpointMode.Truncate);
            disk.ClearOperations();
            return (disk, db);
        }

        var (traceDisk, traceDb) = Fixture();
        long free;
        VfsOperation[] trace;
        using (traceDb)
        {
            free = traceDb.Query("PRAGMA freelist_count")[0][0].Integer;
            Assert.That(free, Is.GreaterThan(300), "Retain multiple trunks and pointer maps");
            traceDb.Execute("PRAGMA incremental_vacuum(1)");
            traceDb.Checkpoint(CheckpointMode.Truncate);
            trace = traceDisk.Operations.Where(o => o.Kind is VfsOperationKind.Write or
                VfsOperationKind.Sync or VfsOperationKind.Truncate or VfsOperationKind.DirectorySync).ToArray();
        }
        string directory = StorageTests.NewDirectory();
        try
        {
            foreach (bool after in new[] { false, true })
            for (int i = 0; i < trace.Length; i++)
            {
                var (disk, db) = Fixture();
                VfsOperation point = trace[i];
                bool temporary = point.Path.Contains("puma-undo-", StringComparison.Ordinal);
                int skip = trace.Take(i).Count(o => o.Kind == point.Kind && (temporary || o.Path == point.Path));
                disk.EnqueueFault(new(point.Kind, Skip: skip, After: after, Path: temporary ? null : point.Path));
                try { db.Execute("PRAGMA incremental_vacuum(1)"); db.Checkpoint(CheckpointMode.Truncate); }
                catch (Exception error) when (error is EngineException or VfsException) { }
                Assert.That(disk.PendingFaultCount, Is.Zero, $"Unreached position {i}: {point.Kind}, after={after}");
                disk.ClearFaults();
                disk.Crash();
                try { db.Dispose(); } catch (IOException) { }
                using var recovered = Database.Open("/partial.db", Options(disk));
                Assert.That(recovered.Query("PRAGMA freelist_count")[0][0].Integer, Is.AnyOf(free, free - 1));
                Assert.That(recovered.Query("SELECT count(*),coalesce(sum(id),0),coalesce(sum(length(b)),0) FROM t")[0]
                    .Select(v => v.Integer), Is.EqualTo(liveTail ? new long[] { 112, 51128, 44800 } : new long[] { 0, 0, 0 }));
                Assert.That(recovered.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
                string path = Path.Combine(directory, "recovered.db");
                File.WriteAllBytes(path, recovered.Serialize());
                using (var native = new NativeDatabase(path, readOnly: true))
                    Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
            }
            TestContext.WriteLine($"{mode}, live tail={liveTail}: {trace.Length * 2} partial-vacuum/checkpoint crash boundaries");
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void RemovingOneFreePageChangesOnlyItsFreelistLinks(Durability mode)
    {
        var disk = new MemoryVfs();
        using var db = Database.Open("/vacuum.db", new() { Vfs = disk, Storage = new()
        { PageSize = 512, Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false } });
        db.Execute("PRAGMA auto_vacuum=2;CREATE TABLE t(x);" +
            "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<1024) " +
            "INSERT INTO t SELECT zeroblob(400) FROM s;DELETE FROM t");
        long free = db.Query("PRAGMA freelist_count")[0][0].Integer;
        Assert.That(free, Is.GreaterThan(1000), "Keep multiple freelist trunks and pointer-map pages");
        int maximum = 0;
        Span<byte> header = stackalloc byte[24];
        byte[] before = new byte[512], after = new byte[512];
        for (long remaining = free; remaining > 0; remaining--)
        {
            db.Checkpoint(CheckpointMode.Truncate);
            disk.ClearOperations();
            db.Execute("PRAGMA incremental_vacuum(1)");
            Assert.That(db.Query("PRAGMA freelist_count")[0][0].Integer, Is.EqualTo(remaining - 1));
            using var wal = disk.Open("/vacuum.db-wal", true, false);
            using var original = disk.Open("/vacuum.db", true, false);
            var pages = new HashSet<uint>();
            for (long offset = 32; offset + 536 <= wal.Length; offset += 536)
            {
                Assert.That(wal.Read(offset, header), Is.EqualTo(24));
                uint page = BinaryPrimitives.ReadUInt32BigEndian(header);
                Assert.That(wal.Read(offset + 24, after), Is.EqualTo(512));
                Assert.That(original.Read(((long)page - 1) * 512, before), Is.EqualTo(512));
                // Unchanged sector neighbors are required recovery copies,
                // not additional freelist/pointer-map mutations.
                if (!before.AsSpan().SequenceEqual(after)) pages.Add(page);
            }
            maximum = Math.Max(maximum, pages.Count);
            Assert.That(pages.Count, Is.LessThanOrEqualTo(4),
                $"Removing one free page with {remaining} remaining must not rewrite unrelated trunks or pointer maps");
        }
        Assert.That(db.Query("PRAGMA page_count")[0][0].Integer, Is.EqualTo(3));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        string path = Path.Combine(Path.GetTempPath(), "puma-vacuum-links-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            File.WriteAllBytes(path, db.Serialize());
            using var native = new NativeDatabase(path, readOnly: true);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
        TestContext.WriteLine($"{mode}: {free} one-page vacuums; at most {maximum} distinct WAL pages per commit");
    }
}
