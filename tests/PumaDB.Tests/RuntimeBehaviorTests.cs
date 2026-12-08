using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Memory;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[NonParallelizable]
public class RuntimeBehaviorTests
{
    [TestCase("UTF-16le"),TestCase("UTF-16be")]
    public void BuiltinCollationsUseDatabaseEncoding(string encoding)
    {
        using var n=new NativeDatabase();using var db=Database.Open(":memory:");
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(x);INSERT INTO t VALUES('A'),('Ā'),('a '),('a'),('🙂');";
        n.Execute(setup);db.Execute(setup);
        foreach(string sql in new[]{"SELECT hex(min('A','Ā')),hex(max('A','Ā')),'A'<'Ā'","SELECT hex(min(x)),hex(max(x)) FROM t","SELECT x FROM t ORDER BY x","SELECT x FROM t WHERE x>'A' ORDER BY x","SELECT x FROM t WHERE x BETWEEN 'Ā' AND 'A' ORDER BY x","SELECT x FROM t ORDER BY x COLLATE nocase","SELECT hex(min(x,'Ā')),hex(max(x,'Ā')) FROM t ORDER BY rowid"})
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,db.Query(sql));
    }

    [Test]
    public void AttachmentDefaultsTempStoreAndForeignKeyDiagnostics()
    {
        using var n=new NativeDatabase();using var db=Database.Open(":memory:");
        foreach(string sql in new[]{"PRAGMA secure_delete=ON","PRAGMA fullfsync=ON","PRAGMA mmap_size=65536","PRAGMA cache_spill=OFF","ATTACH ':memory:' AS aux","PRAGMA aux.secure_delete","PRAGMA aux.fullfsync","PRAGMA aux.cache_spill","CREATE TEMP TABLE tmp(x)","PRAGMA temp.cache_size","PRAGMA temp_store=memory","SELECT count(*) FROM sqlite_temp_schema","CREATE TABLE c(x REFERENCES missing,y REFERENCES absent);","INSERT INTO c VALUES(1,2);","SELECT * FROM pragma_foreign_key_check ORDER BY fkid"})
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,db.Query(sql));
        Assert.That(db.Schema("aux").Pager.Options.DatabaseMmapBytes,Is.EqualTo(65536));
        db.Execute("CREATE TEMP TABLE tmp(x)");Assert.That(db.Schema("temp").Pager.Ephemeral,Is.True);
        db.Execute("PRAGMA mmap_size=-1");Assert.That(db.Schema("aux").Pager.Options.DatabaseMmapBytes,Is.Zero);
    }

    [Test]
    public void ExistingWalReaderAcquiresExclusiveLockOnWriteAndReleasesItByNormalMode()
    {
        var vfs=new MemoryVfs();var options=new DatabaseOptions{Vfs=vfs};
        using var a=Database.Open("/exclusive.db",options);a.Execute("CREATE TABLE t(x)");
        var b=Database.Open("/exclusive.db",options);b.Query("SELECT * FROM t");
        a.Execute("PRAGMA locking_mode=exclusive");
        Assert.That(a.Query("SELECT * FROM t"),Is.Empty);
        Assert.That(a.TryExecute("INSERT INTO t VALUES(1)"),Is.EqualTo(ResultCode.Busy));
        b.Dispose();a.Execute("INSERT INTO t VALUES(2);DELETE FROM t");
        a.Execute("PRAGMA locking_mode=normal");
        Assert.That(Database.TryOpen("/exclusive.db",options).Code,Is.EqualTo(ResultCode.Busy));
        Assert.That(a.Query("SELECT * FROM t"),Is.Empty);
        using var c=Database.Open("/exclusive.db",options);Assert.That(c.Query("SELECT * FROM t"),Is.Empty);
    }
    [TestCase("SELECT hex(zeroblob(20))")]
    [TestCase("SELECT length(hex(zeroblob(20)))")]
    [TestCase("SELECT upper('abcdefghijklmnopqrstuvwxyz0123456789')")]
    [TestCase("SELECT printf('%100s','x')")]
    [TestCase("SELECT json_array('abcdefghijklmnopqrstuvwxyz')")]
    [TestCase("SELECT unistr('abcdefghijklmnopqrstuvwxyz0123456789')")]
    [TestCase("SELECT 'abcdefghijklmnopqrstuvwxyz0123456789'")]
    [TestCase("SELECT char(" + "97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97,97" + ")")]
    public void LoweredLengthLimitAppliesToIntermediateAndFinalValues(string sql)
    {
        using var native = new NativeDatabase(); using var db = Database.Open(":memory:");
        native.Limit(0,30); db.Limits.Set(LimitCategory.Length,30);
        var expected = native.Query(sql);
        if(expected.ResultCode==0) BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
        else Assert.That((int)Assert.Throws<EngineException>(()=>db.Query(sql))!.PrimaryCode,Is.EqualTo(expected.ResultCode));
        // A short alias removes the independent result-column-name limit.
        expected=native.Query(sql+" AS x");
        if(expected.ResultCode==0)BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql+" AS x"));
        else Assert.That((int)Assert.Throws<EngineException>(()=>db.Query(sql+" AS x"))!.PrimaryCode,Is.EqualTo(expected.ResultCode));
    }

    [Test]
    public void BindLengthLimitClearsOldValueAndLimitsStoredRecords()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(zeroblob(200));");
        using var statement=db.Prepare("SELECT ?").Statement!;
        statement.Bind(1,42L);db.Limits.Set(LimitCategory.Length,100);
        Assert.That(statement.BindBlob(1,new byte[101]),Is.EqualTo(ResultCode.TooBig));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.CopyValue(0).Type,Is.EqualTo(StorageClass.Null));
        Assert.That(Assert.Throws<EngineException>(()=>db.Query("SELECT x FROM t"))!.Code,Is.EqualTo(ResultCode.TooBig));
    }

    [TestCase("RESTRICT"),TestCase("NO ACTION")]
    public void DeferForeignKeysIncludesRestrict(string action)
    {
        string setup=$"CREATE TABLE p(x PRIMARY KEY);CREATE TABLE c(x REFERENCES p ON DELETE {action});PRAGMA foreign_keys=ON;INSERT INTO p VALUES(1);INSERT INTO c VALUES(1);BEGIN;PRAGMA defer_foreign_keys=ON;DELETE FROM p;";
        using var n=new NativeDatabase();using var db=Database.Open(":memory:");n.Execute(setup);db.Execute(setup);
        Assert.That(Assert.Throws<EngineException>(()=>db.Execute("COMMIT"))!.Code,Is.EqualTo(ResultCode.ConstraintForeignKey));
        n.Execute("INSERT INTO p VALUES(1);COMMIT;");db.Execute("INSERT INTO p VALUES(1);COMMIT;");
        BuiltinFunctionTests.AssertRows(n.Query("PRAGMA foreign_key_check").Rows,db.Query("PRAGMA foreign_key_check"));
    }

    [Test]
    public void TempPragmasAndStoredCacheDefault()
    {
        using(var n=new NativeDatabase())using(var db=Database.Open(":memory:"))
            foreach(string sql in new[]{"PRAGMA temp.cache_size","PRAGMA temp.table_info('missing')","PRAGMA temp.cache_size=19","CREATE TEMP TABLE t(x)","PRAGMA temp.cache_size","PRAGMA temp.table_info('t')"})
                BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,db.Query(sql));
        var vfs=new MemoryVfs();
        using(var db=Database.Open("/cache.db",new(){Vfs=vfs}))db.Execute("PRAGMA default_cache_size=37;CREATE TABLE t(x)");
        using(var db=Database.Open("/cache.db",new(){Vfs=vfs}))
        {Assert.That(db.Query("PRAGMA cache_size")[0][0].Integer,Is.EqualTo(37));Assert.That(db.Main.Pager.Options.CachePages,Is.EqualTo(37));}
    }
    [Test]
    public void SchemaAliasesSelectTheCorrectDatabase()
    {
        using var n=new NativeDatabase();using var db=Database.Open(":memory:");
        foreach(string sql in new[]{"CREATE TABLE t(x)","SELECT name FROM sqlite_temp_schema","SELECT name FROM sqlite_schema","CREATE TEMP TABLE tmp(x)","SELECT name FROM sqlite_temp_schema","SELECT name FROM sqlite_schema","SELECT name FROM temp.sqlite_schema"})
            BuiltinFunctionTests.AssertRows(n.Query(sql).Rows,db.Query(sql));
        Assert.That(db.Prepare("SELECT * FROM main.sqlite_temp_schema").Code,Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void SqlPragmasDriveSyncCheckpointSpillAndPageLimits()
    {
        var vfs=new MemoryVfs();using var db=Database.Open("/settings.db",new(){Vfs=vfs});
        db.Execute("PRAGMA wal_autocheckpoint=0;CREATE TABLE t(x);INSERT INTO t VALUES(1);PRAGMA fullfsync=ON;");
        vfs.ClearOperations();db.Execute("INSERT INTO t VALUES(2)");
        Assert.That(vfs.Operations.Count(o=>o.Kind==VfsOperationKind.Sync && o.FullSync),Is.EqualTo(1));
        db.Execute("PRAGMA synchronous=NORMAL;");vfs.ClearOperations();db.Execute("INSERT INTO t VALUES(3)");
        Assert.That(vfs.Operations.Any(o=>o.Kind==VfsOperationKind.Sync),Is.False);
        db.Execute("PRAGMA checkpoint_fullfsync=ON;");vfs.ClearOperations();db.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
        Assert.That(vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Sync).All(o=>o.FullSync),Is.True);
        db.Execute("PRAGMA cache_size=2;PRAGMA cache_spill=3;");Assert.That(db.Main.Pager.Options.UndoMemoryBytes,Is.EqualTo(3*4096));
        vfs.ClearOperations();db.Execute("BEGIN;INSERT INTO t VALUES(zeroblob(80000));");
        Assert.That(vfs.Operations.Any(o=>o.Path.Contains("undo") && o.Kind==VfsOperationKind.Write),Is.True);db.Execute("ROLLBACK");
        db.Execute("PRAGMA cache_spill=OFF;");vfs.ClearOperations();db.Execute("BEGIN;INSERT INTO t VALUES(zeroblob(80000));ROLLBACK;");
        Assert.That(vfs.Operations.Any(o=>o.Path.Contains("undo") && o.Kind==VfsOperationKind.Write),Is.False);
        db.Execute("PRAGMA max_page_count=2;");
        Assert.That(Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO t VALUES(zeroblob(80000))"))!.Code,Is.EqualTo(ResultCode.Full));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [Test]
    public void DataVersionAndBusyTimeoutObserveOtherConnections()
    {
        var vfs=new MemoryVfs();var options=new DatabaseOptions{Vfs=vfs};
        using var a=Database.Open("/concurrent.db",options);a.Execute("CREATE TABLE t(x)");
        using var b=Database.Open("/concurrent.db",options);
        long before=b.Query("PRAGMA data_version")[0][0].Integer;
        b.Execute("INSERT INTO t VALUES(1)");Assert.That(b.Query("PRAGMA data_version")[0][0].Integer,Is.EqualTo(before));
        a.Execute("INSERT INTO t VALUES(2)");Assert.That(b.Query("PRAGMA data_version")[0][0].Integer,Is.GreaterThan(before));
        a.Execute("BEGIN IMMEDIATE");b.Execute("PRAGMA busy_timeout=15");var timer=System.Diagnostics.Stopwatch.StartNew();
        Assert.That(Assert.Throws<EngineException>(()=>b.Execute("INSERT INTO t VALUES(3)"))!.PrimaryCode,Is.EqualTo(ResultCode.Busy));
        Assert.That(timer.ElapsedMilliseconds,Is.GreaterThanOrEqualTo(12));a.Execute("ROLLBACK");b.Execute("INSERT INTO t VALUES(3)");
    }

    [Test]
    public void SecureDeleteErasesFreedOverflowPages()
    {
        var vfs=new MemoryVfs();using var db=Database.Open("/erase.db",new(){Vfs=vfs});
        db.Execute("CREATE TABLE t(x);PRAGMA secure_delete=ON;");
        byte[] marker=Enumerable.Repeat((byte)0x5a,20000).ToArray();db.Query("INSERT INTO t VALUES(?)",SqlValue.FromBlob(marker));
        db.Execute("DELETE FROM t;PRAGMA wal_checkpoint(TRUNCATE);");
        for(uint page=1;page<=db.Main.Pager.PageCount;page++){using var lease=db.Main.Pager.ReadPage(page);Assert.That(lease.Span.IndexOf(marker.AsSpan(0,100)),Is.LessThan(0));}
    }

    [Test]
    public void WritableSchemaRepairsMalformedSqlAndDefensiveBlocksIt()
    {
        var vfs=new MemoryVfs();
        using(var db=Database.Open("/repair.db",new(){Vfs=vfs}))db.Execute("CREATE TABLE t(x);PRAGMA writable_schema=ON;UPDATE sqlite_schema SET sql='bad sql' WHERE name='t';");
        using(var db=Database.Open("/repair.db",new(){Vfs=vfs}))
        {
            Assert.Throws<EngineException>(()=>db.Query("SELECT * FROM t"));
            db.Execute("PRAGMA writable_schema=ON;UPDATE sqlite_schema SET sql='CREATE TABLE t(x)' WHERE name='t';PRAGMA writable_schema=RESET;");
            db.Execute("INSERT INTO t VALUES(1)");Assert.That(db.Query("SELECT x FROM t")[0][0].Integer,Is.EqualTo(1));
            db.Defensive=true;db.Execute("PRAGMA writable_schema=ON");Assert.Throws<EngineException>(()=>db.Execute("DELETE FROM sqlite_schema"));
        }
    }

    [Test]
    public void HeapLimitAppliesToBudgetedBuffersAndCanOnlyBeLoweredByPragma()
    {
        long oldSoft=ManagedBufferLimits.Soft,oldHard=ManagedBufferLimits.Hard;
        try
        {
            using var db=Database.Open(":memory:");long ceiling=ManagedBufferLimits.Used+8192;
            Assert.That(db.Query("PRAGMA hard_heap_limit="+ceiling)[0][0].Integer,Is.EqualTo(ceiling));
            Assert.That(db.Query("PRAGMA hard_heap_limit="+(ceiling+8192))[0][0].Integer,Is.EqualTo(ceiling));
            var budget=new ResourceBudget(1_000_000);
            Assert.That(Assert.Throws<EngineException>(()=>budget.Acquire(16384))!.Code,Is.EqualTo(ResultCode.NoMemory));
        }
        finally{ManagedBufferLimits.Soft=oldSoft;ManagedBufferLimits.Hard=oldHard;}
    }
}
