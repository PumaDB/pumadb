using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts5SeekTests
{
    private const string Disabled="INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('deletemerge',0);";
    private static string FileName()=>Path.Combine(Path.GetTempPath(),"puma-fts-seek-"+Guid.NewGuid()+".db");
    private static Database Open(string path)=>Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
    private static void Delete(string path){foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    private static void Same(Database db,NativeDatabase native,string sql)
    {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error+" / "+sql);try{BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));}catch{TestContext.WriteLine(sql);throw;}}
    private static void Fresh(string path,NativeDatabase native,string sql){using var db=Open(path);Same(db,native,sql);}

    [TestCase("full",false)] [TestCase("column",false)] [TestCase("none",false)]
    [TestCase("full",true)] [TestCase("column",true)] [TestCase("none",true)]
    public void NativeDoclistTreeSeeksAndReverseMergePreserveRows(string detail,bool contentless)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+(contentless?",content='',contentless_delete=1":"")+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);");
            native.Execute("WITH RECURSIVE r(x) AS(VALUES(-3000) UNION ALL SELECT x+1 FROM r WHERE x<6000) INSERT INTO f(rowid,a,b) SELECT x*3,'alpha gap alpha','beta alpha' FROM r;");
            Assert.That(native.Query("SELECT count(*) FROM f_data WHERE (id & 68719476736)!=0 AND (id & 66571993088)!=0").Rows.Single()[0].Integer,Is.GreaterThan(0),"Exercise multi-level doclist indexes.");
            native.Execute("DELETE FROM f WHERE rowid%29=0;UPDATE f SET a='replacement alpha',b='beta' WHERE rowid%31=0;INSERT INTO f(rowid,a,b) VALUES(-9223372036854775808,'alpha','beta'),(9223372036854775807,'alpha','beta');");
            foreach(string match in new[]{"alpha","al*","beta"})
            foreach(string suffix in new[]{"ORDER BY rowid DESC LIMIT 1","ORDER BY rowid DESC LIMIT 70 OFFSET 100","AND rowid>=15555 ORDER BY rowid LIMIT 50","AND rowid<=-7000 ORDER BY rowid DESC LIMIT 50","AND rowid>0 AND rowid<120 ORDER BY rowid DESC","AND rowid=933 ORDER BY rowid DESC","AND rowid=934 ORDER BY rowid","AND rowid<-8990 ORDER BY rowid DESC","AND rowid>=18000 ORDER BY rowid DESC"})
                Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH '"+match+"' "+suffix);
            using(var db=Open(path))
            {
                // A completed descending stream must publish ascending cache
                // keys and retain each row's positions in the correct order.
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid");
                if(detail=="full" && !contentless)Same(db,native,"SELECT rowid,highlight(f,0,'[',']') FROM f WHERE f MATCH 'alpha' AND rowid>=17990 ORDER BY rowid DESC");
                db.Execute("INSERT INTO f(f,rank) VALUES('merge',-1)");
                native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            }
            Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=15000 ORDER BY rowid DESC LIMIT 100");
            Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH 'beta' AND rowid<=0 ORDER BY rowid DESC LIMIT 100");
        }
        finally{Delete(path);}
    }

    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void ManagedSegmentsWithoutDoclistIndexesSupportBothDirectionsAndTypedBounds(string detail)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);native.Execute("PRAGMA journal_mode=WAL");
            using(var db=Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);");
                db.Execute("WITH RECURSIVE r(x) AS(VALUES(-200) UNION ALL SELECT x+1 FROM r WHERE x<500) INSERT INTO f(rowid,a,b) SELECT x*2,'aardvark alpha','alpha zebra' FROM r;");
                db.Execute("INSERT INTO f(rowid,a,b) VALUES(-9223372036854775808,'alpha','zebra'),(9223372036854775807,'alpha','zebra');INSERT INTO f(f) VALUES('optimize')");
            }
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
            foreach(string match in new[]{"aardvark","alpha","zebra","al*"})
            foreach(string order in new[]{"ASC","DESC"})
            foreach(string bound in new[]{"1","'1'","'1.1'","-1.1","0.0","NULL","'text'","x'31'","9223372036854775807","-9223372036854775808","9.223372036854776e18"})
            foreach(string op in new[]{"=",">",">=","<","<="})
            {
                // Native FTS5 omits noninteger equality and treats it as an
                // unbounded MATCH (fts5GetRowidLimit). Preserve the port's
                // existing strict equality contract in this performance pass.
                if(op=="=" && bound is not ("1" or "'1'" or "9223372036854775807" or "-9223372036854775808"))continue;
                Fresh(path,native,$"SELECT rowid FROM f WHERE f MATCH '{match}' AND rowid{op}{bound} ORDER BY rowid {order} LIMIT 3");
            }
            Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC");
        }
        finally{Delete(path);}
    }

    [TestCase(false)] [TestCase(true)]
    public void ReversePositionsCrossPagesWithoutLosingLeafState(bool contentless)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b"+(contentless?",content='',contentless_delete=1":"")+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);");
            string words="alpha "+string.Join(' ',Enumerable.Repeat("gap",300))+" alpha "+string.Join(' ',Enumerable.Repeat("beta",400));
            foreach(long id in new[]{long.MinValue,-600,-1,0,1,600,long.MaxValue})
                Assert.That(native.Query("INSERT INTO f(rowid,a,b) VALUES(?1,?2,'alpha beta')",NativeValue.From(id),NativeValue.From(words)).ResultCode,Is.Zero);
            native.Execute("INSERT INTO f(f) VALUES('optimize')");
            foreach(string match in new[]{"a:alpha","^alpha","beta"})
                Fresh(path,native,"SELECT rowid"+(contentless?"":",highlight(f,0,'[',']')")+" FROM f WHERE f MATCH '"+match+"' ORDER BY rowid DESC");
            Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH 'beta' AND rowid<=0 ORDER BY rowid DESC");
        }
        finally{Delete(path);}
    }

    [TestCase("full")] [TestCase("none")]
    public void IndexedSeeksDoNotReadUnneededEarlierPostingLeaves(string detail)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,detail="+detail+");"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<9000) INSERT INTO f(rowid,a) SELECT x,'alpha' FROM r;");
            long first=native.Query("SELECT min(id) FROM f_data WHERE id>10 AND (id & 68719476736)=0").Rows.Single()[0].Integer;
            native.Execute("UPDATE f_data SET block=x'00000001' WHERE id="+(first+1));
            Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=8990 ORDER BY rowid LIMIT 1");
            Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 1");
            using var db=Open(path);Assert.That(db.TryExecute("SELECT count(*) FROM f WHERE f MATCH 'alpha'"),Is.EqualTo(ResultCode.CorruptVtab));
        }
        finally{Delete(path);}
    }

    [Test]
    public void SecureDeleteStaleDoclistBoundsUseLeafTraversal()
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<1000) INSERT INTO f(rowid,a) SELECT x,'alpha beta' FROM r;INSERT INTO f(f,rank) VALUES('secure-delete',1);DELETE FROM f WHERE rowid>300 OR rowid<100;");
            foreach(string term in new[]{"alpha","beta"})
            foreach(string suffix in new[]{"ORDER BY rowid DESC","AND rowid>=250 ORDER BY rowid","AND rowid<=150 ORDER BY rowid DESC"})
                Fresh(path,native,"SELECT rowid FROM f WHERE f MATCH '"+term+"' "+suffix);
        }
        finally{Delete(path);}
    }

    [Test]
    public void LimitedQueryPageReusePreservesSnapshotsRollbackAndActiveCursors()
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<1000) INSERT INTO f(rowid,a) SELECT x,'alpha beta' FROM r;");
            using var db=Open(path);
            const string last="SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 1";
            for(int i=0;i<3;i++)Same(db,native,last);
            using(var cursor=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC").Statement!)
            {
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(1000));
                for(int i=1;i<12;i++)Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'beta' AND rowid>="+(i*70)+" LIMIT 1");
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(999),"Eviction cannot invalidate an active cursor's owned leaf.");
            }
            db.Execute("BEGIN");Assert.That(db.Query(last).Single()[0].Integer,Is.EqualTo(1000));
            native.Execute("DELETE FROM f WHERE rowid=1000;INSERT INTO f(rowid,a) VALUES(5000,'alpha beta')");
            Assert.That(db.Query(last).Single()[0].Integer,Is.EqualTo(1000));db.Execute("COMMIT");Same(db,native,last);
            db.Execute("BEGIN;SAVEPOINT s;DELETE FROM f WHERE rowid=5000;INSERT INTO f(f) VALUES('flush')");
            Assert.That(db.Query(last).Single()[0].Integer,Is.EqualTo(999));db.Execute("ROLLBACK TO s;RELEASE s;COMMIT");Same(db,native,last);
            using(var cursor=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC").Statement!)
            {
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(5000));
                db.Execute("INSERT INTO f(rowid,a) VALUES(4000,'alpha beta');DELETE FROM f WHERE rowid=999");
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(4000));
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(998));
            }
            Same(db,native,last);native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally{Delete(path);}
    }

    [TestCase("02")] [TestCase("0001ff")] [TestCase("00808080808080808080")]
    public void MalformedDoclistIndexesReportCorruptionOnlyWhenNeeded(string bytes)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);"+Disabled+"INSERT INTO f(f,rank) VALUES('pgsz',64);WITH RECURSIVE r(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM r WHERE x<1000) INSERT INTO f(rowid,a) SELECT x,'alpha' FROM r;");
            long id=native.Query("SELECT min(id) FROM f_data WHERE (id & 68719476736)!=0").Rows.Single()[0].Integer;
            native.Execute("UPDATE f_data SET block=x'"+bytes+"' WHERE id="+id);
            using var db=Open(path);
            Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha' LIMIT 1").Single()[0].Integer,Is.EqualTo(1));
            Assert.That(db.TryExecute("SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>=900 LIMIT 1"),Is.EqualTo(ResultCode.CorruptVtab));
            Assert.That(db.TryExecute("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 1"),Is.EqualTo(ResultCode.CorruptVtab));
        }
        finally{Delete(path);}
    }
}
