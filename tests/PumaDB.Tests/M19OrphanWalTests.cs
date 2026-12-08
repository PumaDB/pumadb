using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19OrphanWalTests
{
    [TestCase(false, false), TestCase(false, true)]
    [TestCase(true, false), TestCase(true, true)]
    public void EmptyOrMissingDatabaseDoesNotRecoverAnUnrelatedWal(bool emptyFile, bool keepSharedMemory)
    {
        string folder = Path.Combine(Path.GetTempPath(), "puma-orphan-wal-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        string seed = Path.Combine(folder, "seed.db");
        string nativePath = Path.Combine(folder, "native.db");
        string managedPath = Path.Combine(folder, "managed.db");
        try
        {
            // wal4.test saves WAL and SHM but deliberately omits the main file.
            // Preserve actual committed frames, rather than a malformed WAL.
            using (var db = new NativeDatabase(seed))
            {
                db.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t1(x); INSERT INTO t1 VALUES(1),(2)");
                foreach (string path in new[] { nativePath, managedPath })
                {
                    File.Copy(seed + "-wal", path + "-wal");
                    if (keepSharedMemory) File.Copy(seed + "-shm", path + "-shm");
                    if (emptyFile) File.WriteAllBytes(path, []);
                }
            }
            Assert.That(new FileInfo(managedPath + "-wal").Length, Is.GreaterThan(32));
            using (var native = new NativeDatabase(nativePath))
            using (var managed = Database.Open(managedPath))
            {
                Assert.That(native.Query("SELECT * FROM t1").ResultCode, Is.EqualTo(1));
                Assert.That(managed.TryExecute("SELECT * FROM t1"), Is.EqualTo(ResultCode.Error));
                Assert.That(managed.Query("SELECT name FROM sqlite_schema"), Is.Empty);
                managed.Execute("CREATE TABLE fresh(x); INSERT INTO fresh VALUES(42)");
            }
            using var reopened = new NativeDatabase(managedPath);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(reopened.Query("SELECT x FROM fresh").Rows[0][0].Integer, Is.EqualTo(42));
            Assert.That(reopened.Query("SELECT * FROM t1").ResultCode, Is.EqualTo(1));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
