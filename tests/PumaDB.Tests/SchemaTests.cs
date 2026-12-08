using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Maintenance;
using PumaDB.Schema;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class SchemaTests
{
    [Test]
    public void WritableSchemaUsesTheDeclaredTypeWhenCatalogTypeIsDamaged()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-schema-declared-type-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;CREATE TABLE t(x UNIQUE);"+
                "INSERT INTO t VALUES(42);PRAGMA writable_schema=ON;UPDATE sqlite_schema SET type='taale' WHERE name='t'");
            using var expected=new NativeDatabase(path);using var db=PumaDB.Api.Database.Open(path);
            Assert.That((int)db.TryExecute("SELECT * FROM t"),Is.EqualTo(expected.Query("SELECT * FROM t").ExtendedCode));
            expected.Execute("PRAGMA writable_schema=ON");db.Execute("PRAGMA writable_schema=ON");
            BuiltinFunctionTests.AssertRows(expected.Query("SELECT * FROM t").Rows,db.Query("SELECT * FROM t"));
            Assert.That(db.Query("SELECT type FROM sqlite_schema WHERE name='t'")[0][0].GetText(),Is.EqualTo("taale"));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void WritableSchemaLoadsTheDeclaredTableNameWhenCatalogNameDiffers()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-schema-name-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;CREATE TABLE t(x);"+
                "INSERT INTO t VALUES(42);PRAGMA writable_schema=ON;UPDATE sqlite_schema SET name='damaged' WHERE name='t'");
            using var expected=new NativeDatabase(path);using var db=PumaDB.Api.Database.Open(path);
            Assert.That((int)db.TryExecute("SELECT * FROM t"),Is.EqualTo(expected.Query("SELECT * FROM t").ExtendedCode));
            expected.Execute("PRAGMA writable_schema=ON");db.Execute("PRAGMA writable_schema=ON");
            BuiltinFunctionTests.AssertRows(expected.Query("SELECT * FROM t").Rows,db.Query("SELECT * FROM t"));
            Assert.That(db.Query("SELECT name FROM sqlite_schema")[0][0].GetText(),Is.EqualTo("damaged"));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void PersistedObjectTypeNamesAreCaseInsensitive()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-schema-type-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;"+
                "CREATE TABLE t(x UNIQUE);CREATE INDEX ix ON t(x);CREATE VIEW v AS SELECT * FROM t;"+
                "CREATE TRIGGER tr AFTER INSERT ON t BEGIN UPDATE t SET x=x+1 WHERE rowid=new.rowid;END;"+
                "INSERT INTO t VALUES(10);PRAGMA writable_schema=ON;UPDATE sqlite_schema SET type=upper(type)");
            using(var db=PumaDB.Api.Database.Open(path))
            {
                Assert.That(db.Query("SELECT x FROM v")[0][0].ToInteger(),Is.EqualTo(11));
                db.Execute("INSERT INTO t VALUES(20)");
            }
            using var expected=new NativeDatabase(path);
            Assert.That(expected.Query("SELECT x FROM v ORDER BY x").Rows.Select(r=>r[0].Integer),Is.EqualTo(new long[]{11,21}));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(false),TestCase(true)]
    public void TransactionControlCanRecoverAroundMalformedSchemaReads(bool lowerSchemaLimit)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-corrupt-savepoint-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;CREATE TABLE t(x);"+
                "PRAGMA writable_schema=ON;UPDATE sqlite_schema SET sql='CREATE TABLE broken(' WHERE name='t'");
            using var expected=new NativeDatabase(path);using var db=PumaDB.Api.Database.Open(path);
            if(lowerSchemaLimit)db.Limits.Set(LimitCategory.Schema,1);
            foreach(string sql in new[]{"SAVEPOINT one","SELECT * FROM t","ROLLBACK TO one","RELEASE one",
                "BEGIN","SELECT * FROM t","ROLLBACK","BEGIN","COMMIT"})
            {
                var result=expected.Query(sql);
                Assert.That((int)db.TryExecute(sql),Is.EqualTo(result.ExtendedCode),sql);
            }
            Assert.That(db.AutoCommit,Is.True);
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void OwnedRootpageCheckSwitchDoesNotDisableDefaultOrReaderValidation()
    {
        using var pager=PagePager.CreateMemory(new(){PageSize=512});
        var tree=new BtreeDatabase(pager);
        void Schema(string sql)=>tree.UpsertTable(1,1,RecordCodec.Encode([
            SqlValue.FromText("table"),SqlValue.FromText("t"),SqlValue.FromText("t"),
            SqlValue.FromInteger(999),SqlValue.FromText(sql)]));
        Schema("CREATE TABLE t(x)");
        Assert.That(Assert.Throws<EngineException>(()=>SchemaCatalog.Load(tree))!.Message,
            Is.EqualTo("malformed database schema (t) - invalid rootpage"));
        Assert.That(SchemaCatalog.Load(tree,false,true).Tables["t"].RootPage,Is.EqualTo(999));
        Assert.That(Assert.Throws<EngineException>(()=>tree.SeekTable(999,1))!.Code,Is.EqualTo(ResultCode.Corrupt));
        Schema("CREATE |");
        Assert.That(Assert.Throws<EngineException>(()=>SchemaCatalog.Load(tree,false,true))!.Code,Is.EqualTo(ResultCode.Corrupt));
        Assert.That(Assert.Throws<EngineException>(()=>SchemaCatalog.Load(tree))!.Message,Does.Contain("invalid rootpage"));
    }

    [Test]
    public void TableConstraintsDefaultsGeneratedAndForeignKeysKeepSemanticMetadata()
    {
        TableDefinition table = TableDefinition.Parse("CREATE TABLE \"café\" (id INTEGER PRIMARY KEY AUTOINCREMENT, p INT REFERENCES parent(id) ON DELETE CASCADE ON UPDATE SET NULL DEFERRABLE INITIALLY DEFERRED, name TEXT COLLATE NOCASE NOT NULL ON CONFLICT FAIL DEFAULT 'hello, world', n INT CHECK(n>=0), v TEXT AS(name||n) STORED, CONSTRAINT uq UNIQUE(name,n DESC), CONSTRAINT ck CHECK(length(name)>0)) STRICT");
        Assert.Multiple(() =>
        {
            Assert.That(table.Name, Is.EqualTo("café")); Assert.That(table.RowidAlias, Is.Zero); Assert.That(table.AutoIncrement, Is.True);
            Assert.That(table.Strict, Is.True); Assert.That(table.Columns[2].DefaultSql, Is.EqualTo("'hello, world'"));
            Assert.That(table.Columns[2].NotNullConflict, Is.EqualTo(ConflictAction.Fail));
            Assert.That(table.Columns[4].GeneratedSql, Is.EqualTo("name||n")); Assert.That(table.Columns[4].Stored, Is.True);
            Assert.That(table.ForeignKeys.Single().Deferred, Is.True); Assert.That(table.ForeignKeys.Single().OnDelete, Is.EqualTo(ForeignKeyAction.Cascade));
            Assert.That(table.UniqueConstraints.Single().Columns[0].Collation, Is.EqualTo("NOCASE"));
            Assert.That(table.UniqueConstraints.Single().Columns[1].Descending, Is.True);
            Assert.That(table.Checks.Select(c => c.ExpressionSql), Is.EqualTo(new[] { "n>=0", "length(name)>0" }));
        });
    }

    [TestCase("id INTEGER PRIMARY KEY", 0)]
    [TestCase("id INTEGER PRIMARY KEY DESC", -1)]
    [TestCase("id INTEGER, PRIMARY KEY(id DESC)", 0)]
    [TestCase("id INT PRIMARY KEY", -1)]
    public void IntegerPrimaryKeyHistoricalDescendingRuleMatchesStorage(string definition, int alias)
        => Assert.That(TableDefinition.Parse("CREATE TABLE t(" + definition + ")").RowidAlias, Is.EqualTo(alias));

    [Test]
    public void WithoutRowidRecordOrderAndAutomaticIndexNamesAreStable()
    {
        TableDefinition table = TableDefinition.Parse("CREATE TABLE w(v TEXT UNIQUE, a INT, b TEXT COLLATE NOCASE, extra AS(a+1), PRIMARY KEY(b DESC,a), UNIQUE(a)) WITHOUT ROWID");
        Assert.That(table.StorageOrder, Is.EqualTo(new[] { 2, 1, 0 }));
        Assert.That(table.Columns[1].NotNull, Is.True); Assert.That(table.Columns[2].NotNull, Is.True);
        var indexes = SchemaCatalog.AutoIndexes(table);
        Assert.That(indexes.Select(i => i.Name), Is.EqualTo(new[] { "sqlite_autoindex_w_1", "sqlite_autoindex_w_2", "sqlite_autoindex_w_3" }));
        Assert.That(indexes[1].PrimaryKey, Is.True);
    }

    [Test]
    public void ViewsIndexesAndTriggerBodiesRetainExpressionsAndQuotedSemicolons()
    {
        IndexDefinition index = IndexDefinition.Parse("CREATE UNIQUE INDEX ix ON t(lower(a) COLLATE NOCASE DESC,b) WHERE b IS NOT NULL;");
        Assert.That(index.Terms[0].ExpressionSql, Is.EqualTo("lower(a)")); Assert.That(index.Terms[0].ColumnName, Is.Null);
        Assert.That(index.WhereSql, Is.EqualTo("b IS NOT NULL")); Assert.That(index.Terms[0].Descending, Is.True);
        ViewDefinition view = ViewDefinition.Parse("CREATE VIEW v(x,y) AS SELECT a,b FROM t;");
        Assert.That(view.Columns, Is.EqualTo(new[] { "x", "y" })); Assert.That(view.SelectSql, Is.EqualTo("SELECT a,b FROM t"));
        TriggerDefinition trigger = TriggerDefinition.Parse("CREATE TRIGGER tr AFTER UPDATE OF a,b ON t WHEN new.a>0 BEGIN INSERT INTO log VALUES('a;b',new.a); UPDATE t SET b=2 WHERE a=new.a; END;");
        Assert.That(trigger.Timing, Is.EqualTo(TriggerTiming.After)); Assert.That(trigger.UpdateColumns, Is.EqualTo(new[] { "a", "b" }));
        Assert.That(trigger.Statements.Count, Is.EqualTo(2)); Assert.That(trigger.Statements[0], Does.Contain("'a;b'"));
    }

    [Test]
    public void StrictAnyAndConstraintFailureActionsDoNotLoseStorageClasses()
    {
        TableDefinition table = TableDefinition.Parse("CREATE TABLE t(a ANY,b INT NOT NULL ON CONFLICT FAIL,c TEXT) STRICT");
        SqlValue[] row = [SqlValue.FromText("000123"), SqlValue.FromText("42"), SqlValue.FromInteger(5)];
        RowConstraints.ApplyAffinities(table, row); RowConstraints.Validate(table, row, (_, _) => SqlValue.Null);
        Assert.That(row.Select(v => v.Type), Is.EqualTo(new[] { StorageClass.Text, StorageClass.Integer, StorageClass.Text }));
        Assert.That(row[0].GetText(), Is.EqualTo("000123"));
        row[1] = SqlValue.Null; var notNull = Assert.Throws<EngineException>(() => RowConstraints.Validate(table, row, (_, _) => SqlValue.Null))!;
        Assert.That(notNull.Code, Is.EqualTo(ResultCode.ConstraintNotNull)); Assert.That(RowConstraints.GetConflictAction(notNull), Is.EqualTo(ConflictAction.Fail));
        row[1] = SqlValue.FromText("abc"); var type = Assert.Throws<EngineException>(() => RowConstraints.Validate(table, row, (_, _) => SqlValue.Null))!;
        Assert.That(type.Code, Is.EqualTo(ResultCode.ConstraintDatatype));
    }

    [Test]
    public void GeneratedColumnsResolveForwardDependenciesAndRejectCycles()
    {
        TableDefinition table = TableDefinition.Parse("CREATE TABLE t(a INT,b INT AS(c+1),c INT AS(a+1))");
        SqlValue[] row = [SqlValue.FromInteger(5), SqlValue.Null, SqlValue.Null];
        RowConstraints.ComputeGenerated(table, row, (expression, values) => SqlValue.Add(values[expression[0] == 'a' ? 0 : 2], SqlValue.FromInteger(1)));
        Assert.That(row.Select(v => v.Integer), Is.EqualTo(new long[] { 5, 7, 6 }));
        TableDefinition loop = TableDefinition.Parse("CREATE TABLE t(a INT,b AS(c+1),c AS(b+1))");
        Assert.Throws<EngineException>(() => RowConstraints.ComputeGenerated(loop, row, (_, _) => SqlValue.Null));
    }

    [Test]
    public void ForeignKeysUseParentAffinityAndCollationAndAllowNullCompositeKeys()
    {
        TableDefinition parent = TableDefinition.Parse("CREATE TABLE p(a INTEGER,b TEXT COLLATE NOCASE,PRIMARY KEY(a,b))");
        TableDefinition child = TableDefinition.Parse("CREATE TABLE c(x,y,FOREIGN KEY(x,y) REFERENCES p)");
        SqlValue[] parentRow = [SqlValue.FromInteger(4), SqlValue.FromText("Hello")];
        Assert.That(RowConstraints.ForeignKeyMatches(child, [SqlValue.FromText("004"), SqlValue.FromText("HELLO")], child.ForeignKeys[0], parent, parentRow), Is.True);
        Assert.That(RowConstraints.ForeignKeyMatches(child, [SqlValue.Null, SqlValue.FromText("different")], child.ForeignKeys[0], parent, parentRow), Is.True);
        Assert.That(RowConstraints.ForeignKeyMatches(child, [SqlValue.FromInteger(5), SqlValue.FromText("Hello")], child.ForeignKeys[0], parent, parentRow), Is.False);
    }

    [Test]
    public void NativeSchemaLoadsWithImplicitIndexesAndDefaultEncoding()
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-schema-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var native = new NativeDatabase(path)) native.Execute("PRAGMA encoding='UTF-16le'; PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT,v TEXT UNIQUE,n INT DEFAULT 7); CREATE TABLE w(a TEXT UNIQUE,b INT,PRIMARY KEY(a,b)) WITHOUT ROWID; CREATE VIEW v AS SELECT v FROM t; CREATE TRIGGER tr AFTER INSERT ON t BEGIN UPDATE t SET n=n+1 WHERE id=new.id; END;");
            using var pager = PagePager.Open(path); var tree = new BtreeDatabase(pager); SchemaCatalog catalog = SchemaCatalog.Load(tree);
            Assert.That(catalog.Tables.Keys, Is.EquivalentTo(new[] { "t", "w", "sqlite_sequence" }));
            Assert.That(catalog.Indexes.Keys, Is.EquivalentTo(new[] { "sqlite_autoindex_t_1", "sqlite_autoindex_w_1" }));
            Assert.That(catalog.Views.ContainsKey("V"), Is.True); Assert.That(catalog.Triggers["tr"].Statements.Count, Is.EqualTo(1));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [Test]
    public void OwnedSerializationAndIncrementalBackupCaptureConsistentPages()
    {
        using var source = PagePager.CreateMemory(); var tree = new BtreeDatabase(source); uint root = tree.CreateTable();
        tree.UpsertTable(1, 1, SchemaCatalog.EncodeEntry(new(1, "table", "t", "t", root, "CREATE TABLE t(v BLOB)"), tree.Encoding)); tree.SchemaCookie++;
        tree.UpsertTable(root, 1, RecordCodec.Encode([SqlValue.FromBlob(new byte[9000])])); source.Commit();
        using var destination = PagePager.CreateTemporary();
        using (var backup = new OnlineBackup(source, destination))
        { Assert.That(backup.Step(1), Is.EqualTo(ResultCode.Ok)); Assert.That(backup.RemainingPages, Is.GreaterThan(0)); Assert.That(backup.Step(), Is.EqualTo(ResultCode.Done)); }
        Assert.That(new BtreeDatabase(destination).ReadTable(root).Count, Is.EqualTo(1)); destination.Rollback();
        byte[] image = DatabaseImage.Serialize(source); using var clone = DatabaseImage.Deserialize(image); Array.Fill(image, (byte)0);
        var copied = new BtreeDatabase(clone); Assert.That(RecordCodec.Decode(copied.ReadTable(root)[0].Record)[0].ByteLength, Is.EqualTo(9000));
        copied.UpsertTable(root, 2, RecordCodec.Encode([SqlValue.FromBlob([1, 2, 3])])); clone.Commit(); Assert.That(tree.ReadTable(root).Count, Is.EqualTo(1));
    }

    [Test]
    public void InterruptedBackupRollsBackDestinationAndReadOnlyImagesRejectWrites()
    {
        using var source = PagePager.CreateMemory(); using var destination = PagePager.CreateTemporary();
        byte[] before = DatabaseImage.Serialize(destination);
        using (var backup = new OnlineBackup(source, destination)) Assert.That(backup.Step(0), Is.EqualTo(ResultCode.Ok));
        Assert.That(DatabaseImage.Serialize(destination), Is.EqualTo(before));
        using var readOnly = DatabaseImage.Deserialize(DatabaseImage.Serialize(source), readOnly: true);
        Assert.That(Assert.Throws<EngineException>(readOnly.BeginWrite)!.Code, Is.EqualTo(ResultCode.ReadOnly));
    }
}
