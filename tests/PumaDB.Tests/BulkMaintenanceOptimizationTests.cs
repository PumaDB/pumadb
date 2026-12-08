using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class BulkMaintenanceOptimizationTests
{
    [TestCase(512)][TestCase(65536)]
    public void RolledBackAllocationDoesNotRetainOldPageSize(int pageSize)
    {
        using var db=Database.Open(":memory:");
        db.Execute("BEGIN;CREATE TABLE discarded(x);INSERT INTO discarded VALUES(zeroblob(12000));ROLLBACK;");
        Assert.That(db.Query("PRAGMA page_count")[0][0].Integer,Is.EqualTo(1));
        db.Execute($"PRAGMA page_size={pageSize}");
        Assert.That(db.Main.Pager.PageSize,Is.EqualTo(pageSize));
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB);CREATE INDEX ti ON t(v);INSERT INTO t VALUES(1,zeroblob(12000)),(2,x'ff');");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        string directory=StorageTests.NewDirectory();
        try
        {
            string path=Path.Combine(directory,"resized.db");File.WriteAllBytes(path,db.Serialize());using var native=new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text,Is.EqualTo("ok"));
            foreach(string sql in new[]{"SELECT id,length(v) FROM t ORDER BY id","SELECT id FROM t INDEXED BY ti ORDER BY v","PRAGMA page_size"})
                SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
        finally{Directory.Delete(directory,true);}
    }

    [TestCase(512)][TestCase(4096)]
    public void VacuumIntoUsesOneRebuildAndMatchesSqliteMetadata(int pageSize)
    {
        string directory=StorageTests.NewDirectory();var vfs=new MemoryVfs();
        try
        {
            using var source=Database.Open("/source",new(){Vfs=vfs});using var native=new NativeDatabase(Path.Combine(directory,"native-source.db"));
            const string setup="PRAGMA journal_mode=WAL;PRAGMA application_id=112233;PRAGMA user_version=44;CREATE TABLE t(id INTEGER PRIMARY KEY,v,g AS(length(v)) STORED);CREATE INDEX ti ON t(g);INSERT INTO t(id,v) VALUES(1,'a'),(99,'café');PRAGMA schema_version=991";
            source.Execute(setup);native.Execute(setup);
            string expected=Path.Combine(directory,"native.db");
            native.Execute($"PRAGMA page_size={pageSize};VACUUM INTO '{expected}'");
            source.Execute($"PRAGMA page_size={pageSize};VACUUM INTO '/output'");
            using var actual=Database.Open("/output",new(){Vfs=vfs});using var reference=new NativeDatabase(expected);
            foreach(string sql in new[]{"SELECT * FROM t ORDER BY id","PRAGMA page_size","PRAGMA schema_version","PRAGMA application_id","PRAGMA user_version","PRAGMA integrity_check"})
                SqlEngineTests.AssertRows(reference.Query(sql).Rows,actual.Query(sql));
            Assert.That(source.Query("PRAGMA schema_version")[0][0].Integer,Is.EqualTo(991));
        }
        finally{Directory.Delete(directory,true);}
    }

    [TestCase(512,0)][TestCase(512,1)][TestCase(512,2)][TestCase(4096,1)][TestCase(65536,0)]
    public void BoundedTableRebuildCrossesInteriorLevelsAndPreservesNativeFiles(int pageSize,int vacuum)
    {
        var vfs=new MemoryVfs();
        using var source=Database.Open("/source",new(){Vfs=vfs,Storage=new(){PageSize=1024,CachePages=1,UndoMemoryBytes=1024}});
        using var destination=Database.Open("/destination",new(){Vfs=vfs,Storage=new(){PageSize=pageSize,CachePages=1,UndoMemoryBytes=1024}});
        source.Execute($"PRAGMA auto_vacuum={vacuum};CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB,g AS(length(v)) STORED);"+
            "CREATE INDEX ti ON t(g DESC,id);CREATE TABLE empty(x);CREATE TABLE one(x);INSERT INTO one VALUES('café');"+
            "CREATE TABLE w(a TEXT,b,PRIMARY KEY(a DESC)) WITHOUT ROWID;INSERT INTO w VALUES('é',42),('other',99);"+
            "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<6000) INSERT INTO t(id,v) SELECT i-3001,zeroblob(CASE WHEN i%97=0 THEN 8000 ELSE 120+i%13 END) FROM c;"+
            "INSERT INTO t(id,v) VALUES(-9223372036854775808,x'00'),(9223372036854775807,x'ff');PRAGMA user_version=901");
        destination.Execute("CREATE TABLE old(x);INSERT INTO old VALUES(7)");
        using(var cancelled=source.BeginBackup(destination)){Assert.That(cancelled.Step(1),Is.EqualTo(ResultCode.Ok));}
        Assert.That(destination.Query("SELECT x FROM old")[0][0].Integer,Is.EqualTo(7));
        using(var backup=source.BeginBackup(destination))
        {
            uint previous=backup.RemainingPages;ResultCode code;
            do { code=backup.Step(7); Assert.That(previous-backup.RemainingPages,Is.InRange(0u,7u)); previous=backup.RemainingPages; }while(code==ResultCode.Ok);
            Assert.That(code,Is.EqualTo(ResultCode.Done));
        }
        Assert.That(destination.Query("PRAGMA page_size")[0][0].Integer,Is.EqualTo(pageSize));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        Assert.That(destination.Query("PRAGMA freelist_count")[0][0].Integer,Is.Zero);
        string directory=StorageTests.NewDirectory();
        try
        {
            string path=Path.Combine(directory,"rebuilt.db");File.WriteAllBytes(path,destination.Serialize());using var native=new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text,Is.EqualTo("ok"));
            foreach(string sql in new[]{"SELECT id,length(v),g FROM t ORDER BY id","SELECT id,g FROM t INDEXED BY ti ORDER BY g DESC,id",
                "SELECT * FROM empty","SELECT * FROM one","SELECT * FROM w ORDER BY a","PRAGMA user_version","PRAGMA auto_vacuum"})
                SqlEngineTests.AssertRows(native.Query(sql).Rows,source.Query(sql));
        }
        finally{Directory.Delete(directory,true);}
    }
}
