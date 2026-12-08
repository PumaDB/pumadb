using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19EmptyChildTests
{
    [TestCase("SELECT x FROM t1 WHERE rowid=1")]
    [TestCase("SELECT x FROM t1 ORDER BY rowid")]
    [TestCase("SELECT count(*) FROM t1")]
    public void EmptyNonRootPageCannotHideRows(string sql)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-empty-child-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA page_size=1024; PRAGMA journal_mode=WAL; CREATE TABLE t1(x);" +
                    "WITH s(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM s WHERE i<500) " +
                    "INSERT INTO t1 SELECT zeroblob(300) FROM s");
            byte[] image = File.ReadAllBytes(path);
            Assert.That(image[1024], Is.EqualTo(5));
            int cell = BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(1024 + 12));
            int child = checked((int)BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(1024 + cell)));
            // A valid empty leaf is legal only as the root. corruptN's trigger
            // produces the same invalid descendant by clearing an aliased tree.
            Span<byte> page = image.AsSpan((child - 1) * 1024, 1024);
            page.Clear(); page[0] = 13;
            BinaryPrimitives.WriteUInt16BigEndian(page[5..], 1024);
            File.WriteAllBytes(path, image);
            using var native = new NativeDatabase(path);
            Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            using var managed = Database.Open(path);
            Assert.That(Assert.Throws<EngineException>(() => managed.Query(sql))!.Code, Is.EqualTo(ResultCode.Corrupt));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }
}
