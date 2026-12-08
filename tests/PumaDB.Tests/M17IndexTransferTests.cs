using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class M17IndexTransferTests
{
    [TestCase(512,0,"UTF-8"),TestCase(512,1,"UTF-16le"),TestCase(512,2,"UTF-16be")]
    [TestCase(1024,0,"UTF-16be"),TestCase(2048,1,"UTF-8"),TestCase(4096,2,"UTF-16le")]
    [TestCase(8192,0,"UTF-8"),TestCase(16384,1,"UTF-16be"),TestCase(32768,2,"UTF-16le"),TestCase(65536,1,"UTF-8")]
    public void StreamingIndexAndWithoutRowidPreservePromotedOverflowKeys(int pageSize,int vacuum,string encoding)
    {
        var fs=new MemoryVfs();
        int sourceSize=pageSize==1024?4096:1024;
        using var source=Database.Open("/source",new(){Vfs=fs,Storage=new(){PageSize=sourceSize,CachePages=1,UndoMemoryBytes=1024}});
        using var destination=Database.Open("/destination",new(){Vfs=fs,Storage=new(){PageSize=pageSize,CachePages=1,UndoMemoryBytes=1024}});
        source.Execute($"PRAGMA encoding='{encoding}';PRAGMA auto_vacuum={vacuum};"+
            "CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT,b BLOB,g AS(length(b)) STORED);CREATE INDEX ti ON t(k COLLATE NOCASE DESC,g,id);"+
            "CREATE TABLE w(k TEXT COLLATE NOCASE,id,b,PRIMARY KEY(k DESC,id)) WITHOUT ROWID;CREATE INDEX wi ON w(id DESC);"+
            "CREATE TABLE empty(k PRIMARY KEY) WITHOUT ROWID;CREATE TABLE tiny(k PRIMARY KEY) WITHOUT ROWID;INSERT INTO tiny VALUES(0),(1);"+
            "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<1300) "+
            "INSERT INTO t(id,k,b) SELECT i-700,printf('%04d',i%113)||'é🙂'||CASE WHEN i%17=0 THEN printf('%0300d',i) ELSE '' END,zeroblob(CASE WHEN i%23=0 THEN 9000 ELSE 20 END) FROM c;"+
            "INSERT INTO w SELECT k,id,b FROM t;PRAGMA application_id=12345;PRAGMA user_version=71");
        destination.Execute("CREATE TABLE old(x);INSERT INTO old VALUES(9)");
        using(var cancelled=source.BeginBackup(destination)){Assert.That(cancelled.Step(1),Is.EqualTo(ResultCode.Ok));}
        Assert.That(destination.Query("SELECT * FROM old")[0][0].Integer,Is.EqualTo(9));
        using(var backup=source.BeginBackup(destination))
        {
            ResultCode code;do{code=backup.Step(11);}while(code==ResultCode.Ok);
            Assert.That(code,Is.EqualTo(ResultCode.Done));Assert.That(backup.RemainingPages,Is.Zero);
        }
        Assert.That(destination.Query("PRAGMA page_size")[0][0].Integer,Is.EqualTo(pageSize));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        Assert.That(destination.Query("PRAGMA freelist_count")[0][0].Integer,Is.Zero);
        string directory=StorageTests.NewDirectory();
        try
        {
            string path=Path.Combine(directory,"index-transfer.db");File.WriteAllBytes(path,destination.Serialize());
            using var native=new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text,Is.EqualTo("ok"));
            foreach(string sql in new[]{"SELECT id,k,g,length(b) FROM t ORDER BY id",
                "SELECT id,k,g FROM t INDEXED BY ti ORDER BY k COLLATE NOCASE DESC,g,id",
                "SELECT k,id,length(b) FROM w ORDER BY k DESC,id","SELECT id,k FROM w INDEXED BY wi ORDER BY id DESC",
                "SELECT * FROM tiny ORDER BY k","SELECT * FROM empty","PRAGMA encoding","PRAGMA auto_vacuum","PRAGMA user_version","PRAGMA application_id"})
                SqlEngineTests.AssertRows(native.Query(sql).Rows,source.Query(sql));
            native.Execute("INSERT INTO w VALUES('native',9999,x'01');DELETE FROM w WHERE id%19=0;VACUUM");
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text,Is.EqualTo("ok"));
        }
        finally{Directory.Delete(directory,true);}
    }

    [Test]
    public void EverySmallLastPageBoundaryKeepsTinyLeafAndInteriorCells()
    {
        var fs=new MemoryVfs();
        using var source=Database.Open("/source",new(){Vfs=fs,Storage=new(){PageSize=1024}});
        source.Execute("CREATE TABLE w(k PRIMARY KEY) WITHOUT ROWID");
        int previous=0;
        foreach(int count in new[]{0,1,2,3,61,62,63,64,82,83,84,85,86,127,128,129,200,500,2000})
        {
            for(int i=previous;i<count;i++)source.Execute("INSERT INTO w VALUES("+i+")");
            previous=count;
            using var destination=Database.Open("/dest-"+count,new(){Vfs=fs,Storage=new(){PageSize=512,CachePages=1}});
            source.BackupTo(destination);
            Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"),"count="+count);
            Assert.That(destination.Query("SELECT k FROM w ORDER BY k").Select(r=>r[0].Integer),Is.EqualTo(Enumerable.Range(0,count).Select(i=>(long)i)));
        }
    }

    [Test]
    public void RebuildRejectsRepeatedChildWithoutPublishingPartialDestination()
    {
        using var fixture=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        fixture.Execute("CREATE TABLE w(k PRIMARY KEY) WITHOUT ROWID;WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<400) INSERT INTO w SELECT i FROM c");
        uint root=(uint)fixture.Query("SELECT rootpage FROM sqlite_schema WHERE name='w'")[0][0].Integer;
        byte[] image=fixture.Serialize();int at=checked((int)(root-1)*512);
        Assert.That(image[at],Is.EqualTo(2));
        int cell=BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(at+12));
        uint left=BinaryPrimitives.ReadUInt32BigEndian(image.AsSpan(at+cell));
        BinaryPrimitives.WriteUInt32BigEndian(image.AsSpan(at+8),left);
        using var corrupt=Database.Deserialize(image);
        var fs=new MemoryVfs();using var destination=Database.Open("/destination",new(){Vfs=fs,Storage=new(){PageSize=1024}});
        destination.Execute("CREATE TABLE old(x);INSERT INTO old VALUES(99)");
        using(var backup=corrupt.BeginBackup(destination))
            Assert.That(backup.TryStep(),Is.EqualTo(ResultCode.Corrupt));
        Assert.That(destination.Query("SELECT * FROM old")[0][0].Integer,Is.EqualTo(99));
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [Test]
    public void OrdinaryLeavesStayFullWhileOnlyTheFinalDividerNeedsLookahead()
    {
        var fs=new MemoryVfs();
        using var source=Database.Open("/source",new(){Vfs=fs,Storage=new(){PageSize=1024}});
        source.Execute("CREATE TABLE w(k TEXT PRIMARY KEY) WITHOUT ROWID;WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<1200) INSERT INTO w SELECT printf('%080d',i) FROM c");
        using var destination=Database.Open("/destination",new(){Vfs=fs,Storage=new(){PageSize=512}});
        source.BackupTo(destination);
        byte[] image=destination.Serialize();List<int> leaves=[];
        for(int page=1;page<image.Length/512;page++)if(image[page*512]==10)
            leaves.Add(BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(page*512+3)));
        Assert.That(leaves.Count,Is.GreaterThan(100));
        Assert.That(leaves.Count(n=>n==5),Is.GreaterThan(leaves.Count-3),
            "Keeping a tail-safe divider must not leave a key-sized hole in every ordinary leaf.");
        Assert.That(destination.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        Assert.That(destination.Query("SELECT count(*) FROM w")[0][0].Integer,Is.EqualTo(1200));
    }
}
