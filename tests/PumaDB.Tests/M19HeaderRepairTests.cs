using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class M19HeaderRepairTests
{
    [TestCase(false, Durability.Normal), TestCase(false, Durability.Full)]
    [TestCase(true, Durability.Normal), TestCase(true, Durability.Full)]
    public void ExistingReaderRepairsOldWriterHeaderAfterPeerTruncatesWal(bool savepoint, Durability mode)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string seed = Path.Combine(directory, "seed.db");
            using (var db = new NativeDatabase(seed))
                db.Execute("PRAGMA page_size=1024;PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t(a);CREATE INDEX i ON t(a);INSERT INTO t VALUES(zeroblob(3000));" +
                    "CREATE TABLE state(a);INSERT INTO state VALUES(1)");
            string nativePath = Path.Combine(directory, "native.db"), ownedPath = Path.Combine(directory, "owned.db");
            File.Copy(seed, nativePath); File.Copy(seed, ownedPath);
            using (var native = new NativeDatabase(nativePath))
            using (var owned = Database.Open(ownedPath, new() { Storage = new() { Durability = mode, AutoCheckpointPages = 0 } }))
            {
                BuiltinFunctionTests.AssertRows(native.Query("SELECT a FROM state").Rows, owned.Query("SELECT a FROM state"));
                native.Execute("PRAGMA wal_checkpoint(TRUNCATE)"); owned.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
                foreach (string path in new[] { nativePath, ownedPath })
                {
                    byte[] before = LiveDatabaseImage.Read(path);
                    using (var peer = new NativeDatabase(path))
                        peer.Execute("INSERT INTO t VALUES(zeroblob(3000));PRAGMA wal_checkpoint(TRUNCATE)");
                    using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
                    file.Position = 28; file.Write(before.AsSpan(28, 4));
                    file.Position = 92; file.Write(before.AsSpan(92, 8));
                }
                string sql = savepoint
                    ? "BEGIN;INSERT INTO state VALUES(2);SAVEPOINT s;INSERT INTO state VALUES(3);ROLLBACK TO s;COMMIT"
                    : "INSERT INTO state VALUES(2)";
                native.Execute(sql); owned.Execute(sql);
                BuiltinFunctionTests.AssertRows(native.Query("SELECT a FROM state ORDER BY a").Rows,
                    owned.Query("SELECT a FROM state ORDER BY a"));
                BuiltinFunctionTests.AssertRows(native.Query("SELECT length(a) FROM t").Rows,
                    owned.Query("SELECT length(a) FROM t"));
                native.Execute("PRAGMA wal_checkpoint(TRUNCATE)"); owned.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
            }
            foreach (string path in new[] { nativePath, ownedPath })
            {
                byte[] image = File.ReadAllBytes(path);
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(28)), Is.EqualTo(image.Length / 1024), path);
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(24)),
                    Is.EqualTo(BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(92))), path);
                using var check = new NativeDatabase(path);
                Assert.That(check.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase("", false, Durability.Normal), TestCase("", false, Durability.Full)]
    [TestCase("UPDATE state SET b='after' WHERE id=1;", false, Durability.Normal)]
    [TestCase("UPDATE state SET b='after' WHERE id=1;", false, Durability.Full)]
    [TestCase("SAVEPOINT s;UPDATE state SET b='discarded' WHERE id=1;ROLLBACK TO s;RELEASE s;", false, Durability.Normal)]
    [TestCase("SAVEPOINT s;UPDATE state SET b='discarded' WHERE id=1;ROLLBACK TO s;RELEASE s;", false, Durability.Full)]
    [TestCase("UPDATE state SET b='discarded' WHERE id=1;", true, Durability.Normal)]
    [TestCase("UPDATE state SET b='discarded' WHERE id=1;", true, Durability.Full)]
    public void WriteTransactionsRepairStaleHeaderCountsAndRollbackRestoresThem(string body, bool rollback, Durability mode)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string seed = Path.Combine(directory, "seed.db");
            using (var db = new NativeDatabase(seed))
                db.Execute("PRAGMA page_size=1024;PRAGMA journal_mode=WAL;CREATE TABLE t(id INTEGER PRIMARY KEY,payload);" +
                    "INSERT INTO t VALUES(1,zeroblob(12000));CREATE TABLE state(id INTEGER PRIMARY KEY,b);INSERT INTO state VALUES(1,'before')");
            byte[] image = File.ReadAllBytes(seed);
            uint pages = (uint)(image.Length / 1024);
            Assert.That(pages, Is.GreaterThan(1));
            BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(28), 1);
            BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(92),
                unchecked(BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(24)) - 1));
            BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(96), 3006023);
            string nativePath = Path.Combine(directory, "native.db"), ownedPath = Path.Combine(directory, "owned.db");
            File.WriteAllBytes(nativePath, image); File.WriteAllBytes(ownedPath, image);
            using (var native = new NativeDatabase(nativePath))
            using (var owned = Database.Open(ownedPath, new() { Storage = new() { Durability = mode, AutoCheckpointPages = 0 } }))
            {
                const string rows = "SELECT state.id,b,length(payload) FROM state JOIN t USING(id)";
                BuiltinFunctionTests.AssertRows(native.Query(rows).Rows, owned.Query(rows));
                Assert.That(owned.Query("PRAGMA page_count")[0][0].Integer, Is.EqualTo(pages));
                string sql = "BEGIN IMMEDIATE;" + body + (rollback ? "ROLLBACK" : "COMMIT");
                native.Execute(sql); owned.Execute(sql);
                BuiltinFunctionTests.AssertRows(native.Query(rows).Rows, owned.Query(rows));
                native.Execute("PRAGMA wal_checkpoint(TRUNCATE)"); owned.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
            }
            byte[] reference = File.ReadAllBytes(nativePath), actual = File.ReadAllBytes(ownedPath);
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(reference.AsSpan(28)), Is.EqualTo(rollback ? 1 : pages));
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(actual.AsSpan(28)),
                Is.EqualTo(BinaryPrimitives.ReadUInt32BigEndian(reference.AsSpan(28))));
            if (!rollback)
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(actual.AsSpan(24)),
                    Is.EqualTo(BinaryPrimitives.ReadUInt32BigEndian(actual.AsSpan(92))));
            using var reopened = new NativeDatabase(ownedPath);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(reopened.Query("SELECT length(payload) FROM t").Rows[0][0].Integer, Is.EqualTo(12000));
        }
        finally { Directory.Delete(directory, true); }
    }
}
