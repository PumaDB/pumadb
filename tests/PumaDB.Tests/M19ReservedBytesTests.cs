using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19ReservedBytesTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,b TEXT,c BLOB);" +
        "CREATE INDEX i ON t(b,c);CREATE TABLE w(k TEXT PRIMARY KEY,v) WITHOUT ROWID;" +
        "WITH s(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<1000) " +
        "INSERT INTO t SELECT i,printf('key%04d',i),zeroblob(501) FROM s;" +
        "INSERT INTO w SELECT b,id FROM t";

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void RequestedReserveIsDeferredAndRebuildsEveryTreeWithLivePeer(Durability mode)
    {
        InDirectory(directory =>
        {
            string path = Path.Combine(directory, "main.db");
            using var db = Database.Open(path, new() { Storage = new() { PageSize = 1024, Durability = mode } });
            db.Execute(Setup);
            using var peer = Database.Open(path);
            foreach (byte next in new byte[] { 8, 16, 255 })
            {
                byte before = db.Serialize()[20];
                Assert.That(db.ControlFile(FileControl.ReservedBytes, next), Is.EqualTo(new FileControlResult(ResultCode.Ok, before)));
                Assert.That(db.ControlFile(FileControl.ReservedBytes).Value, Is.EqualTo(next));
                Assert.That(db.Serialize()[20], Is.EqualTo(before), "Request must not reinterpret existing pages");
                CheckRows(peer);
                db.Execute("VACUUM");
                Assert.That(db.Serialize()[20], Is.EqualTo(next));
                CheckRows(peer);
                db.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
                Assert.That(LiveDatabaseImage.Read(path)[20], Is.EqualTo(next));
                using var native = new NativeDatabase(path, readOnly: true);
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            }
            db.ControlFile(FileControl.ReservedBytes, 0);
            db.ControlFile(FileControl.ReservedBytes, 256);
            Assert.That(db.ControlFile(FileControl.ReservedBytes, -1).Value, Is.EqualTo(255), "An established reserve cannot shrink");
            db.Execute("VACUUM");
            Assert.That(db.Serialize()[20], Is.EqualTo(255));
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void VacuumIntoRetainsEstablishedAndPendingReserve(Durability mode)
    {
        InDirectory(directory =>
        {
            using var db = Database.Open(Path.Combine(directory, "main.db"), new() { Storage = new() { Durability = mode } });
            db.Execute(Setup);
            db.ControlFile(FileControl.ReservedBytes, 8);
            db.Execute("VACUUM");
            foreach (byte reserve in new byte[] { 8, 16 })
            {
                db.ControlFile(FileControl.ReservedBytes, reserve);
                string path = Path.Combine(directory, $"copy-{reserve}.db");
                db.Execute("VACUUM INTO '" + path.Replace("'", "''") + "'");
                Assert.That(File.ReadAllBytes(path)[20], Is.EqualTo(reserve));
                Assert.That(db.Serialize()[20], Is.EqualTo(8), "VACUUM INTO must preserve its source");
                using var copy = Database.Open(path);
                CheckRows(copy);
                using var native = new NativeDatabase(path, readOnly: true);
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            }
        });
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, false), TestCase(Durability.Full, true)]
    public void FailedVacuumRestoresGeometryAndRetainsReserveRequest(Durability mode, bool after)
    {
        var disk = new MemoryVfs();
        using var db = Database.Open("/reserve.db", new() { Vfs = disk, Storage = new()
        { PageSize = 1024, Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false } });
        db.Execute(Setup);
        db.Checkpoint(CheckpointMode.Truncate);
        db.ControlFile(FileControl.ReservedBytes, 255);
        // Fail the new WAL header before any rebuilt page can be published.
        disk.EnqueueFault(new(VfsOperationKind.Write, Path: "/reserve.db-wal", After: after));
        Assert.Throws<EngineException>(() => db.Execute("VACUUM"));
        Assert.That(disk.PendingFaultCount, Is.Zero);
        Assert.That(db.Serialize()[20], Is.Zero);
        Assert.That(db.ControlFile(FileControl.ReservedBytes).Value, Is.EqualTo(255));
        CheckRows(db);
        db.Execute("VACUUM");
        Assert.That(db.Serialize()[20], Is.EqualTo(255));
        CheckRows(db);
    }

    private static void CheckRows(Database db)
    {
        Assert.That(db.Query("SELECT count(*),sum(id),sum(length(c)) FROM t")[0].Select(v => v.Integer),
            Is.EqualTo(new long[] { 1000, 500500, 501000 }));
        Assert.That(db.Query("SELECT count(*),sum(v) FROM w")[0].Select(v => v.Integer), Is.EqualTo(new long[] { 1000, 500500 }));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    private static void InDirectory(Action<string> action)
    {
        string directory = Path.Combine(Path.GetTempPath(), "puma-reserve-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try { action(directory); }
        finally { Directory.Delete(directory, true); }
    }
}
