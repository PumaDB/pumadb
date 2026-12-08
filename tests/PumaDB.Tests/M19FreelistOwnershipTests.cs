using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19FreelistOwnershipTests
{
    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    public void AutoVacuumAllocationCannotReuseAnOwnedBtreePage(Durability durability, bool child)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-free-page-owner-" + Guid.NewGuid() + ".db");
        try
        {
            int root;
            using (var fixture = new NativeDatabase(path))
            {
                fixture.Execute("PRAGMA page_size=512; PRAGMA auto_vacuum=INCREMENTAL; PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,data); CREATE TABLE junk(x);" +
                    "WITH RECURSIVE c(i) AS (VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<32)" +
                    " INSERT INTO t SELECT i,zeroblob(400) FROM c;" +
                    "INSERT INTO junk VALUES(zeroblob(4000)); DELETE FROM junk");
                root = (int)fixture.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Rows[0][0].Integer;
            }
            byte[] image = File.ReadAllBytes(path);
            int owner = root;
            if (child)
            {
                Assert.That(image[(root - 1) * 512], Is.EqualTo(5));
                owner = (int)BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan((root - 1) * 512 + 8));
            }
            int trunk = checked((int)BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(32)) - 1) * 512;
            int count = (int)BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(trunk + 4));
            Assert.That(count, Is.GreaterThan(0));
            BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(trunk + 8 + (count - 1) * 4), (uint)owner);
            File.WriteAllBytes(path, image);
            const string sql = "INSERT INTO t VALUES(33,zeroblob(4000))";
            using (var native = new NativeDatabase(path))
                Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            using (var managed = Database.Open(path, new DatabaseOptions { Storage = new PagerOptions { Durability = durability } }))
                Assert.That(managed.TryExecute(sql), Is.EqualTo(ResultCode.Corrupt));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(image), "The failed allocation changed persisted bytes.");
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
