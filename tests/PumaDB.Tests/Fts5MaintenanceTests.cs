using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class Fts5MaintenanceTests
{
    private const string Disabled="INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('deletemerge',0);";
    private const long Tombstones=9007199254740992;
    private static void Same(Database db,NativeDatabase native,string sql)
    {
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql+": "+expected.Error);BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
    }
    private static void Check(Database db,NativeDatabase native)
    {
        foreach(string term in new[]{"alpha","beta","gamma","delta","al*","gam*","token17"})Same(db,native,"SELECT rowid,b FROM f WHERE f MATCH '"+term+"' ORDER BY rowid");
        Same(db,native,"SELECT rowid,b FROM f ORDER BY rowid");db.Execute("INSERT INTO f(f) VALUES('integrity-check')");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
    }
    [TestCase("full",32)] [TestCase("column",64)] [TestCase("none",512)] [TestCase("full",4050)]
    public void TombstonesGrowUpgradeAndRoundTripWithNative(string detail,int pageSize)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-tombstones-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1,prefix='2 3',detail="+detail+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+");BEGIN");
                for(int i=0;i<240;i++)db.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,?3)",SqlValue.FromInteger(i*105L),SqlValue.FromText("alpha beta token"+i),SqlValue.FromInteger(i));
                foreach(long id in new[]{long.MinValue,-1L,(long)uint.MaxValue,(long)uint.MaxValue+1,long.MaxValue})db.Query("INSERT INTO f(rowid,a,b) VALUES(?1,'alpha special',?1)",SqlValue.FromInteger(id));db.Execute("COMMIT");
                byte[] leaf=db.Query("SELECT block FROM f_data WHERE id>10 AND id<"+Tombstones+" ORDER BY id LIMIT 1").Single()[0].Bytes.ToArray();
                db.Execute("BEGIN;DELETE FROM f WHERE rowid%210=0;DELETE FROM f WHERE rowid<0 OR rowid>4294967294;COMMIT");
                Assert.That(db.Query("SELECT block FROM f_data WHERE id>10 AND id<"+Tombstones+" ORDER BY id LIMIT 1").Single()[0].Bytes.ToArray(),Is.EqualTo(leaf),"Deletions must retain segment leaves.");
                var pages=db.Query("SELECT block FROM f_data WHERE id>="+Tombstones).Select(r=>r[0].Bytes.ToArray()).ToArray();Assert.That(pages.Length,Is.GreaterThan(0));Assert.That(pages.Any(p=>p[0]==8),Is.True,"Signed/large rowids require 64-bit hash keys.");if(pageSize<=64)Assert.That(pages.Length,Is.GreaterThan(1));
                db.Execute("INSERT OR REPLACE INTO f(rowid,a,b) VALUES(0,'gamma delta',900),(-1,'gamma',901),(105,'gamma delta',902)");
            }
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))
            {
                Check(db,native);native.Execute("INSERT OR REPLACE INTO f(rowid,a,b) VALUES(210,'gamma native',42);DELETE FROM f WHERE rowid=315");Check(db,native);
                db.Execute("INSERT INTO f(f) VALUES('optimize');DELETE FROM f WHERE rowid=210;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(-1,'delta',77)");Check(db,native);
                native.Execute("INSERT INTO f(f) VALUES('optimize');DELETE FROM f WHERE rowid=0");Check(db,native);
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    [TestCase(false)] [TestCase(true)]
    public void PendingRowCancellationAndNestedRollbackPreserveOrigins(bool tinyHash)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        Both("CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1,prefix='2 3');"+Disabled+(tinyHash?"INSERT INTO f(f,rank) VALUES('hashsize',64);":"")+"INSERT INTO f(rowid,a,b) VALUES(1,'alpha',1),(2,'beta',2),(3,'',3);BEGIN;INSERT INTO f(rowid,a,b) VALUES(4,'gamma',4),(5,'',5);SAVEPOINT outer_save");
        Both("DELETE FROM f WHERE rowid IN(1,4,5);INSERT INTO f(rowid,a,b) VALUES(4,'delta',44),(5,'alpha',55);SAVEPOINT inner_save;INSERT INTO f(f) VALUES('flush');UPDATE f SET a='gamma' WHERE rowid=2;INSERT INTO f(f) VALUES('optimize');ROLLBACK TO inner_save");Check(db,native);
        Both("DELETE FROM f WHERE rowid=2;INSERT INTO f(f) VALUES('flush');ROLLBACK TO inner_save;RELEASE inner_save;ROLLBACK TO outer_save");Check(db,native);
        Both("DELETE FROM f WHERE rowid=4;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(1,'gamma',11);RELEASE outer_save;COMMIT");Check(db,native);
        const string failed="INSERT INTO f(rowid,a,b) VALUES(6,'delta',6),(1,'duplicate',1)";
        Assert.That(db.TryExecute(failed),Is.EqualTo(ResultCode.Constraint));Assert.That(native.Query(failed).ResultCode,Is.EqualTo((int)ResultCode.Constraint));Check(db,native);
        Both("INSERT INTO f(rowid,a,b) VALUES(6,'delta',6);DELETE FROM f WHERE rowid=6");Check(db,native);
    }
    [TestCase(0,false)] [TestCase(10,true)] [TestCase(-1,true)] [TestCase(101,false)]
    public void DeleteMergeThresholdControlsCompaction(int threshold,bool expected)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){db.Execute(sql);native.Execute(sql);}
        Both("CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);INSERT INTO f(f,rank) VALUES('deletemerge',"+threshold+");BEGIN");
        for(int i=1;i<=100;i++)Both("INSERT INTO f(rowid,a) VALUES("+i+",'alpha beta')");Both("COMMIT;DELETE FROM f WHERE rowid<=9");
        Assert.That(db.Query("SELECT count(*) FROM f_data WHERE id>="+Tombstones).Single()[0].ToInteger(),Is.GreaterThan(0));
        Both("DELETE FROM f WHERE rowid=10");Same(db,native,"SELECT count(*) FROM f_data WHERE id>="+Tombstones);
        Assert.That(db.Query("SELECT count(*) FROM f_data WHERE id>="+Tombstones).Single()[0].ToInteger(),Is.GreaterThan(0),"Native automatic work starts at a 64-page/deletion quantum, not immediately at the percentage threshold.");
        Both("DELETE FROM f WHERE rowid<=64");Same(db,native,"SELECT count(*) FROM f_data WHERE id>="+Tombstones);
        Assert.That(db.Query("SELECT count(*) FROM f_data WHERE id>="+Tombstones).Single()[0].ToInteger()==0,Is.EqualTo(expected));
        Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'alpha'").Single()[0].ToInteger(),Is.EqualTo(36));Both("INSERT INTO f(f) VALUES('integrity-check')");
    }
    [Test]
    public void AppendAndCompactionRetainDocumentOrigins()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);"+Disabled+"INSERT INTO f(rowid,a) VALUES(1,'alpha');INSERT INTO f(rowid,a) VALUES(2,'beta');INSERT INTO f(rowid,a) VALUES(3,'gamma')");
        long[] origins=db.Query("SELECT origin FROM f_docsize ORDER BY id").Select(r=>r[0].ToInteger()).ToArray();Assert.That(origins,Is.EqualTo(new long[]{1,2,3}));Assert.That(db.Query("SELECT count(DISTINCT segid) FROM f_idx").Single()[0].ToInteger(),Is.EqualTo(3));
        db.Execute("INSERT INTO f(f) VALUES('optimize')");Assert.That(db.Query("SELECT origin FROM f_docsize ORDER BY id").Select(r=>r[0].ToInteger()),Is.EqualTo(origins));
        db.Execute("DELETE FROM f WHERE rowid=1;INSERT INTO f(rowid,a) VALUES(4,'alpha');DELETE FROM f WHERE rowid=2;INSERT INTO f(f) VALUES('integrity-check')");Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha'").Single()[0].ToInteger(),Is.EqualTo(4));
    }
    [Test]
    public void EmptyDocumentsCountTowardDeleteMergeThreshold()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);BEGIN");
        for(int i=1;i<=100;i++)db.Query("INSERT INTO f(rowid,a) VALUES(?1,?2)",SqlValue.FromInteger(i),SqlValue.FromText(i<=50?"alpha":""));db.Execute("COMMIT;DELETE FROM f WHERE rowid<=9;INSERT INTO f(f,rank) VALUES('merge',1)");
        Assert.That(db.Query("SELECT count(*) FROM f_data WHERE id>="+Tombstones).Single()[0].ToInteger(),Is.GreaterThan(0));db.Execute("DELETE FROM f WHERE rowid=60;INSERT INTO f(f,rank) VALUES('merge',1)");
        Assert.That(db.Query("SELECT count(*) FROM f_data WHERE id>="+Tombstones).Single()[0].ToInteger(),Is.Zero);Assert.That(db.Query("SELECT count(*) FROM f").Single()[0].ToInteger(),Is.EqualTo(90));
    }
    [Test]
    public void DeleteAllDiscardsPendingContentlessStateAndCanRollBack()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){native.Execute(sql);db.Execute(sql);}
        Both("CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1);"+Disabled+"INSERT INTO f(rowid,a,b) VALUES(1,'alpha',1);BEGIN;INSERT INTO f(rowid,a,b) VALUES(2,'beta',2);SAVEPOINT s;DELETE FROM f WHERE rowid=1;INSERT INTO f(f) VALUES('delete-all');INSERT INTO f(rowid,a,b) VALUES(3,'gamma',3);ROLLBACK TO s");Check(db,native);
        Both("RELEASE s;INSERT INTO f(f) VALUES('delete-all');INSERT INTO f(rowid,a,b) VALUES(4,'delta',4);COMMIT");Check(db,native);
    }
    [Test]
    public void CorruptHashPlacementIsRejectedByIntegrityCheck()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1);"+Disabled+"INSERT INTO f(rowid,a) VALUES(1,'alpha'),(2,'alpha');DELETE FROM f WHERE rowid=1");
        var row=db.Query("SELECT id,block FROM f_data WHERE id>="+Tombstones).Single();byte[] page=row[1].Bytes.ToArray();Assert.That(page[0],Is.EqualTo(4));
        BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(12),0);BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(20),1);db.Query("UPDATE f_data SET block=?1 WHERE id=?2",SqlValue.FromBlob(page),row[0]);
        Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('integrity-check')"),Is.EqualTo(ResultCode.CorruptVtab));
    }
    [TestCase("full",false)] [TestCase("none",false)] [TestCase("full",true)] [TestCase("none",true)]
    public void NativePartialMergeCanBeDeletedAppendedAndResumed(string detail,bool readFirst)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-partial-merge-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b UNINDEXED,content='',contentless_delete=1,contentless_unindexed=1,detail="+detail+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',512)");
                for(int batch=0;batch<3;batch++)
                {
                    native.Execute("BEGIN");for(int i=1;i<=300;i++){int id=batch*300+i;Assert.That(native.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,?1)",NativeValue.From(id),NativeValue.From("alpha beta token"+id+" term"+(id%47))).ResultCode,Is.Zero);}native.Execute("COMMIT");
                }
                native.Execute("INSERT INTO f(f,rank) VALUES('merge',-1)");
                var bytes=native.Query("SELECT block FROM f_data WHERE id=10").Rows.Single()[0].Blob!;Assert.That(HasMerge(bytes),Is.True,"Fixture must contain a native unfinished merge.");
            }
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))
            {
                if(readFirst)Check(db,native);db.Execute("DELETE FROM f WHERE rowid IN(1,300,301,600,601,900);INSERT INTO f(rowid,a,b) VALUES(901,'gamma delta',901);INSERT INTO f(f,rank) VALUES('deletemerge',0)");
                Assert.That(HasMerge(db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes),Is.True,"Appending/configuration changes must retain native merge state.");Check(db,native);
                native.Execute("INSERT INTO f(f,rank) VALUES('merge',1000);INSERT INTO f(f) VALUES('integrity-check')");Check(db,native);
                db.Execute("DELETE FROM f WHERE rowid=901;INSERT INTO f(f) VALUES('optimize')");Check(db,native);
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    private static bool HasMerge(ReadOnlySpan<byte> bytes)
    {
        int at=8,levels=FtsVarint.Int(bytes,ref at,true);_=FtsVarint.Read(bytes,ref at,true);_=FtsVarint.Read(bytes,ref at,true);bool found=false;
        for(int level=0;level<levels;level++)
        {
            found|=FtsVarint.Int(bytes,ref at,true)>0;int segments=FtsVarint.Int(bytes,ref at,true);
            for(int s=0;s<segments;s++)for(int field=0;field<8;field++)_=FtsVarint.Read(bytes,ref at,true);
        }
        return found;
    }
}
