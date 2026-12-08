using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19WalDirectoryTests
{
    [TestCase(Durability.Normal, false, false), TestCase(Durability.Full, false, false)]
    [TestCase(Durability.Normal, true, false), TestCase(Durability.Full, true, false)]
    [TestCase(Durability.Normal, false, true), TestCase(Durability.Full, false, true)]
    [TestCase(Durability.Normal, true, true), TestCase(Durability.Full, true, true)]
    public void ExistingWalWithoutSharedMemoryKeepsCantOpen(Durability mode, bool readOnly, bool validWal)
    {
        if (OperatingSystem.IsWindows()) { Assert.Ignore("Original misc7 POSIX permissions branch"); return; }
        string folder = StorageTests.NewDirectory();
        string restricted = Path.Combine(folder, "restricted");
        Directory.CreateDirectory(restricted);
        string path = Path.Combine(restricted, "test.db");
        UnixFileMode permissions = File.GetUnixFileMode(restricted);
        try
        {
            string seedPath = Path.Combine(folder, "seed.db");
            using (var seed = new NativeDatabase(seedPath))
            {
                seed.Execute($"PRAGMA journal_mode=WAL;PRAGMA synchronous={mode};CREATE TABLE t(x,y);INSERT INTO t VALUES(1,2);PRAGMA wal_checkpoint(FULL)");
                File.Copy(seedPath, path);
                if (validWal) File.Copy(seedPath + "-wal", path + "-wal");
                else File.WriteAllBytes(path + "-wal", []);
            }
            byte[] image = File.ReadAllBytes(path);
            byte[] wal = File.ReadAllBytes(path + "-wal");
            File.SetUnixFileMode(restricted, (UnixFileMode)0x16d); // 0555
            using (var native = new NativeDatabase(path, readOnly))
            {
                var result = native.Query("SELECT * FROM t");
                Assert.That(result.ExtendedCode, Is.EqualTo((int)ResultCode.CannotOpen));
                var opened = Database.TryOpen(path, new() { Storage = new() { Durability = mode, ReadOnly = readOnly } });
                opened.Database?.Dispose();
                Assert.That(opened.Database, Is.Null);
                Assert.That(opened.Code, Is.EqualTo((ResultCode)result.ExtendedCode));
                Assert.That(opened.Error?.Message, Is.EqualTo(result.Error));
            }
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(image));
            Assert.That(File.ReadAllBytes(path + "-wal"), Is.EqualTo(wal));
            Assert.That(File.Exists(path + "-shm"), Is.False);
            File.SetUnixFileMode(restricted, permissions);
            using var recovered = Database.Open(path);
            Assert.That(recovered.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            Assert.That(recovered.Query("SELECT x,y FROM t")[0].Select(v => v.Integer), Is.EqualTo(new long[] { 1,2 }));
        }
        finally { File.SetUnixFileMode(restricted, permissions); Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void MissingSidecarsInNonwritableDirectoryReportDirectoryCause(Durability mode, bool readOnly)
    {
        if (OperatingSystem.IsWindows()) { Assert.Ignore("Original misc7 POSIX permissions branch"); return; }
        string folder = StorageTests.NewDirectory();
        string path = Path.Combine(folder, "test.db");
        UnixFileMode permissions = File.GetUnixFileMode(folder);
        var options = new DatabaseOptions { Storage = new() { Durability = mode, ReadOnly = readOnly } };
        try
        {
            using (var seed = new NativeDatabase(path))
                seed.Execute($"PRAGMA journal_mode=WAL;PRAGMA synchronous={mode};CREATE TABLE t(x,y);INSERT INTO t VALUES(1,2)");
            Assert.That(File.Exists(path + "-wal"), Is.False);
            Assert.That(File.Exists(path + "-shm"), Is.False);
            byte[] image = File.ReadAllBytes(path);
            File.SetUnixFileMode(folder, (UnixFileMode)0x16d); // 0555
            using (var native = new NativeDatabase(path, readOnly))
            {
                var result = native.Query("SELECT * FROM t");
                Assert.That(result.ExtendedCode, Is.EqualTo((int)ResultCode.ReadOnlyDirectory));
                var opened = Database.TryOpen(path, options);
                opened.Database?.Dispose();
                Assert.That(opened.Database, Is.Null);
                Assert.That(opened.Code, Is.EqualTo((ResultCode)result.ExtendedCode));
                Assert.That(opened.Error?.Message, Is.EqualTo(result.Error));
                Assert.That(opened.Error?.NativeError, Is.EqualTo(13));
            }
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(image));
            Assert.That(File.Exists(path + "-wal"), Is.False);
            Assert.That(File.Exists(path + "-shm"), Is.False);
            File.SetUnixFileMode(folder, permissions);
            using (var writable = Database.Open(path, options with { Storage = options.Storage with { ReadOnly = false } }))
            {
                Assert.That(writable.Query("SELECT x,y FROM t")[0].Select(v => v.Integer), Is.EqualTo(new long[] { 1,2 }));
                writable.Execute("BEGIN IMMEDIATE;INSERT INTO t VALUES(3,4);COMMIT");
            }
            using var recovered = new NativeDatabase(path);
            Assert.That(recovered.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(recovered.Query("SELECT count(*) FROM t").Rows[0][0].Integer, Is.EqualTo(2));
        }
        finally { File.SetUnixFileMode(folder, permissions); Directory.Delete(folder, true); }
    }
}
