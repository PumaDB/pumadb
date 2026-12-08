using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

public sealed class M19SuperlockTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void RepeatedEmptyWalRecoveryInvalidatesCachedPagesAndCatalog(Durability mode)
    {
        var vfs = new MemoryVfs();
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() {
            Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false } };
        var images = new byte[2][];
        for (int i = 0; i < 2; i++)
        {
            string path = $"/seed{i}";
            using var seed = Database.Open(path, options);
            seed.Execute($"CREATE TABLE t{i}(v);INSERT INTO t{i} VALUES({i+10});PRAGMA schema_version={i+100}");
            seed.Checkpoint(CheckpointMode.Truncate);
            using var file = vfs.Open(path);
            images[i] = new byte[(int)file.Length];
            Assert.That(file.Read(0, images[i]), Is.EqualTo(images[i].Length));
        }
        using var main = vfs.Open("/main");
        main.Write(0, images[0]);
        using var db = Database.Open("/main", options);
        Assert.That(db.Query("SELECT v FROM t0")[0][0].Integer, Is.EqualTo(10));
        using var external = vfs.Open("/main-shm");
        using var map = external.Map(0, 32768, true);
        for (int swap = 1; swap <= 6; swap++)
        {
            int current = swap % 2;
            // test_superlock.c invalidates the index while holding RECOVER
            // and all reader slots. The replacement has an empty WAL too.
            Assert.That(external.TryLock(122, 6, true), Is.True);
            map.Bytes[..32].Clear(); map.Barrier();
            main.Write(0, images[current]); main.Truncate(images[current].Length);
            external.Unlock(122, 6);
            Assert.That(db.Query($"SELECT v FROM t{current}")[0][0].Integer, Is.EqualTo(current + 10), $"swap {swap}");
            Assert.That(db.Prepare($"SELECT * FROM t{1-current}").Code, Is.EqualTo(ResultCode.Error));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void SuperlockBlocksReadsAndWritesButCheckpointReturnsBusy(Durability mode)
    {
        var vfs = new MemoryVfs();
        using var db = Database.Open("/locked", new() { Vfs = vfs, Storage = new() {
            Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false } });
        db.Execute("CREATE TABLE t(v);INSERT INTO t VALUES(42)");
        using var external = vfs.Open("/locked-shm");
        using var map = external.Map(0, 32768, true);
        Assert.That(external.TryLock(122, 6, true), Is.True);
        map.Bytes[..32].Clear(); map.Barrier();
        foreach (string sql in new[] { "SELECT * FROM t", "INSERT INTO t VALUES(43)" })
        {
            Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.BusyRecovery));
            Assert.That(db.LastError?.Message, Is.EqualTo("database is locked"));
        }
        Assert.That(db.Query("PRAGMA wal_checkpoint")[0].Select(x => x.Integer), Is.EqualTo(new long[] { 1, -1, -1 }));
        Assert.That(db.TryCheckpoint().Code, Is.EqualTo(ResultCode.Busy));
        external.Unlock(122, 6);
        Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(42));
        Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        db.Execute("INSERT INTO t VALUES(43)");
        Assert.That(db.Query("SELECT v FROM t ORDER BY v").Select(row => row[0].Integer), Is.EqualTo(new long[] { 42, 43 }));
    }
}
