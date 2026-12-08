using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M18StorageTransferTests
{
    [TestCase(512, 4096), TestCase(4096, 512), TestCase(1024, 8192)]
    [TestCase(8192, 1024), TestCase(512, 65536), TestCase(65536, 512)]
    public void FreshTableTransferPreservesLocalAndOverflowCells(int sourceSize, int destinationSize)
    {
        var fs = new MemoryVfs();
        using var source = Database.Open("/source", new() { Vfs = fs,
            Storage = new() { PageSize = sourceSize, CachePages = 1, UndoMemoryBytes = 1024 } });
        using var destination = Database.Open("/destination", new() { Vfs = fs,
            Storage = new() { PageSize = destinationSize, CachePages = 1, UndoMemoryBytes = 1024 } });
        source.Execute("PRAGMA auto_vacuum=FULL; CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB,g AS(length(b)) STORED);" +
            "CREATE INDEX ti ON t(g DESC,id); CREATE TABLE tiny(id INTEGER PRIMARY KEY);" +
            "INSERT INTO tiny VALUES(0),(1); CREATE TABLE empty(x)");
        long[] ids = [long.MinValue, -129, -1, 0, 1, 127, 128, 16383, 16384, long.MaxValue];
        int[] sizes = [0, 1, 123, 477, 500, 1024, 4090, 4096, 8192, 17000];
        using (var insert = source.Prepare("INSERT INTO t(id,b) VALUES(?1,?2)").Statement!)
        {
            for (int i = 0; i < ids.Length; i++)
            {
                insert.BindValue(1, SqlValue.FromInteger(ids[i]));
                insert.BindValue(2, SqlValue.FromBlob(Enumerable.Range(0, sizes[i]).Select(n => (byte)(n + i)).ToArray()));
                Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
                insert.Reset();
            }
        }
        source.BackupTo(destination);
        Assert.That(destination.Query("PRAGMA page_size")[0][0].Integer, Is.EqualTo(destinationSize));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));

        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "transferred.db");
            File.WriteAllBytes(path, destination.Serialize());
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            foreach (string sql in new[] { "SELECT * FROM t ORDER BY id", "SELECT id,g FROM t INDEXED BY ti ORDER BY g DESC,id",
                "SELECT * FROM tiny ORDER BY id", "SELECT * FROM empty" })
                SqlEngineTests.AssertRows(native.Query(sql).Rows, source.Query(sql));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void OverflowCycleDoesNotPublishTheFreshTableDestination()
    {
        using var original = Database.Open(":memory:", new() { Storage = new() { PageSize = 512 } });
        original.Execute("CREATE TABLE t(b); INSERT INTO t VALUES(zeroblob(6000))");
        int root = (int)original.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'")[0][0].Integer;
        byte[] image = original.Serialize();
        int page = (root - 1) * 512;
        int cell = BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(page + 8));
        int at = page + cell;
        int length = (int)SqliteVarint.Read(image.AsSpan(at), out int used); at += used;
        SqliteVarint.Read(image.AsSpan(at), out used); at += used;
        int minimum = (512 - 12) * 32 / 255 - 23;
        int local = minimum + (length - minimum) % (512 - 4);
        if (local > 512 - 35) local = minimum;
        uint overflow = BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(at + local));
        BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(((int)overflow - 1) * 512), overflow);
        using var source = Database.Deserialize(image);
        var fs = new MemoryVfs();
        using var destination = Database.Open("/destination", new() { Vfs = fs, Storage = new() { PageSize = 1024, CachePages = 1 } });
        destination.Execute("CREATE TABLE old(x); INSERT INTO old VALUES(17)");
        using (var backup = source.BeginBackup(destination))
            Assert.That(backup.TryStep(), Is.EqualTo(ResultCode.Corrupt));
        Assert.That(destination.Query("SELECT * FROM old")[0][0].Integer, Is.EqualTo(17));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }
}
