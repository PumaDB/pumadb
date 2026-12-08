using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19SchemaIdentityTests
{
    [Test]
    public void WritableSchemaDoesNotMakeAmbiguousIndexRootsWritable()
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-writable-shared-root-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t1(w,x,y,z,UNIQUE(w,x),UNIQUE(y,z)); INSERT INTO t1 VALUES(1,1,1,1);" +
                    "CREATE TABLE t1idx(x,y,i INTEGER,PRIMARY KEY(x)) WITHOUT ROWID; INSERT INTO t1idx VALUES(10,NULL,5);" +
                    "PRAGMA writable_schema=ON; UPDATE sqlite_schema SET rootpage=" +
                    "(SELECT rootpage FROM sqlite_schema WHERE name='t1idx') WHERE type='index'");
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            native.Execute("PRAGMA writable_schema=ON");
            managed.Execute("PRAGMA writable_schema=ON");
            Assert.That(native.Query("SELECT * FROM t1 NOT INDEXED").Rows.Length, Is.EqualTo(1));
            Assert.That(managed.Query("SELECT * FROM t1 NOT INDEXED").Count, Is.EqualTo(1));
            const string sql = "INSERT INTO t1(rowid,w,x,y,z) VALUES(5,10,11,10,NULL)";
            Assert.That(native.Query(sql).ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That(managed.TryExecute(sql), Is.EqualTo(ResultCode.Corrupt));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SiblingIndexesCannotShareARootPage(bool implicitIndexes)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-shared-index-root-" + Guid.NewGuid() + ".db");
        try
        {
            string schema = implicitIndexes ? "CREATE TABLE t(a UNIQUE,b UNIQUE)" :
                "CREATE TABLE t(a,b); CREATE INDEX ia ON t(a); CREATE INDEX ib ON t(b)";
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL; " + schema + "; INSERT INTO t VALUES(1,2);" +
                    "PRAGMA writable_schema=ON; UPDATE sqlite_schema SET rootpage=" +
                    "(SELECT min(rootpage) FROM sqlite_schema WHERE type='index') WHERE type='index'");
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            const string sql = "SELECT * FROM sqlite_schema";
            var expected = native.Query(sql);
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            var actual = Assert.Throws<EngineException>(() => managed.Query(sql))!;
            Assert.That(actual.Code, Is.EqualTo(ResultCode.Corrupt));
            Assert.That(actual.Message, Is.EqualTo(expected.Error));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase("UPDATE t SET x='d' AND y='D' WHERE rowid=2")]
    [TestCase("INSERT INTO t VALUES('d','D')")]
    [TestCase("DELETE FROM t WHERE rowid=2")]
    [TestCase("SELECT y FROM t WHERE x='b'")]
    public void MissingAutomaticIndexIsNotSilentlyRemovedFromTheTableContract(string sql)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-missing-index-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(x PRIMARY KEY,y);" +
                    "INSERT INTO t VALUES('a','A'),('b','B'),('c','C');" +
                    "PRAGMA writable_schema=ON; DELETE FROM sqlite_schema WHERE type='index'");
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            // SQLite keeps the declared index with root 0 until an operation
            // tries to open it. Ordinary table scans remain usable.
            Assert.That(managed.Query("SELECT y FROM t NOT INDEXED ORDER BY rowid")
                .Select(row => row[0].GetText()), Is.EqualTo(new[] { "A", "B", "C" }));
            var expected = native.Query(sql);
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            Assert.That(managed.TryExecute(sql), Is.EqualTo(ResultCode.Corrupt));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase("t", "tbl_name=NULL")]
    [TestCase("t", "tbl_name='other'")]
    [TestCase("t", "type='tabl'")]
    [TestCase("t", "type='view'")]
    [TestCase("t", "name='renamed',tbl_name='renamed'")]
    [TestCase("ix", "tbl_name='other'")]
    [TestCase("ix", "name='renamed'")]
    [TestCase("ix", "type='table'")]
    [TestCase("ix", "type='view'")]
    [TestCase("v", "name='renamed',tbl_name='renamed'")]
    [TestCase("v", "tbl_name='other'")]
    [TestCase("v", "type='table'")]
    [TestCase("tr", "tbl_name='v'")]
    [TestCase("tr", "name='renamed'")]
    [TestCase("tr", "type='view'")]
    public void CatalogIdentityMustAgreeWithPersistedCreateStatement(string name, string mutation)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-schema-identity-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA journal_mode=WAL; CREATE TABLE t(x); CREATE INDEX ix ON t(x);" +
                    "CREATE VIEW v AS SELECT * FROM t; CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END;" +
                    $"PRAGMA writable_schema=ON; UPDATE sqlite_schema SET {mutation} WHERE name='{name}';");
            // Both readers see the same persisted native bytes. A query that
            // never reads table rows must still reject a mismatched catalog.
            using var native = new NativeDatabase(path);
            using var managed = Database.Open(path);
            var expected = native.Query("PRAGMA quick_check");
            Assert.That(expected.ExtendedCode, Is.EqualTo((int)ResultCode.Corrupt));
            var error = Assert.Throws<EngineException>(() => managed.Query("PRAGMA quick_check"))!;
            Assert.That((int)error.Code, Is.EqualTo(expected.ExtendedCode));
            Assert.That(error.Message, Is.EqualTo(expected.Error));
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }
}
