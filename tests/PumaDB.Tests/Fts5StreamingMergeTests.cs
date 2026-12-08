using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class Fts5StreamingMergeTests
{
    private const string Disabled="INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('deletemerge',0);";
    private static string FileName()=>Path.Combine(Path.GetTempPath(),"puma-stream-merge-"+Guid.NewGuid()+".db");
    // The native oracle remains open in this process across managed reopens.
    // Keep its WAL/shm generation alive instead of deleting it on close.
    private static Database Open(string path)=>Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
    private static void Delete(string path){foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    private static void Same(Database db,NativeDatabase native,string sql)
    {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));}
    private static bool HasMerge(ReadOnlySpan<byte> bytes)
    {
        int at=4;bool v2=bytes[at..].StartsWith(new byte[]{255,0,0,1});if(v2)at+=4;
        int levels=FtsVarint.Int(bytes,ref at,true);_=FtsVarint.Read(bytes,ref at,true);_=FtsVarint.Read(bytes,ref at,true);bool result=false;
        for(int level=0;level<levels;level++)
        {result|=FtsVarint.Int(bytes,ref at,true)>0;int n=FtsVarint.Int(bytes,ref at,true);for(int i=0;i<n;i++)for(int f=0;f<(v2?8:3);f++)_=FtsVarint.Read(bytes,ref at,true);}
        return result;
    }
    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void LimitReturnsBeforeUnneededContinuationAndDoesNotCachePartialResults(string detail)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,detail="+detail+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<2000) INSERT INTO f(rowid,a) SELECT x,'alpha' FROM r");
            using(var db=Open(path))
            {
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 1");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 4 OFFSET 700");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=1997 ORDER BY rowid");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid<4 ORDER BY rowid");
                Same(db,native,"SELECT count(*),sum(rowid) FROM f WHERE f MATCH 'alpha'");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 2");
            }
            long last=native.Query("SELECT max(id) FROM f_data WHERE id>10 AND (id & 68719476736)=0").Rows.Single()[0].Integer;
            native.Execute("UPDATE f_data SET block=x'00000001' WHERE id="+last);
            using(var db=Open(path))
            {
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 1");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid<3 ORDER BY rowid");
                Assert.That(db.TryExecute("SELECT count(*) FROM f WHERE f MATCH 'alpha'"),Is.EqualTo(ResultCode.CorruptVtab));
            }
        }
        finally{Delete(path);}
    }
    [TestCase("full",false)] [TestCase("column",false)] [TestCase("none",false)]
    [TestCase("full",true)] [TestCase("column",true)] [TestCase("none",true)]
    public void ManagedPartialMergesPersistRollbackAndResumeInEitherEngine(string detail,bool contentless)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+(contentless?",content='',contentless_delete=1":"")+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',128)");
            for(int batch=0;batch<4;batch++)native.Execute($"BEGIN;WITH RECURSIVE r(x) AS(VALUES({batch*200+1}) UNION ALL SELECT x+1 FROM r WHERE x<{(batch+1)*200}) INSERT INTO f(rowid,a,b) SELECT x,'alpha token'||x,'beta delta group'||(x%31) FROM r;COMMIT");
            native.Execute("DELETE FROM f WHERE rowid%23=0;UPDATE f SET a='replacement',b='delta' WHERE rowid%29=0");
            using(var db=Open(path))
            {
                db.Execute("INSERT INTO f(f,rank) VALUES('merge',-1)");
                Assert.That(HasMerge(db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes),Is.True,"A one-page request must persist an unfinished merge, not compact the entire index.");
                native.Execute("INSERT INTO f(f) VALUES('integrity-check');INSERT INTO f(f,rank) VALUES('merge',1)");
                foreach(string term in new[]{"alpha","beta","delta","token37","to*","replacement OR group4"})Same(db,native,"SELECT rowid FROM f WHERE f MATCH '"+term+"' ORDER BY rowid");
                byte[] before=db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes.ToArray();
                db.Execute("BEGIN;SAVEPOINT s;INSERT INTO f(f,rank) VALUES('merge',1);ROLLBACK TO s;RELEASE s;COMMIT");
                Assert.That(db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes.ToArray(),Is.EqualTo(before));
                Assert.That(db.TryExecute("INSERT INTO f(f,rank) VALUES('merge',1),('invalid-command',1)"),Is.EqualTo(ResultCode.Error));
                Assert.That(db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes.ToArray(),Is.EqualTo(before));
                db.Execute("DELETE FROM f WHERE rowid%19=0;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(1,'alpha newest','beta'),(801,'alpha added','beta')");
                native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            }
            using(var db=Open(path))
            {
                int steps=0;
                while(HasMerge(db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes))
                {Assert.That(++steps,Is.LessThan(300));db.Execute("INSERT INTO f(f,rank) VALUES('merge',4)");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");}
                db.Execute("INSERT INTO f(f) VALUES('optimize')");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                foreach(string term in new[]{"alpha","beta","delta","token37","to*","replacement OR group4"})Same(db,native,"SELECT rowid FROM f WHERE f MATCH '"+term+"' ORDER BY rowid");
                Assert.That(db.Query("SELECT count(DISTINCT segid) FROM f_idx").Single()[0].Integer,Is.EqualTo(1));
                native.Execute("DELETE FROM f WHERE rowid=1;INSERT INTO f(f) VALUES('optimize')");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid");
                db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            }
        }
        finally{Delete(path);}
    }

    [TestCase(false,64)] [TestCase(true,64)]
    [TestCase(false,32)] [TestCase(true,32)]
    [TestCase(false,127)] [TestCase(true,127)]
    [TestCase(false,65536)] [TestCase(true,65536)]
    public void StreamingMergesPreserveOverflowPositionsAndSignedRowids(bool contentless,int pageSize)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2'"+(contentless?",content='',contentless_delete=1":"")+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+")");
            string text="alpha "+string.Join(' ',Enumerable.Repeat("gap",300))+" alpha "+string.Join(' ',Enumerable.Repeat("beta",400));
            long[] ids=[long.MinValue,-600,-1,0,1,600,long.MaxValue];
            foreach(long id in ids)
            {
                var result=native.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,'alpha beta')",NativeValue.From(id),NativeValue.From(text));
                Assert.That(result.ResultCode,Is.Zero,result.Error);
            }
            native.Execute("DELETE FROM f WHERE rowid=-1");
            using var db=Open(path);
            foreach(string query in new[]{"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 1","SELECT rowid FROM f WHERE f MATCH 'a:alpha' ORDER BY rowid","SELECT rowid FROM f WHERE f MATCH '^alpha' ORDER BY rowid","SELECT rowid FROM f WHERE f MATCH 'beta' ORDER BY rowid"})Same(db,native,query);
            db.Execute("INSERT INTO f(f,rank) VALUES('merge',-1)");
            int steps=0;
            do
            {
                native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha + beta' ORDER BY rowid");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'beta' ORDER BY rowid");
                if(!HasMerge(db.Query("SELECT block FROM f_data WHERE id=10").Single()[0].Bytes))break;
                Assert.That(++steps,Is.LessThan(100));db.Execute("INSERT INTO f(f,rank) VALUES('merge',1)");
            }while(true);
        }
        finally{Delete(path);}
    }

    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void AutomaticAndCrisisMergesRemainNativeReadableAcrossLevels(string detail)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,content='',contentless_delete=1,detail="+detail+");INSERT INTO f(f,rank) VALUES('pgsz',64);INSERT INTO f(f,rank) VALUES('crisismerge',4)");
            using var db=Open(path);
            for(int i=1;i<=160;i++)
            {
                db.Query("INSERT INTO f(rowid,a) VALUES(?1,?2)",SqlValue.FromInteger(i),SqlValue.FromText("alpha token"+i+" group"+(i%7)));
                if(i%7==0)db.Query("DELETE FROM f WHERE rowid=?1",SqlValue.FromInteger(i-3));
                if(i%20==0)
                {
                    native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                    foreach(string term in new[]{"alpha","group3","token17"})Same(db,native,"SELECT rowid FROM f WHERE f MATCH '"+term+"' ORDER BY rowid");
                }
            }
            db.Execute("INSERT INTO f(f) VALUES('optimize')");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That(db.Query("SELECT count(DISTINCT segid) FROM f_idx").Single()[0].Integer,Is.EqualTo(1));
        }
        finally{Delete(path);}
    }

    [TestCase("full",4050,false,true)] [TestCase("column",4050,false,true)] [TestCase("none",4050,false,true)]
    [TestCase("full",128,false,true)] [TestCase("full",4050,true,true)] [TestCase("full",4050,false,false)]
    public void CompleteWriteCacheMergesRetainOriginsRollbackAndBudgetFallback(string detail,int pageSize,bool largePositions,bool contentless)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL");
            using var db=Open(path);
            db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,"+(contentless?"content='',contentless_delete=1,":"")+"prefix='2 3',detail="+detail+");INSERT INTO f(f,rank) VALUES('pgsz',"+pageSize+")");
            string words=largePositions?string.Join(' ',Enumerable.Repeat("alpha beta",700)):"alpha beta";
            db.Execute("BEGIN");
            for(int i=1;i<=256;i++)db.Query("INSERT INTO f(rowid,a) VALUES(?1,?2)",SqlValue.FromInteger(i),SqlValue.FromText(words+" token"+i));
            db.Execute("COMMIT;BEGIN;SAVEPOINT s;DELETE FROM f WHERE rowid<=100;INSERT INTO f(f) VALUES('flush');ROLLBACK TO s;RELEASE s;COMMIT");
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            Assert.That(db.Query("SELECT count(*) FROM f WHERE f MATCH 'alpha'").Single()[0].Integer,Is.EqualTo(256));
            db.Execute("DELETE FROM f WHERE rowid<=200;INSERT INTO f(rowid,a) VALUES(257,'alpha added')");
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            foreach(string term in new[]{"alpha","al*","beta","token230"})Same(db,native,"SELECT rowid FROM f WHERE f MATCH '"+term+"' ORDER BY rowid");
            native.Execute("DELETE FROM f WHERE rowid=230;INSERT INTO f(f) VALUES('optimize')");
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid");
            db.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally{Delete(path);}
    }
}
