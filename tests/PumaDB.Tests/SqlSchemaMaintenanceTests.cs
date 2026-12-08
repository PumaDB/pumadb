using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Schema;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class SqlSchemaMaintenanceTests
{
    private static DatabaseOptions Options(IVfs? vfs = null) => new() { Vfs = vfs, Storage = new() { Durability = Durability.Normal, AutoCheckpointPages = 0 } };
    private static void Equivalent(Database managed, NativeDatabase native, string query)
    {
        IReadOnlyList<SqlValue[]> actual = managed.Query(query); NativeResult expected = native.Query(query);
        Assert.That(expected.ResultCode, Is.EqualTo(0), expected.Error); Assert.That(actual.Count, Is.EqualTo(expected.Rows.Length), query);
        for (int r = 0; r < actual.Count; r++)
        {
            Assert.That(actual[r].Length, Is.EqualTo(expected.Rows[r].Length));
            for (int c = 0; c < actual[r].Length; c++)
            {
                SqlValue value = actual[r][c]; NativeValue target = expected.Rows[r][c];
                Assert.That(value.Type, Is.EqualTo(target.StorageClass switch { 1 => StorageClass.Integer, 2 => StorageClass.Real, 3 => StorageClass.Text, 4 => StorageClass.Blob, _ => StorageClass.Null }), query);
                if (value.Type == StorageClass.Integer) Assert.That(value.Integer, Is.EqualTo(target.Integer));
                else if (value.Type == StorageClass.Real) Assert.That(value.Real, Is.EqualTo(target.Real));
                else if (value.Type == StorageClass.Text) Assert.That(value.GetText(), Is.EqualTo(target.Text));
                else if (value.Type == StorageClass.Blob) Assert.That(value.Bytes.ToArray(), Is.EqualTo(target.Blob));
            }
        }
    }

    [Test]
    public void SchemaAlterDefaultsConstraintsAndRenameMatchNative()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string[] statements = [
            "CREATE TABLE t(id INTEGER PRIMARY KEY,a TEXT DEFAULT abc,b INT DEFAULT (3+4),CONSTRAINT positive CHECK(b>0))",
            "INSERT INTO t(id) VALUES(1)",
            "ALTER TABLE t ADD COLUMN c TEXT NOT NULL DEFAULT 'value'",
            "ALTER TABLE t RENAME COLUMN a TO title",
            "ALTER TABLE t RENAME TO renamed",
            "ALTER TABLE renamed ADD CONSTRAINT minimum CHECK(b>=7)",
            "ALTER TABLE renamed DROP CONSTRAINT positive",
            "ALTER TABLE renamed ALTER COLUMN title SET NOT NULL",
            "ALTER TABLE renamed ALTER COLUMN title DROP NOT NULL",
            "ALTER TABLE renamed DROP COLUMN c"
        ];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        Equivalent(managed, native, "SELECT id,title,b FROM renamed ORDER BY id");
        Equivalent(managed, native, "PRAGMA table_info(renamed)");
        Assert.That(Assert.Throws<EngineException>(() => managed.Execute("INSERT INTO renamed VALUES(2,'x',5)"))!.Code, Is.EqualTo(ResultCode.ConstraintCheck));
        Assert.That(managed.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void AlterViolationsRollBackSchemaAndRows()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(a INT,b TEXT); INSERT INTO t VALUES(1,NULL)");
        string before = database.Query("SELECT sql FROM sqlite_schema WHERE name='t'")[0][0].GetText();
        Assert.That(Assert.Throws<EngineException>(() => database.Execute("ALTER TABLE t ALTER COLUMN b SET NOT NULL"))!.PrimaryCode, Is.EqualTo(ResultCode.Constraint));
        Assert.That(database.Query("SELECT sql FROM sqlite_schema WHERE name='t'")[0][0].GetText(), Is.EqualTo(before));
        Assert.Throws<EngineException>(() => database.Execute("ALTER TABLE t ADD CHECK(a>5)"));
        Assert.That(database.Query("SELECT a,b FROM t")[0][1].Type, Is.EqualTo(StorageClass.Null));
        database.Execute("ALTER TABLE t ADD COLUMN c AS(a+1); ALTER TABLE t DROP COLUMN b");
        Assert.That(database.Query("SELECT a,c FROM t")[0].Select(v => v.Integer), Is.EqualTo(new long[] { 1, 2 }));
    }

    [Test]
    public void ManagedDdlRoundTripsThroughNativeWithIndexesViewsTriggersAndWithoutRowid()
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-sql-schema-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var database = Database.Open(path, Options()))
            {
                database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT,v TEXT UNIQUE,n INT DEFAULT 0); CREATE INDEX ix ON t(n DESC,id) WHERE n>=0; CREATE TABLE w(v TEXT UNIQUE,a INT,b TEXT COLLATE NOCASE,PRIMARY KEY(b DESC,a)) WITHOUT ROWID; CREATE VIEW view_t AS SELECT id,v FROM t; CREATE TRIGGER tr AFTER INSERT ON t BEGIN UPDATE t SET n=n+1 WHERE id=new.id; END; INSERT INTO t(v) VALUES('one'),('two'); INSERT INTO w VALUES('payload',4,'Key');");
                database.Execute("ALTER TABLE t RENAME TO renamed; ALTER TABLE renamed RENAME COLUMN v TO value;");
                Assert.That(database.Query("SELECT value FROM view_t ORDER BY id").Count, Is.EqualTo(2));
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT value,n FROM renamed ORDER BY id").Rows.Select(r => r[0].Text), Is.EqualTo(new[] { "one", "two" }));
                Assert.That(native.Query("SELECT value FROM view_t ORDER BY id").Rows.Length, Is.EqualTo(2));
                native.Execute("INSERT INTO renamed(value) VALUES('native'); UPDATE w SET v='changed' WHERE a=4;");
            }
            using (var database = Database.Open(path, Options()))
            {
                Assert.That(database.Query("SELECT value,n FROM renamed WHERE id=3")[0][1].Integer, Is.EqualTo(1));
                Assert.That(database.Query("SELECT v FROM w")[0][0].GetText(), Is.EqualTo("changed"));
                database.Execute("DROP TRIGGER tr; DROP INDEX ix; DROP VIEW view_t; DROP TABLE renamed;");
            }
            using (var native = new NativeDatabase(path)) Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void CreateAsSelectTempAttachAndReindexPersistCorrectRows()
    {
        using var database = Database.Open(":memory:", Options());
        database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT); INSERT INTO t VALUES(1,'a'),(2,'b'); CREATE TABLE copied AS SELECT id,v FROM t; CREATE TEMP TABLE temp_t(a); INSERT INTO temp_t VALUES(9); ATTACH ':memory:' AS other; CREATE TABLE other.t(v INT); INSERT INTO other.t VALUES(17); CREATE INDEX ix ON copied(v); REINDEX ix;");
        Assert.That(database.Query("SELECT id,v FROM copied ORDER BY id").Count, Is.EqualTo(2));
        Assert.That(database.Query("SELECT a FROM temp_t")[0][0].Integer, Is.EqualTo(9));
        Assert.That(database.Query("SELECT v FROM other.t")[0][0].Integer, Is.EqualTo(17));
        database.Execute("DETACH other");
    }

    [Test]
    public void BlobWritesRetainTransactionExpireOnRowMutationAndHonorChildLifetime()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB,v INT); INSERT INTO t VALUES(1,x'0001020304',0),(2,x'aabb',0)");
        using (BlobHandle blob = database.OpenBlob("t", "b", 1, writable: true))
        {
            Assert.That(database.TryClose(), Is.EqualTo(ResultCode.Busy)); blob.Write(1, [9, 8]);
            Assert.That(blob.ReadAll(), Is.EqualTo(new byte[] { 0, 9, 8, 3, 4 }));
            Assert.Throws<EngineException>(() => blob.Write(4, [1, 2]));
            database.Execute("UPDATE t SET v=1 WHERE id=2"); Assert.That(blob.Length, Is.EqualTo(5));
        }
        Assert.That(database.Query("SELECT b FROM t WHERE id=1")[0][0].Bytes.ToArray(), Is.EqualTo(new byte[] { 0, 9, 8, 3, 4 }));
        using (BlobHandle blob = database.OpenBlob("t", "b", 1))
        {
            database.Execute("UPDATE t SET v=1 WHERE id=1");
            Assert.That(Assert.Throws<EngineException>(() => blob.ReadAll())!.Code, Is.EqualTo(ResultCode.Abort));
            Assert.That(Assert.Throws<EngineException>(() => blob.Reopen(2))!.Code, Is.EqualTo(ResultCode.Abort));
        }
        using (BlobHandle blob = database.OpenBlob("t", "b", 1)) { blob.Reopen(2); Assert.That(blob.ReadAll(), Is.EqualTo(new byte[] { 0xaa, 0xbb })); }
        database.Execute("CREATE INDEX ix ON t(b)"); Assert.Throws<EngineException>(() => database.OpenBlob("t", "b", 1, writable: true));
    }

    [Test]
    public void BackupHandlesConcurrentWriterAndDestinationFaultWithoutPublishingPartialImage()
    {
        var sourceVfs = new MemoryVfs(); var destinationVfs = new MemoryVfs();
        using var source = Database.Open("/source.db", Options(sourceVfs)); source.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(12000))");
        using var writer = Database.Open("/source.db", Options(sourceVfs));
        using var destination = Database.Open("/destination.db", Options(destinationVfs)); destination.Execute("CREATE TABLE old(v); INSERT INTO old VALUES(7)");
        using (BackupSession backup = source.BeginBackup(destination))
        {
            Assert.That(backup.Step(1), Is.EqualTo(ResultCode.Ok)); Assert.That(destination.Prepare("SELECT 1").Code, Is.EqualTo(ResultCode.Busy));
            writer.Execute("INSERT INTO t VALUES(2,x'1234')"); Assert.That(backup.Step(), Is.EqualTo(ResultCode.Done));
        }
        Assert.That(destination.Query("SELECT id FROM t").Count, Is.EqualTo(1));
        using (BackupSession backup = source.BeginBackup(destination))
        {
            destinationVfs.EnqueueFault(new(VfsOperationKind.Write, Path: "/destination.db-wal"));
            Assert.Throws<VfsException>(() => backup.Step()); destinationVfs.ClearFaults();
        }
        Assert.That(destination.Query("SELECT id FROM t").Count, Is.EqualTo(1));
        source.BackupTo(destination); Assert.That(destination.Query("SELECT id FROM t ORDER BY id").Count, Is.EqualTo(2));
    }

    [Test]
    public void SerializeCloneAndVacuumIntoProduceIndependentNativeReadableDatabases()
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-vacuum-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT); INSERT INTO t VALUES(1,'one'),(2,'two'); DELETE FROM t WHERE id=2");
            byte[] bytes = database.Serialize(); using (var clone = Database.Deserialize(bytes))
            { Array.Fill(bytes, (byte)0); clone.Execute("INSERT INTO t VALUES(3,'three')"); Assert.That(database.Query("SELECT id FROM t").Count, Is.EqualTo(1)); }
            database.Execute("VACUUM; VACUUM INTO '" + path.Replace("'", "''", StringComparison.Ordinal) + "'");
            using var native = new NativeDatabase(path); Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(native.Query("SELECT v FROM t").Rows[0][0].Text, Is.EqualTo("one"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void VacuumIntoCreatesWritableOutputFromReadOnlySource()
    {
        var vfs = new MemoryVfs();
        using (var setup = Database.Open("/source", new() { Vfs = vfs }))
            setup.Execute("CREATE TABLE t(id PRIMARY KEY,v);INSERT INTO t VALUES(1,'one'),(2,'two')");
        using var source = Database.Open("/source", new()
        {
            Vfs = vfs, Storage = new() { ReadOnly = true, Create = false }
        });
        source.Execute("VACUUM INTO '/copy'");
        using var copy = Database.Open("/copy", new() { Vfs = vfs });
        Assert.That(copy.Query("SELECT group_concat(v) FROM t")[0][0].GetText(), Is.EqualTo("one,two"));
        copy.Execute("INSERT INTO t VALUES(3,'three')");
        Assert.That(copy.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        Assert.That(source.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
    }

    [TestCase("NORMAL"), TestCase("FULL")]
    public void VacuumIntoInheritsCurrentSyncPolicy(string mode)
    {
        var vfs = new MemoryVfs();
        using var db = Database.Open("/source", new() { Vfs = vfs });
        db.Execute($"CREATE TABLE t(v);INSERT INTO t VALUES(1);PRAGMA synchronous={mode};PRAGMA fullfsync=ON");
        vfs.ClearOperations();
        db.Execute("VACUUM INTO '/copy'");
        string outputPath = Path.GetFullPath("/copy");
        var syncs = vfs.Operations.Where(op => op.Kind == VfsOperationKind.Sync && op.Path.StartsWith(outputPath, StringComparison.Ordinal)).ToArray();
        Assert.That(syncs, Is.Not.Empty);
        Assert.That(syncs.All(op => op.FullSync), Is.True, "Current fullfsync applies to both the commit and output checkpoint");
    }

    [Test]
    public void VacuumTempLeavesItsExistingPageLayoutUnchanged()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE TEMP TABLE t(v);WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<32) INSERT INTO t SELECT zeroblob(3000) FROM n;DELETE FROM t WHERE rowid%2=0";
        db.Execute(setup); native.Execute(setup);
        long before = db.Query("PRAGMA temp.page_count")[0][0].Integer;
        long nativeBefore = native.Query("PRAGMA temp.page_count").Rows[0][0].Integer;
        db.Execute("VACUUM temp"); native.Execute("VACUUM temp");
        Assert.That(db.Query("PRAGMA temp.page_count")[0][0].Integer, Is.EqualTo(before));
        Assert.That(native.Query("PRAGMA temp.page_count").Rows[0][0].Integer, Is.EqualTo(nativeBefore));
        Equivalent(db, native, "SELECT count(*),sum(length(v)) FROM t");
    }

    [TestCase(false, false), TestCase(true, false), TestCase(false, true), TestCase(true, true)]
    public void VacuumReordersCustomCollationKeys(bool withoutRowid, bool into)
    {
        var vfs = new MemoryVfs();
        using var db = Database.Open("/source", Options(vfs));
        bool reverse = false;
        using var registration = db.RegisterCollation("cmp", (a, b) => reverse ? b.SequenceCompareTo(a) : a.SequenceCompareTo(b));
        db.Execute("CREATE TABLE t(x PRIMARY KEY COLLATE cmp,y)" + (withoutRowid ? " WITHOUT ROWID" : "") +
            ";CREATE INDEX ty ON t(y,x COLLATE cmp);INSERT INTO t VALUES('i','one'),('ii','one'),('iii','one')");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        reverse = true;
        db.Execute(into ? "VACUUM INTO '/copy'" : "VACUUM");
        using var copy = into ? Database.Open("/copy", Options(vfs)) : null;
        using var copyCollation = copy?.RegisterCollation("cmp", (a, b) => b.SequenceCompareTo(a));
        var result = copy ?? db;
        Assert.That(result.Query("PRAGMA integrity_check").Select(r => r[0].GetText()), Is.EqualTo(new[] { "ok" }));
        Assert.That(result.Query("SELECT x FROM t ORDER BY x").Select(r => r[0].GetText()), Is.EqualTo(new[] { "iii", "ii", "i" }));
        Assert.That(result.Query("SELECT x FROM t INDEXED BY ty WHERE y='one' ORDER BY y,x").Select(r => r[0].GetText()),
            Is.EqualTo(new[] { "iii", "ii", "i" }));
    }

    [TestCase(false), TestCase(true)]
    public void VacuumOmitsSequenceWhenNoAutoincrementTableRemains(bool into)
    {
        var vfs = new MemoryVfs();
        using var db = Database.Open("/source", Options(vfs));
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT);DROP TABLE t");
        Assert.That(db.Query("SELECT count(*) FROM sqlite_schema WHERE name='sqlite_sequence'")[0][0].Integer, Is.EqualTo(1));
        db.Execute(into ? "VACUUM INTO '/copy'" : "VACUUM");
        using var copy = into ? Database.Open("/copy", Options(vfs)) : null;
        var result = copy ?? db;
        Assert.That(result.Query("SELECT count(*) FROM sqlite_schema")[0][0].Integer, Is.Zero);
        Assert.That(result.Query("PRAGMA page_count")[0][0].Integer, Is.EqualTo(1));
        Assert.That(result.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void BackupRestartsAfterSourceConnectionWritesAndNeverRollsBackItsUserTransaction()
    {
        using var nativeSource = new PumaDB.Tests.Native.NativeDatabase();
        using var nativeDestination = new PumaDB.Tests.Native.NativeDatabase();
        nativeSource.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(12000))");
        int nativeBusy = nativeSource.BackupWithSourceMutation(nativeDestination, "BEGIN; INSERT INTO t VALUES(3,x'1234')");
        Assert.That(nativeBusy, Is.EqualTo((int)ResultCode.Busy));
        nativeSource.Execute("ROLLBACK");
        using var source = Database.Open(":memory:", Options()); using var destination = Database.Open(":memory:", Options());
        source.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(12000))");
        using (BackupSession backup = source.BeginBackup(destination))
        {
            Assert.That(backup.Step(1), Is.EqualTo(ResultCode.Ok));
            source.Execute("UPDATE t SET b=zeroblob(24000) WHERE id=1; INSERT INTO t VALUES(2,zeroblob(9000))");
            Assert.That(backup.Step(), Is.EqualTo(ResultCode.Done));
        }
        Assert.That(destination.Query("SELECT length(b) FROM t ORDER BY id").Select(r => r[0].Integer), Is.EqualTo(new long[] { 24000, 9000 }));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        using (BackupSession backup = source.BeginBackup(destination))
        {
            backup.Step(1); source.Execute("BEGIN; INSERT INTO t VALUES(3,x'1234')");
            Assert.That((int)backup.Step(), Is.EqualTo(nativeBusy));
        }
        Assert.That(source.AutoCommit, Is.False); source.Execute("COMMIT");
        Assert.That(source.Query("SELECT id FROM t").Count, Is.EqualTo(3));
    }

    [Test]
    public void MultipleWritableBlobsCloseInEitherOrderAndFailedOpenKeepsEarlierWrites()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,x'0000'),(2,x'0000')");
        BlobHandle first = database.OpenBlob("t", "b", 1, writable: true); using BlobHandle second = database.OpenBlob("t", "b", 2, writable: true);
        first.Write(0, [1]); second.Write(1, [2]);
        Assert.Throws<EngineException>(() => database.OpenBlob("t", "b", 9, writable: true));
        first.Dispose(); second.Write(0, [3]); second.Dispose();
        Assert.That(database.Query("SELECT b FROM t ORDER BY id").Select(r => Convert.ToHexString(r[0].Bytes)), Is.EqualTo(new[] { "0100", "0302" }));
    }

    [Test]
    public void IntegrityCheckFindsIndexDisagreementAndLogicalConstraintCorruption()
    {
        using var database = Database.Open(":memory:", Options());
        database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT NOT NULL,n INT CHECK(n>0)); CREATE UNIQUE INDEX ix ON t(v); INSERT INTO t VALUES(1,'one',1),(2,'two',2)");
        DatabaseSchema schema = database.Main; TableDefinition table = schema.Catalog.Tables["t"];
        schema.Tree.ReplaceIndex(schema.Catalog.Indexes["ix"].RootPage, []); schema.Pager.Commit();
        Assert.That(database.Query("PRAGMA integrity_check").Select(r => r[0].GetText()), Has.Some.Contains("index ix"));
        // pragma.c still compares table/index entry counts in quick_check;
        // only the per-row index probes are omitted.
        Assert.That(database.Query("PRAGMA quick_check")[0][0].GetText(), Is.EqualTo("wrong # of entries in index ix"));
        schema.Tree.UpsertTable(table.RootPage, 1, RecordCodec.Encode([SqlValue.Null, SqlValue.Null, SqlValue.FromInteger(-1)])); schema.Pager.Commit();
        Assert.That(database.Query("PRAGMA quick_check").Select(r => r[0].GetText()), Has.Some.Contains("NULL value"));
    }

    [Test]
    public void RenameKeepsForeignParentAndTriggerTargetColumnsWhileChangingNewOldReferences()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string[] sql = [
            "CREATE TABLE p(a INT PRIMARY KEY)", "CREATE TABLE log(a INT)",
            "CREATE TABLE t(a INT REFERENCES p(a))", "INSERT INTO p VALUES(4)",
            "CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO log(a) VALUES(new.a); END",
            "ALTER TABLE t RENAME COLUMN a TO renamed", "INSERT INTO t VALUES(4)"
        ];
        foreach (string statement in sql) { managed.Execute(statement); native.Execute(statement); }
        Equivalent(managed, native, "SELECT a FROM log"); Equivalent(managed, native, "SELECT renamed FROM t");
        Assert.That(managed.Main.Catalog.Tables["t"].ForeignKeys[0].ParentColumns, Is.EqualTo(new[] { "a" }));
    }

    [Test]
    public void IndexesInheritColumnCollationUnlessExplicitlyOverridden()
    {
        using var database = Database.Open(":memory:", Options());
        database.Execute("CREATE TABLE t(a TEXT COLLATE NOCASE, b TEXT COLLATE NOCASE, UNIQUE(b COLLATE BINARY)); CREATE UNIQUE INDEX ix ON t(a); INSERT INTO t VALUES('one','same'),('two','SAME')");
        Assert.That(Assert.Throws<EngineException>(() => database.Execute("INSERT INTO t VALUES('ONE','different')"))!.Code, Is.EqualTo(ResultCode.ConstraintUnique));
        Assert.That(database.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [Test]
    public void TemporaryTriggersAndAttachedTriggerSchemasMatchNativeResolution()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string[] statements = [
            "CREATE TABLE t(a INT)", "CREATE TABLE log(v INT)", "CREATE TEMP TABLE log(v INT)",
            "CREATE TRIGGER local AFTER INSERT ON t BEGIN INSERT INTO log VALUES(new.a); END",
            "CREATE TEMP TRIGGER temporary AFTER INSERT ON main.t BEGIN INSERT INTO log VALUES(new.a+10); END",
            "INSERT INTO main.t VALUES(2)", "ALTER TABLE main.t RENAME COLUMN a TO renamed", "ALTER TABLE main.t RENAME TO moved", "INSERT INTO main.moved VALUES(3)",
            "ATTACH ':memory:' AS other", "CREATE TABLE other.t(v INT)", "CREATE TABLE other.log(v INT)",
            "CREATE TRIGGER other.tr AFTER INSERT ON t BEGIN INSERT INTO log VALUES(new.v); END", "INSERT INTO other.t VALUES(8)"
        ];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        Equivalent(managed, native, "SELECT v FROM main.log ORDER BY v"); Equivalent(managed, native, "SELECT v FROM temp.log ORDER BY v"); Equivalent(managed, native, "SELECT v FROM other.log ORDER BY v");
        managed.Execute("DROP TABLE main.moved"); native.Execute("DROP TABLE main.moved");
        Equivalent(managed, native, "SELECT name FROM temp.sqlite_schema WHERE type='trigger'");
    }

    [Test]
    public void RenamePreservesViewAliasesAndBareTextDefaults()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string[] statements = ["CREATE TABLE t(a TEXT DEFAULT a)", "CREATE VIEW v AS SELECT t.a AS a FROM t AS t", "ALTER TABLE t RENAME COLUMN a TO b", "ALTER TABLE t RENAME TO renamed", "INSERT INTO renamed DEFAULT VALUES"];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        Equivalent(managed, native, "SELECT a FROM v"); Equivalent(managed, native, "SELECT b FROM renamed");
    }

    [Test]
    public void DropTableRunsForeignKeyActionsWithoutRunningItsDeleteTriggers()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string[] statements = ["PRAGMA foreign_keys=ON", "CREATE TABLE p(id INTEGER PRIMARY KEY)", "CREATE TABLE c(id REFERENCES p ON DELETE CASCADE)", "CREATE TABLE log(v)", "CREATE TRIGGER tr AFTER DELETE ON p BEGIN INSERT INTO log VALUES(old.id); END", "INSERT INTO p VALUES(1)", "INSERT INTO c VALUES(1)", "DROP TABLE p"];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        Equivalent(managed, native, "SELECT * FROM c"); Equivalent(managed, native, "SELECT * FROM log");
        managed.Execute("CREATE TABLE p(id INTEGER PRIMARY KEY); INSERT INTO p VALUES(2); INSERT INTO c VALUES(2); BEGIN; DROP TABLE p; ROLLBACK");
        Assert.That(managed.Query("SELECT id FROM p")[0][0].Integer, Is.EqualTo(2)); Assert.That(managed.Query("SELECT id FROM c")[0][0].Integer, Is.EqualTo(2));
    }

    [Test]
    public void CreateAsSelectPreservesExpressionAffinityAndBindsValues()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v VARCHAR(20),n DOUBLE); INSERT INTO t VALUES(1,'text',1); CREATE TABLE copied AS SELECT id,v,n,CAST(id AS NUMERIC) AS casted FROM t";
        managed.Execute(setup); native.Execute(setup);
        Equivalent(managed, native, "PRAGMA table_info(copied)"); Equivalent(managed, native, "SELECT * FROM copied");
        using Statement statement = managed.Prepare("CREATE TABLE bound AS SELECT ?1 AS value").Statement!;
        statement.BindText(1, "bound"); Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(managed.Query("SELECT value FROM bound")[0][0].GetText(), Is.EqualTo("bound"));
    }

    [Test]
    public void VacuumIntoAcceptsBoundFilename()
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-bound-vacuum-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(v); INSERT INTO t VALUES(7)");
            using Statement statement = database.Prepare("VACUUM INTO ?1").Statement!; statement.BindText(1, path);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            using var native = new NativeDatabase(path); Assert.That(native.Query("SELECT v FROM t").Rows[0][0].Integer, Is.EqualTo(7));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void RenameColumnOnlyChangesItsOwnQualifiedViewReferencesAndRejectsAmbiguousBindings()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        string[] statements = ["CREATE TABLE t(a INT)", "CREATE TABLE p(a INT)", "INSERT INTO t VALUES(1)", "INSERT INTO p VALUES(1)", "CREATE VIEW v AS SELECT x.a AS one,p.a AS two FROM t AS x JOIN p ON x.a=p.a", "ALTER TABLE t RENAME COLUMN a TO b"];
        foreach (string sql in statements) { managed.Execute(sql); native.Execute(sql); }
        Equivalent(managed, native, "SELECT one,two FROM v");
        managed.Execute("CREATE VIEW bad AS SELECT a FROM p JOIN p AS other ON p.a=other.a");
        string before = managed.Query("SELECT sql FROM sqlite_schema WHERE name='p'")[0][0].GetText();
        Assert.Throws<EngineException>(() => managed.Execute("ALTER TABLE p RENAME COLUMN a TO renamed"));
        Assert.That(managed.Query("SELECT sql FROM sqlite_schema WHERE name='p'")[0][0].GetText(), Is.EqualTo(before));
    }

    [Test]
    public void RollbackExpiresWritableBlobsAndTheirCloseDoesNotResurrectTransaction()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,x'0000'); BEGIN");
        BlobHandle first = database.OpenBlob("t", "b", 1, writable: true); first.Write(0, [9]);
        database.Execute("ROLLBACK");
        // The native differential in M20BlobRollbackTests confirms that both
        // I/O and the first failed reopen retain SQLITE_ABORT_ROLLBACK.
        Assert.That(Assert.Throws<EngineException>(() => first.ReadAll())!.Code, Is.EqualTo(ResultCode.AbortRollback));
        Assert.That(Assert.Throws<EngineException>(() => first.Reopen(1))!.Code, Is.EqualTo(ResultCode.AbortRollback));
        Assert.DoesNotThrow(first.Dispose); Assert.That(database.AutoCommit, Is.True);
        Assert.That(Convert.ToHexString(database.Query("SELECT b FROM t")[0][0].Bytes), Is.EqualTo("0000"));
        database.Execute("BEGIN"); _ = database.Serialize(); Assert.That(database.AutoCommit, Is.False); database.Execute("ROLLBACK");
        using var stale = database.OpenBlob("t", "b", 1, writable: true);
        database.Execute("BEGIN; ROLLBACK");
        using (var current = database.OpenBlob("t", "b", 1, writable: true)) current.Write(1, [8]);
        Assert.That(database.GetTransactionState(), Is.EqualTo(TransactionState.None));
        Assert.DoesNotThrow(stale.Dispose);
        Assert.That(Convert.ToHexString(database.Query("SELECT b FROM t")[0][0].Bytes), Is.EqualTo("0008"));
    }

    [Test]
    public void PersistentViewsRejectCrossSchemaReferencesAndCtasAcceptsRowidAffinity()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("ATTACH ':memory:' AS other; CREATE TABLE other.t(a INT); CREATE TABLE t(a INT); INSERT INTO t VALUES(4)");
        Assert.Throws<EngineException>(() => database.Execute("CREATE VIEW bad AS SELECT * FROM other.t"));
        Assert.Throws<EngineException>(() => database.Execute("CREATE VIEW bad AS SELECT * FROM t, other.t"));
        Assert.Throws<EngineException>(() => database.Execute("CREATE VIEW bad AS SELECT * FROM (t, other.t)"));
        database.Execute("CREATE TEMP VIEW allowed AS SELECT * FROM other.t; CREATE TABLE copied AS SELECT rowid,a FROM t");
        Assert.That(database.Query("PRAGMA table_info(copied)")[0][2].GetText(), Is.EqualTo("INT"));
    }

    [TestCase(true), TestCase(false)]
    public void OverlappingReturningStatementsCommitWhenTheirLastHandleFinishes(bool olderFirst)
    {
        var fs = new MemoryVfs(); var options = Options(fs);
        using var database = Database.Open("/returning", options); database.Execute("CREATE TABLE t(a INTEGER PRIMARY KEY)");
        using var reader = Database.Open("/returning", options);
        using var first = database.Prepare("INSERT INTO t VALUES(1),(2) RETURNING a").Statement!;
        using var second = database.Prepare("INSERT INTO t VALUES(3),(4) RETURNING a").Statement!;
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(second.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That((olderFirst ? first : second).Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(database.GetTransactionState(), Is.EqualTo(TransactionState.Write));
        Assert.That(reader.Query("SELECT count(*) FROM t")[0][0].Integer, Is.Zero);
        Assert.That((olderFirst ? second : first).Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(database.GetTransactionState(), Is.EqualTo(TransactionState.None));
        Assert.That(reader.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(4));
    }

    [TestCase(true), TestCase(false)]
    public void ReturningAndWritableBlobCanFinishInEitherOrder(bool blobFirst)
    {
        var fs = new MemoryVfs(); var options = Options(fs);
        using var database = Database.Open("/blob-returning", options); database.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,x'0000')");
        using var reader = Database.Open("/blob-returning", options);
        using var blob = database.OpenBlob("t", "b", 1, writable: true); blob.Write(0, [7]);
        using var statement = database.Prepare("INSERT INTO t VALUES(2,x'0101') RETURNING id").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        if (blobFirst) blob.Dispose(); else Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(reader.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(1));
        if (blobFirst) Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok)); else blob.Dispose();
        Assert.That(reader.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(2));
        Assert.That(Convert.ToHexString(reader.Query("SELECT b FROM t WHERE id=1")[0][0].Bytes), Is.EqualTo("0700"));
    }

    [Test]
    public void SavepointControlsAndBeginRespectActiveReturningWriters()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(a INTEGER PRIMARY KEY)");
        using var first = database.Prepare("INSERT INTO t VALUES(1),(2) RETURNING a").Statement!;
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(Assert.Throws<EngineException>(() => database.Execute("SAVEPOINT forbidden"))!.Code, Is.EqualTo(ResultCode.Busy));
        database.Execute("BEGIN"); Assert.That(first.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(database.AutoCommit, Is.False); database.Execute("ROLLBACK");
        database.Execute("SAVEPOINT s"); Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(Assert.Throws<EngineException>(() => database.Execute("RELEASE s"))!.Code, Is.EqualTo(ResultCode.Busy));
        database.Execute("ROLLBACK TO s"); Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(first.Reset(), Is.EqualTo(ResultCode.Ok)); database.Execute("RELEASE s");
        Assert.That(database.Query("SELECT count(*) FROM t")[0][0].Integer, Is.Zero);
    }

    [Test]
    public void FailedNewerStatementPreservesOlderReturningChanges()
    {
        using var database = Database.Open(":memory:", Options()); database.Execute("CREATE TABLE t(a INTEGER PRIMARY KEY)");
        using var first = database.Prepare("INSERT INTO t VALUES(1),(2) RETURNING a").Statement!;
        Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
        Assert.Throws<EngineException>(() => database.Execute("INSERT INTO t VALUES(3),(2)"));
        Assert.That(first.Reset(), Is.EqualTo(ResultCode.Ok));
        Assert.That(database.Query("SELECT a FROM t").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 2 }));
    }

    private const string DetachFixture = "CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,x'0000'); ATTACH ':memory:' AS aux; ATTACH ':memory:' AS other; CREATE TABLE aux.t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO aux.t VALUES(1,zeroblob(12000)),(2,x'0101'); CREATE TABLE other.t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO other.t VALUES(1,x'0101')";

    [TestCase("returning", "aux"), TestCase("returning", "other")]
    [TestCase("reader", "aux"), TestCase("reader", "other")]
    [TestCase("main-reader", "aux"), TestCase("main-reader", "other")]
    [TestCase("subquery", "aux"), TestCase("subquery", "other")]
    [TestCase("prepared", "aux"), TestCase("prepared", "other")]
    [TestCase("blob-write", "aux"), TestCase("blob-write", "other")]
    [TestCase("blob-read", "aux"), TestCase("blob-read", "other")]
    [TestCase("backup", "aux"), TestCase("backup", "other")]
    public void DetachRespectsTargetOwnersAndAllowsUnrelatedSchemasLikeNative(string kind, string schema)
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        managed.Execute(DetachFixture); native.Execute(DetachFixture);
        string detach = "DETACH " + schema;
        NativeResult expected; int closeCode; ResultCode actual;
        ResultCode Detach()
        {
            using var statement = managed.Prepare(detach).Statement!;
            return statement.Step();
        }
        if (kind.StartsWith("blob-", StringComparison.Ordinal))
        {
            bool writable = kind == "blob-write";
            (expected, closeCode) = native.QueryWhileBlobOpen("aux", writable, detach);
            using (var blob = managed.OpenBlob("t", "b", 1, writable, "aux"))
            { actual = Detach(); Assert.That(blob.ReadAll().Length, Is.EqualTo(12000)); }
        }
        else if (kind == "backup")
        {
            (expected, closeCode) = native.QueryWhileBackupActive("aux", detach);
            using var destination = Database.Open(":memory:", Options());
            using (var backup = managed.BeginBackup(destination, "aux"))
            { Assert.That(backup.Step(1), Is.EqualTo(ResultCode.Ok)); actual = Detach(); Assert.That(backup.Step(), Is.EqualTo(ResultCode.Done)); }
        }
        else
        {
            string sql = kind switch
            {
                "returning" => "INSERT INTO aux.t VALUES(3,x'0202') RETURNING id",
                "main-reader" => "SELECT * FROM main.t",
                "subquery" => "SELECT (SELECT count(*) FROM aux.t) FROM main.t",
                _ => "SELECT * FROM aux.t"
            };
            (expected, closeCode) = native.QueryWhileStatementActive(sql, detach, step: kind != "prepared");
            using var active = managed.Prepare(sql).Statement!;
            if (kind != "prepared") Assert.That(active.Step(), Is.EqualTo(ResultCode.Row));
            actual = Detach(); Assert.That(active.Reset(), Is.EqualTo(ResultCode.Ok));
        }
        Assert.That(actual == ResultCode.Done ? 0 : (int)actual, Is.EqualTo(expected.ExtendedCode), expected.Error);
        Assert.That(closeCode, Is.Zero);
        if (expected.ResultCode != 0) { managed.Execute(detach); native.Execute(detach); }
        Assert.That(managed.Prepare("SELECT * FROM " + schema + ".t").Code, Is.EqualTo(ResultCode.Error));
    }

    [TestCase("BEGIN", "aux"), TestCase("BEGIN", "other")]
    [TestCase("BEGIN; SELECT * FROM main.t", "aux")]
    [TestCase("BEGIN; INSERT INTO main.t VALUES(2,x'0101')", "aux")]
    [TestCase("BEGIN; SELECT * FROM aux.t", "aux")]
    [TestCase("BEGIN; SELECT * FROM aux.t", "other")]
    public void DetachDuringExplicitTransactionOnlyRejectsParticipatingSchemas(string transaction, string schema)
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        managed.Execute(DetachFixture); native.Execute(DetachFixture); managed.Execute(transaction); native.Execute(transaction);
        string detach = "DETACH " + schema; NativeResult expected = native.Query(detach);
        using var statement = managed.Prepare(detach).Statement!; ResultCode actual = statement.Step();
        Assert.That(actual == ResultCode.Done ? 0 : (int)actual, Is.EqualTo(expected.ExtendedCode), expected.Error);
        managed.Execute("ROLLBACK"); native.Execute("ROLLBACK");
        if (expected.ResultCode != 0) { managed.Execute(detach); native.Execute(detach); }
    }

    [TestCase("IMMEDIATE"), TestCase("EXCLUSIVE")]
    public void BeginWriterAcquiresEveryAttachedSchemaAndReleasesPartialAcquisitionsOnBusy(string mode)
    {
        var fs = new MemoryVfs(); var options = Options(fs);
        using var auxiliary = Database.Open("/begin-aux", options); auxiliary.Execute("CREATE TABLE t(a)");
        using var managed = Database.Open("/begin-main", options); managed.Execute("CREATE TABLE t(a); ATTACH '/begin-aux' AS aux");
        using var competingMain = Database.Open("/begin-main", options);
        auxiliary.Execute("BEGIN IMMEDIATE; INSERT INTO t VALUES(1)");
        using var begin = managed.Prepare("BEGIN " + mode).Statement!;
        Assert.That(begin.Step(), Is.EqualTo(ResultCode.Busy)); Assert.That(managed.AutoCommit, Is.True);
        Assert.That(managed.GetTransactionState(), Is.EqualTo(TransactionState.None));
        competingMain.Execute("BEGIN IMMEDIATE; INSERT INTO t VALUES(2); COMMIT");
        auxiliary.Execute("ROLLBACK"); Assert.That(begin.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(managed.GetTransactionState("main"), Is.EqualTo(TransactionState.Write));
        Assert.That(managed.GetTransactionState("aux"), Is.EqualTo(TransactionState.Write));
        Assert.That(Assert.Throws<EngineException>(() => auxiliary.Execute("BEGIN IMMEDIATE"))!.Code, Is.EqualTo(ResultCode.Busy));
        managed.Execute("ROLLBACK"); auxiliary.Execute("BEGIN IMMEDIATE; ROLLBACK");
    }

    [Test]
    public void BeginImmediateOnReadOnlyMainStartsAReadTransaction()
    {
        var fs = new MemoryVfs();
        using (var seed = Database.Open("/readonly-begin", Options(fs))) seed.Execute("CREATE TABLE t(a); INSERT INTO t VALUES(1)");
        using var managed = Database.Open("/readonly-begin", new() { Vfs = fs, Storage = new() { ReadOnly = true, CheckpointOnClose = false } });
        managed.Execute("BEGIN IMMEDIATE"); Assert.That(managed.AutoCommit, Is.False);
        Assert.That(managed.GetTransactionState("main"), Is.EqualTo(TransactionState.Read));
        Assert.That(managed.Query("SELECT a FROM t")[0][0].Integer, Is.EqualTo(1)); managed.Execute("ROLLBACK");
    }

    [Test]
    public void BeginDuringAnActiveReaderPreservesItsSchemaTransactionAfterReset()
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        managed.Execute(DetachFixture); native.Execute(DetachFixture);
        var begun = native.QueryWhileStatementActive("SELECT * FROM aux.t", "BEGIN");
        Assert.That(begun.Result.ResultCode, Is.Zero); Assert.That(begun.CloseCode, Is.Zero);
        using var reader = managed.Prepare("SELECT * FROM aux.t").Statement!;
        Assert.That(reader.Step(), Is.EqualTo(ResultCode.Row)); managed.Execute("BEGIN");
        Assert.That(reader.Reset(), Is.EqualTo(ResultCode.Ok));
        NativeResult expected = native.Query("DETACH aux");
        Assert.That(expected.ResultCode, Is.EqualTo(1));
        Assert.That((int)Assert.Throws<EngineException>(() => managed.Execute("DETACH aux"))!.Code, Is.EqualTo(expected.ExtendedCode));
        managed.Execute("ROLLBACK; DETACH aux"); native.Execute("ROLLBACK; DETACH aux");
    }

    [TestCase("UPDATE aux.t SET v=NULL WHERE id=1")]
    [TestCase("INSERT INTO aux.t VALUES(2,2),(3,NULL)")]
    public void FailedWritesKeepParticipatingSchemasOwnedUntilTransactionEnd(string sql)
    {
        using var managed = Database.Open(":memory:", Options()); using var native = new NativeDatabase();
        const string setup = "ATTACH ':memory:' AS aux; CREATE TABLE aux.t(id INTEGER PRIMARY KEY,v NOT NULL); INSERT INTO aux.t VALUES(1,1); BEGIN;";
        managed.Execute(setup); native.Execute(setup);
        NativeResult failed = native.Query(sql);
        using (var write = managed.Prepare(sql).Statement!)
            Assert.That((int)write.Step(), Is.EqualTo(failed.ExtendedCode));
        NativeResult expected = native.Query("DETACH aux");
        Assert.That(expected.ResultCode, Is.Not.Zero);
        Assert.That((int)Assert.Throws<EngineException>(() => managed.Execute("DETACH aux"))!.Code, Is.EqualTo(expected.ExtendedCode));
        managed.Execute("ROLLBACK; DETACH aux"); native.Execute("ROLLBACK; DETACH aux");
    }
}
