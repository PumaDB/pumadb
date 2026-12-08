using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlMaintenanceOptimizationTests
{
    [TestCase("CREATE TABLE t(a INT)", "b TEXT DEFAULT 'tail'", false)]
    [TestCase("CREATE TABLE t(a INT)", "b INT NOT NULL DEFAULT 7", false)]
    [TestCase("CREATE TABLE t(a INT)", "b AS(a+1)", false)]
    [TestCase("CREATE TABLE t(a INT)", "b INT CHECK(b>5) DEFAULT 3", true)]
    [TestCase("CREATE TABLE t(a INT)", "b AS(NULL) NOT NULL", true)]
    [TestCase("CREATE TABLE t(a INT) STRICT", "b INT DEFAULT 'bad'", true)]
    public void AddedColumnScanGuardRetainsDefaultsAndConstraintFailures(string create, string column, bool fails)
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string setup = create + "; INSERT INTO t VALUES(1),(2)";
        managed.Execute(setup); native.Execute(setup);
        string alter = "ALTER TABLE t ADD COLUMN " + column;
        if (fails)
        {
            Assert.Throws<EngineException>(() => managed.Execute(alter));
            Assert.That(native.Query(alter).ResultCode, Is.Not.Zero);
        }
        else { managed.Execute(alter); native.Execute(alter); }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t ORDER BY a").Rows, managed.Query("SELECT * FROM t ORDER BY a"));
        SqlEngineTests.AssertRows(native.Query("PRAGMA table_xinfo(t)").Rows, managed.Query("PRAGMA table_xinfo(t)"));
    }

    [Test]
    public void DropColumnHandlesOlderShortRecordsAndWithoutRowidStorageOrder()
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string[] statements =
        [
            "CREATE TABLE t(a INT,b TEXT); INSERT INTO t VALUES(1,'old')",
            "ALTER TABLE t ADD COLUMN c TEXT DEFAULT 'tail'",
            "ALTER TABLE t DROP COLUMN c",
            "ALTER TABLE t ADD COLUMN d INT DEFAULT 7",
            "ALTER TABLE t DROP COLUMN b",
            "CREATE TABLE w(a TEXT,b TEXT,c INT PRIMARY KEY) WITHOUT ROWID; INSERT INTO w VALUES('left','remove',9)",
            "ALTER TABLE w DROP COLUMN b"
        ];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM t").Rows, managed.Query("SELECT * FROM t"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM w").Rows, managed.Query("SELECT * FROM w"));
        Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void UnicodeSchemaRewritesPreserveUnrelatedDefinitionsAndStringLiterals()
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        string[] statements =
        [
            "CREATE TABLE \"源表\"(\"旧列\" TEXT, id INTEGER PRIMARY KEY)",
            "CREATE TABLE unrelated(v TEXT DEFAULT '源表 旧列')",
            "CREATE VIEW shown AS SELECT \"旧列\",'旧列' AS literal FROM \"源表\"",
            "INSERT INTO \"源表\" VALUES('payload',1)"
        ];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        string before = managed.Query("SELECT sql FROM sqlite_schema WHERE name='unrelated'")[0][0].GetText();
        string[] changes =
        [
            "ALTER TABLE \"源表\" RENAME COLUMN \"旧列\" TO \"新列\"",
            "ALTER TABLE \"源表\" RENAME TO \"新表\""
        ];
        foreach (string sql in changes) { managed.Execute(sql); native.Execute(sql); }
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM shown").Rows, managed.Query("SELECT * FROM shown"));
        Assert.That(managed.Query("SELECT sql FROM sqlite_schema WHERE name='unrelated'")[0][0].GetText(), Is.EqualTo(before));
        managed.Execute("INSERT INTO unrelated DEFAULT VALUES"); native.Execute("INSERT INTO unrelated DEFAULT VALUES");
        SqlEngineTests.AssertRows(native.Query("SELECT v FROM unrelated").Rows, managed.Query("SELECT v FROM unrelated"));
        Assert.That(managed.Query("SELECT v FROM unrelated")[0][0].GetText(), Is.EqualTo("源表 旧列"));
    }

    [Test]
    public void SchemaRowidAllocationSurvivesManyEntriesAndDeletingTheLastEntry()
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        for (int i = 0; i < 32; i++)
        {
            string sql = $"CREATE TABLE t{i}(id INTEGER PRIMARY KEY,value TEXT UNIQUE)";
            managed.Execute(sql); native.Execute(sql);
        }
        const string tail = "DROP TABLE t31; CREATE TABLE tail(value INT); CREATE INDEX tail_index ON tail(value)";
        managed.Execute(tail); native.Execute(tail);
        SqlEngineTests.AssertRows(native.Query("SELECT rowid,type,name,tbl_name FROM sqlite_schema ORDER BY rowid").Rows,
            managed.Query("SELECT rowid,type,name,tbl_name FROM sqlite_schema ORDER BY rowid"));
    }

    [TestCase("BLOB", "x'00fffe8001020304'", "00FFFE8001020304")]
    [TestCase("TEXT", "CAST(x'efbbbf610062ff' AS TEXT)", "EFBBBF610062FF")]
    public void BlobBuffersRemainOwnedAcrossWritesReadsReopenAndTransientRangeFailure(string type, string literal, string hex)
    {
        using var database = Database.Open(":memory:");
        database.Execute($"CREATE TABLE t(id INTEGER PRIMARY KEY,v {type}); INSERT INTO t VALUES(1,{literal}),(2,{literal})");
        byte[] original = Convert.FromHexString(hex);
        SqlValue snapshot = database.Query("SELECT v FROM t WHERE id=1")[0][0];
        byte[] expected = original.ToArray();
        using (BlobHandle blob = database.OpenBlob("t", "v", 1, writable: true))
        {
            byte[] first = blob.ReadAll(); first[0] ^= 255;
            Assert.That(blob.ReadAll(), Is.EqualTo(original));
            byte[] input = [9, 8]; blob.Write(1, input); input[0] = 77;
            expected[1] = 9; expected[2] = 8;
            Assert.Throws<EngineException>(() => blob.Write(blob.Length - 1, [3, 4]));
            Assert.That(blob.ReadAll(), Is.EqualTo(expected));
            blob.Write(blob.Length - 1, [6]); expected[^1] = 6;
            Assert.That(blob.ReadAll(), Is.EqualTo(expected));
            Assert.That(snapshot.Bytes.ToArray(), Is.EqualTo(original));
            blob.Reopen(2); Assert.That(blob.ReadAll(), Is.EqualTo(original));
            blob.Reopen(1); Assert.That(blob.ReadAll(), Is.EqualTo(expected));
        }
        SqlValue stored = database.Query("SELECT v FROM t WHERE id=1")[0][0];
        Assert.That(stored.Type, Is.EqualTo(type == "TEXT" ? StorageClass.Text : StorageClass.Blob));
        Assert.That(stored.Bytes.ToArray(), Is.EqualTo(expected));
        using var readOnly = database.OpenBlob("t", "v", 1);
        Assert.That(Assert.Throws<EngineException>(() => readOnly.Write(0, [1]))!.Code, Is.EqualTo(ResultCode.ReadOnly));
        Assert.That(readOnly.ReadAll(), Is.EqualTo(expected));
    }

    [Test]
    public void FailedStagedBlobWriteRequiresRollbackAndAllowsFreshRetry()
    {
        var vfs = new MemoryVfs();
        using var database = Database.Open("/blob-failure.db", new()
        {
            Vfs = vfs,
            Storage = new() { PageSize = 512, CachePages = 2, UndoMemoryBytes = 0, Durability = Durability.Normal, AutoCheckpointPages = 0, CheckpointOnClose = false }
        });
        database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(16000)); BEGIN");
        SqlValue snapshot = database.Query("SELECT b FROM t")[0][0];
        using (BlobHandle blob = database.OpenBlob("t", "b", 1, writable: true))
        {
            // Blob.Write stages page versions in UndoStore; cache eviction alone
            // does not spill WAL frames. A zero undo-memory budget guarantees
            // the first replacement page reaches private scratch I/O here.
            vfs.ClearOperations(); vfs.EnqueueFault(new(VfsOperationKind.Write));
            Assert.Throws<VfsException>(() => blob.Write(7000, [7, 8, 9]));
            vfs.ClearFaults();
            VfsOperation write = vfs.Operations.Single(operation => operation.Kind == VfsOperationKind.Write);
            Assert.That(write.Path, Does.StartWith(System.IO.Path.GetFullPath("/blob-failure.db-puma-undo-")));
            Assert.That(snapshot.Bytes.ToArray(), Is.EqualTo(new byte[16000]));
            Assert.That(Assert.Throws<EngineException>(() => blob.ReadAll())!.Code, Is.EqualTo(ResultCode.AbortRollback));
            database.Execute("ROLLBACK");
            // Rollback keeps the writer cursor's extended error, as verified
            // against sqlite3_blob_read in M20BlobRollbackTests.
            Assert.That(Assert.Throws<EngineException>(() => blob.ReadAll())!.Code, Is.EqualTo(ResultCode.AbortRollback));
        }
        Assert.That(database.Query("SELECT b FROM t")[0][0].Bytes.ToArray(), Is.EqualTo(new byte[16000]));
        using (BlobHandle retry = database.OpenBlob("t", "b", 1, writable: true)) retry.Write(7000, [7, 8, 9]);
        using var result = database.OpenBlob("t", "b", 1);
        byte[] expected = new byte[16000]; expected[7000] = 7; expected[7001] = 8; expected[7002] = 9;
        Assert.That(result.ReadAll(), Is.EqualTo(expected));
    }

    [Test]
    public void SerializedLargeImageContainsOnlySnapshotBytesAndOwnsItsStorage()
    {
        using var database = Database.Open(":memory:");
        database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(131072))");
        byte[] image = database.Serialize();
        Assert.That(database.Serialize(), Is.EqualTo(image));
        using var clone = Database.Deserialize(image, readOnly: true);
        Array.Fill(image, (byte)255);
        Assert.That(clone.Query("SELECT length(b),hex(substr(b,65530,16)) FROM t")[0][0].Integer, Is.EqualTo(131072));
        Assert.That(clone.Query("SELECT hex(substr(b,65530,16)) FROM t")[0][0].GetText(), Is.EqualTo(new string('0', 32)));
        Assert.That(Assert.Throws<EngineException>(() => clone.Execute("DELETE FROM t"))!.PrimaryCode, Is.EqualTo(ResultCode.ReadOnly));
    }
}
