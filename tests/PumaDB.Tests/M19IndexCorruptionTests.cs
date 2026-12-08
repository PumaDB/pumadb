using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19IndexCorruptionTests
{
    [TestCase("888080807f", "SELECT c FROM t1 WHERE a>'abc'")]
    [TestCase("888080807f", "SELECT c FROM t1 ORDER BY a")]
    [TestCase("888080807f", "SELECT c FROM t1 ORDER BY a DESC")]
    [TestCase("0513ff7f01", "SELECT rowid FROM t1 WHERE a='abc' AND b='xyz123456789XYZ'")]
    public void ColdIndexReadRejectsCorruptRecordBounds(string bytes, string sql)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-index-bounds-" + Guid.NewGuid() + ".db");
        try
        {
            long root;
            using (var fixture = new NativeDatabase(path))
            {
                fixture.Execute("PRAGMA page_size=512; PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t1(a,b,c); INSERT INTO t1(rowid,a,b,c) VALUES(52,'abc','xyz','123');" +
                    "CREATE INDEX t1abc ON t1(a,b,c)");
                root = fixture.Query("SELECT rootpage FROM sqlite_schema WHERE name='t1abc'").Rows[0][0].Integer;
            }
            // corruptG's exact index-header/serial-type mutations. Closing the
            // fixture checkpoints its WAL before either reader sees the damage.
            byte[] image = File.ReadAllBytes(path);
            Convert.FromHexString(bytes).CopyTo(image, checked((int)root * 512 - 15));
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            using var managed = Database.Open(path);
            var error = Assert.Throws<EngineException>(() => managed.Query(sql))!;
            Assert.That(error.Code, Is.EqualTo(ResultCode.Corrupt));
            Assert.That(error.Message, Is.EqualTo("database disk image is malformed"));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }
}
