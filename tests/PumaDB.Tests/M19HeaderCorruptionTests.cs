using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19HeaderCorruptionTests
{
    [TestCase("01000001")]
    [TestCase("ffffff01")]
    [TestCase("80000000")]
    public void EarlyPragmaMasksReservedTextEncodingBits(string encoding)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-reserved-encoding-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(x); INSERT INTO t VALUES('text')");
            byte[] image = File.ReadAllBytes(path);
            Convert.FromHexString(encoding).CopyTo(image, 56);
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            // This pragma evaluates a text literal before schema loading has
            // refreshed the pager's initial encoding from the database header.
            const string sql = "PRAGMA writable_schema='ON'";
            Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.Ok));
            Assert.That(managed.TryExecute(sql), Is.EqualTo(ResultCode.Ok));
            Assert.That(managed.Query("SELECT x FROM t")[0][0].GetText(), Is.EqualTo("text"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void ReloadedFutureWriteVersionBlocksAnAlreadyOpenConnection()
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-live-writer-version-" + Guid.NewGuid() + ".db");
        try
        {
            using var managed = Database.Open(path);
            managed.Execute("CREATE TABLE t1(x); INSERT INTO t1 VALUES(1); PRAGMA wal_checkpoint(TRUNCATE)");
            managed.ReleaseMemory();
            byte[] image = LiveDatabaseImage.Read(path);
            image[18] = 3;
            image[24] = 0x11; image[25] = 0x22; image[26] = 0x33; image[27] = 0x44;
            LiveDatabaseImage.Overwrite(path, image);
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("INSERT INTO t1 VALUES(2)").ExtendedCode, Is.EqualTo((int)ResultCode.ReadOnly));
            Assert.That(managed.TryExecute("INSERT INTO t1 VALUES(2)"), Is.EqualTo(ResultCode.ReadOnly));
            Assert.That(managed.DatabaseReadOnly("main"), Is.EqualTo(1));
            Assert.That(managed.Query("SELECT x FROM t1").Count, Is.EqualTo(1));
            Assert.That(LiveDatabaseImage.Read(path), Is.EqualTo(image));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase(1, 3), TestCase(2, 3)]
    [TestCase(1, 255), TestCase(2, 255)]
    public void FutureWriteVersionRemainsReadableButCannotBeWritten(byte readVersion, byte writeVersion)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-future-writer-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t1(x); INSERT INTO t1 VALUES(1)");
            byte[] image = File.ReadAllBytes(path);
            image[18] = writeVersion;
            image[19] = readVersion;
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("SELECT x FROM t1").Rows[0][0].Integer, Is.EqualTo(1));
            Assert.That(native.Query("INSERT INTO t1 VALUES(2)").ExtendedCode, Is.EqualTo((int)ResultCode.ReadOnly));
            using (var managed = Database.Open(path))
            {
                Assert.That(managed.DatabaseReadOnly("main"), Is.EqualTo(1));
                Assert.That(managed.Query("SELECT x FROM t1")[0][0].Integer, Is.EqualTo(1));
                Assert.That(managed.TryExecute("INSERT INTO t1 VALUES(2)"), Is.EqualTo(ResultCode.ReadOnly));
            }
            Assert.That(LiveDatabaseImage.Read(path), Is.EqualTo(image), "Read-only fallback changed the future-format image");
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase("PRAGMA incremental_vacuum")]
    [TestCase("PRAGMA auto_vacuum=INCREMENTAL")]
    public void TruncatedDatabaseCannotSatisfyAnOtherwiseValidHeader(string sql)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-truncated-header-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA page_size=1024; PRAGMA auto_vacuum=FULL; PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t(a PRIMARY KEY,b); WITH data(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM data)" +
                    " INSERT INTO t SELECT i,randomblob(600) FROM data LIMIT 20");
            Assert.That(new FileInfo(path).Length, Is.EqualTo(24 * 1024));
            using (var file = File.OpenWrite(path)) file.SetLength(22 * 1024);
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That(managed.TryExecute(sql), Is.EqualTo(ResultCode.Corrupt));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase("10000004", ResultCode.Ok)]
    [TestCase("00000104", ResultCode.Ok)]
    [TestCase("00000005", ResultCode.Error)]
    public void SchemaFormatUsesTheNativeLowByte(string format, ResultCode code)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-format-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t1(x); INSERT INTO t1 VALUES(1)");
            byte[] image = File.ReadAllBytes(path);
            Convert.FromHexString(format).CopyTo(image, 44);
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            var expected = native.Query("SELECT * FROM t1");
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)code));
            var actual = Database.TryOpen(path);
            using var managed = actual.Database;
            Assert.That(actual.Code, Is.EqualTo(code));
            if (code == ResultCode.Ok) Assert.That(managed!.Query("SELECT * FROM t1")[0][0].Integer, Is.EqualTo(1));
            else Assert.That(actual.Error?.Message, Is.EqualTo(expected.Error));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }

    [TestCase(19, "03")]
    [TestCase(21, "41")]
    [TestCase(22, "1f")]
    [TestCase(23, "21")]
    [TestCase(16, "0300")]
    public void InvalidFileHeaderUsesNativeNotADatabaseResult(int offset, string damage)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-header-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA page_size=1024; PRAGMA journal_mode=WAL; CREATE TABLE t1(x); INSERT INTO t1 VALUES(1)");
            byte[] image = File.ReadAllBytes(path);
            Convert.FromHexString(damage).CopyTo(image, offset);
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            var expected = native.Query("SELECT * FROM t1");
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.NotADatabase));
            // Native validates on first SQL; PumaDB validates at Open.
            var actual = Database.TryOpen(path);
            actual.Database?.Dispose();
            Assert.That(actual.Code, Is.EqualTo(ResultCode.NotADatabase));
            Assert.That(actual.Error?.Message, Is.EqualTo(expected.Error));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }
}
