using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19AutoVacuumCorruptionTests
{
    [TestCase(Durability.Normal, true)]
    [TestCase(Durability.Full, true)]
    [TestCase(Durability.Normal, false)]
    [TestCase(Durability.Full, false)]
    public void InvalidVacuumTailIsRejectedWithoutPublishingChanges(Durability durability, bool falseRoot)
    {
        string folder = Path.Combine(Path.GetTempPath(), "puma-vacuum-corrupt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "fixture.db");
        try
        {
            using (var native = new NativeDatabase(path))
            {
                native.Execute($"PRAGMA page_size=1024; PRAGMA auto_vacuum={(falseRoot ? 2 : 1)}; PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t1(a INTEGER PRIMARY KEY,b); INSERT INTO t1 VALUES(1,zeroblob(2500));" +
                    (falseRoot ? "INSERT INTO t1 VALUES(2,zeroblob(2500)),(3,zeroblob(2500));" : "") +
                    "DELETE FROM t1 WHERE a=1;");
                Assert.That(native.Query("PRAGMA integrity_check").Rows.Single().Single().Text, Is.EqualTo("ok"));
            }
            byte[] image = File.ReadAllBytes(path);
            if (falseRoot)
            {
                int last = image.Length / 1024;
                Assert.That(last, Is.InRange(4, 206));
                int map = 1024 + (last - 3) * 5;
                Assert.That(image[map], Is.EqualTo(5), "Original last page is a non-root B-tree page");
                image[map] = 1;
                image.AsSpan(map + 1, 4).Clear();
            }
            else
            {
                // corrupt2-6.4: the physical image ends at pointer-map page
                // 207. A zero header size makes this extent authoritative.
                Array.Resize(ref image, 207 * 1024);
                image.AsSpan(28, 4).Clear();
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(52)), Is.Positive);
            }
            File.WriteAllBytes(path, image);
            string reference = Path.Combine(folder, "native.db");
            File.WriteAllBytes(reference, image);
            string sql = falseRoot ? "PRAGMA incremental_vacuum=1" : "COMMIT";
            using (var native = new NativeDatabase(reference))
            {
                if (!falseRoot) native.Execute("BEGIN EXCLUSIVE");
                Assert.That(native.Query(sql).ResultCode & 255, Is.EqualTo((int)ResultCode.Corrupt));
            }
            using (var database = Database.Open(path, new() { Storage = new() { Durability = durability, AutoCheckpointPages = 0 } }))
            {
                if (!falseRoot) database.Execute("BEGIN EXCLUSIVE");
                Assert.That(database.TryExecute(sql), Is.EqualTo(ResultCode.Corrupt));
                Assert.That(database.LastError?.Message, Is.EqualTo("database disk image is malformed"));
                if (!database.AutoCommit) database.Execute("ROLLBACK");
            }
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(image), "A rejected relocation must not repair or truncate the damaged input");
        }
        finally { Directory.Delete(folder, true); }
    }
}
