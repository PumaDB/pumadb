using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("M12")]
public sealed class M12SchemaCorruptionTests
{
    // Minimized from pages/seed=12012/input=26: one byte in persisted CREATE SQL.
    [TestCase("table", "t"), TestCase("index", "ti"), TestCase("view", "v"), TestCase("trigger", "tr")]
    public void PersistedSqlSyntaxErrorIsCorruptionAndDoesNotLeakAnOpenDatabase(string type, string name)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "malformed.db");
            using (var native = new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(x); CREATE INDEX ti ON t(x); CREATE VIEW v AS SELECT x FROM t; CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END;");
                native.Execute($"PRAGMA writable_schema=ON; UPDATE sqlite_schema SET sql='CREATE |' WHERE type='{type}' AND name='{name}'; PRAGMA wal_checkpoint(TRUNCATE)");
            }
            byte[] image = File.ReadAllBytes(path);
            using (var native = new NativeDatabase(path, readOnly: true))
                Assert.That(native.Query("SELECT * FROM t").ResultCode & 255, Is.EqualTo((int)ResultCode.Corrupt));
            for (int i = 0; i < 3; i++)
                Assert.That(Assert.Throws<EngineException>(() => Database.Deserialize(image))!.Code, Is.EqualTo(ResultCode.Corrupt));
            using var db = Database.Open(path);
            Assert.That(db.Prepare("SELECT * FROM t").Code, Is.EqualTo(ResultCode.Corrupt));
        }
        finally { Directory.Delete(directory, true); }
    }
}
