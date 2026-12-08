using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts5PackedCursorTests
{
    private static string FileName()=>Path.Combine(Path.GetTempPath(),"puma-fts-packed-"+Guid.NewGuid()+".db");
    private static Database Open(string path)=>Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
    private static void Delete(string path){foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    private static void Same(Database db,NativeDatabase native,string sql,string? oracle=null)
    {
        var expected=native.Query(oracle??sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error+" / "+sql);
        try{BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));}catch{TestContext.WriteLine(sql);throw;}
    }
    private static void Fixture(NativeDatabase native,string options="")
    {
        native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2'"+options+");"+
            "WITH RECURSIVE r(x) AS(VALUES(-550) UNION ALL SELECT x+1 FROM r WHERE x<550) INSERT INTO f(rowid,a,b) SELECT x*3,CASE WHEN x%2=0 THEN 'alpha gap' ELSE 'gap alpha' END||' token'||(x+551),CASE WHEN x%3=0 THEN 'alpha beta' ELSE 'beta' END FROM r;"+
            "INSERT INTO f(rowid,a,b) VALUES(-9223372036854775808,'alpha','beta'),(9223372036854775807,'alpha','alpha');");
    }

    [TestCase("full",false)] [TestCase("column",false)] [TestCase("none",false)]
    [TestCase("full",true)] [TestCase("column",true)] [TestCase("none",true)]
    public void CompletedCacheSupportsBothDirectionsAndExactSqlBounds(string detail,bool contentless)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);Fixture(native,",detail="+detail+(contentless?",content='',contentless_delete=1":""));
            native.Execute("DELETE FROM f WHERE rowid%17=0");using var db=Open(path);
            foreach(string warmDirection in new[]{"DESC","ASC"})
            {
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid "+warmDirection);
                foreach(string order in new[]{"ASC","DESC"})
                foreach(string bound in new[]{"3","'3'","'3.1'","-3.1","0.0","NULL","'text'","x'33'","9223372036854775807","-9223372036854775808","9.223372036854776e18","-9.223372036854776e18"})
                foreach(string op in new[]{"=",">",">=","<","<="})
                {
                    string sql=$"SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid{op}{bound} ORDER BY rowid {order} LIMIT 13";
                    // Native FTS5 omits noninteger equality and may treat it as
                    // unbounded. The port retains exact SQL filtering; docsize
                    // has exactly the same live rowids for this all-alpha term.
                    Same(db,native,sql,op=="="?$"SELECT id FROM f_docsize WHERE id{op}{bound} ORDER BY id {order} LIMIT 13":null);
                }
                foreach(string bounds in new[]{"rowid>=-30 AND rowid<30","rowid>30 AND rowid<=-30","rowid=3 AND rowid<3","rowid>9223372036854775807","rowid<-9223372036854775808"})
                foreach(string order in new[]{"ASC","DESC"})
                    Same(db,native,$"SELECT rowid FROM f WHERE f MATCH 'alpha' AND {bounds} ORDER BY rowid {order}");
            }
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC");
        }
        finally{Delete(path);}
    }

    [TestCase(false)] [TestCase(true)]
    public void CachedPositionFiltersStayLazyAndKeepAuxiliaryPositions(bool contentless)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);Fixture(native,contentless?",content='',contentless_delete=1":"");using var db=Open(path);
            foreach(string match in new[]{"alpha","al*"})Same(db,native,$"SELECT rowid FROM f WHERE f MATCH '{match}' ORDER BY rowid");
            foreach(string match in new[]{"b:alpha","a:^alpha","b:^alpha","a:al*","b:al*"})
            foreach(string order in new[]{"ASC","DESC"})
            foreach(string range in new[]{""," AND rowid>-1500 AND rowid<1500"," AND rowid>0 AND rowid<3"})
                Same(db,native,"SELECT rowid"+(contentless?"":",highlight(f,0,'[',']'),highlight(f,1,'[',']')")+$" FROM f WHERE f MATCH '{match}'{range} ORDER BY rowid {order} LIMIT 11 OFFSET 3");
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC");
        }
        finally{Delete(path);}
    }

    [Test]
    public void BorrowedRowsSurviveEvictionSnapshotsAndReseekAfterWrites()
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);Fixture(native);using var db=Open(path);
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha'");
            using(var descending=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid<1600 ORDER BY rowid DESC").Statement!)
            using(var ascending=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid>-1600 ORDER BY rowid").Statement!)
            {
                Assert.That(descending.Step(),Is.EqualTo(ResultCode.Row));Assert.That(descending.GetInt64(0),Is.EqualTo(1599));
                Assert.That(ascending.Step(),Is.EqualTo(ResultCode.Row));Assert.That(ascending.GetInt64(0),Is.EqualTo(-1599));
                for(int i=1;i<=140;i++)Same(db,native,$"SELECT rowid FROM f WHERE f MATCH 'token{i}'");
                Assert.That(descending.Step(),Is.EqualTo(ResultCode.Row));Assert.That(descending.GetInt64(0),Is.EqualTo(1596));
                Assert.That(ascending.Step(),Is.EqualTo(ResultCode.Row));Assert.That(ascending.GetInt64(0),Is.EqualTo(-1596));
            }
            const string last="SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 1";
            db.Execute("BEGIN");Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha'");
            native.Execute("DELETE FROM f WHERE rowid=9223372036854775807");
            Assert.That(db.Query(last).Single()[0].Integer,Is.EqualTo(long.MaxValue));db.Execute("COMMIT");Same(db,native,last);
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha'");
            using(var cursor=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' AND rowid<1600 ORDER BY rowid DESC").Statement!)
            {
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(1599));
                db.Execute("DELETE FROM f WHERE rowid=1596;INSERT INTO f(rowid,a,b) VALUES(1598,'alpha','alpha');INSERT INTO f(f) VALUES('flush')");
                db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha'"); // Publish a new immutable cache before reseek.
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(1598));
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(1593));
            }
            native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
        }
        finally{Delete(path);}
    }

    [TestCase("full")] [TestCase("column")] [TestCase("none")]
    public void SharedReverseLeafOffsetsKeepIndependentCursorPositions(string detail)
    {
        string path=FileName();
        try
        {
            using var native=new NativeDatabase(path);Fixture(native,",detail="+detail);using var db=Open(path);
            using var cursor=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC").Statement!;
            Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(long.MaxValue));
            // Exercise hits on the same immutable offsets, different terms in
            // the same leaf, both directions, and eviction by other terms.
            for(int i=0;i<12;i++)
            {
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid DESC LIMIT 3");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'beta' ORDER BY rowid DESC LIMIT 3");
                Same(db,native,$"SELECT rowid FROM f WHERE f MATCH 'token{i+1}' ORDER BY rowid DESC LIMIT 1");
                Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'alpha' ORDER BY rowid LIMIT 3");
                Assert.That(cursor.Step(),Is.EqualTo(ResultCode.Row));Assert.That(cursor.GetInt64(0),Is.EqualTo(1650-i*3));
            }
            Same(db,native,"SELECT rowid FROM f WHERE f MATCH 'beta' ORDER BY rowid DESC");
        }
        finally{Delete(path);}
    }
}
