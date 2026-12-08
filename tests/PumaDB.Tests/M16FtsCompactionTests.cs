using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M16FtsCompactionTests
{
    [Test]
    public void Fts4OptimizeKeepsCompletedSegmentsAndIncludesPendingWrites()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(a,prefix='2,3',languageid=lid);INSERT INTO f(f) VALUES('automerge=0');"+
            "INSERT INTO f(rowid,a,lid) VALUES(1,'common alpha',0),(2,'common beta',1);"+
            "INSERT INTO f(rowid,a,lid) VALUES(3,'common gamma',0),(4,'common delta',1);";
        db.Execute(setup);native.Execute(setup);
        for(int i=0;i<6;i++)db.Execute("INSERT INTO f(f) VALUES('merge=16,2')");
        string Segments()=>string.Join(';',db.Query("SELECT level,idx,start_block,end_block,hex(root) FROM f_segdir ORDER BY level,idx").Select(r=>string.Join(',',r.Select(v=>v.ToString()))));
        string before=Segments();
        Assert.That(db.Query("SELECT max(n) FROM (SELECT count(*) n FROM f_segdir GROUP BY level/1024)")[0][0].ToInteger(),Is.EqualTo(1));
        db.Execute("INSERT INTO f(f) VALUES('optimize')");Assert.That(Segments(),Is.EqualTo(before));
        const string change="BEGIN;INSERT INTO f(rowid,a,lid) VALUES(5,'common epsilon',0);INSERT INTO f(f) VALUES('optimize');COMMIT";
        db.Execute(change);native.Execute(change);
        Assert.That(db.Query("SELECT max(n) FROM (SELECT count(*) n FROM f_segdir GROUP BY level/1024)")[0][0].ToInteger(),Is.EqualTo(1));
        foreach(int language in new[]{0,1})
        {
            const string sql="SELECT rowid FROM f WHERE f MATCH 'common' AND lid=?1 ORDER BY rowid";
            SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From((long)language)).Rows,db.Query(sql,SqlValue.FromInteger(language)));
        }
    }

    [Test]
    public void Fts4CompactionPreservesLanguagesAndRollsBackLateCommandFailure()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(a,languageid=lid,prefix='2,3');INSERT INTO f(f) VALUES('automerge=0')";
        db.Execute(setup);native.Execute(setup);
        for(int batch=0;batch<12;batch++)
        {
            string insert=$"INSERT INTO f(rowid,a,lid) VALUES({batch*2+1},'common alpha',{batch%3}),({batch*2+2},'common beta',{batch%3})";
            db.Execute(insert);native.Execute(insert);
        }
        string Before()=>string.Join(';',db.Query("SELECT level,idx,hex(root),start_block,end_block FROM f_segdir ORDER BY level,idx").Select(r=>string.Join(',',r.Select(v=>v.ToString()))));
        string before=Before();
        Assert.That(db.TryExecute("INSERT INTO f(f) VALUES('merge=1,2'),('invalid-command')"),Is.EqualTo(ResultCode.Error));
        Assert.That(Before(),Is.EqualTo(before));
        for(int i=0;i<8;i++)db.Execute("INSERT INTO f(f) VALUES('merge=1,2')");
        for(int language=0;language<3;language++)foreach(string term in new[]{"common","al*","beta"})
        {
            const string sql="SELECT rowid,a FROM f WHERE f MATCH ?1 AND lid=?2 ORDER BY rowid";
            SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(term),NativeValue.From((long)language)).Rows,db.Query(sql,SqlValue.FromText(term),SqlValue.FromInteger(language)));
        }
    }

    [TestCase(false),TestCase(true)]
    public void Fts4SiblingCompactionPreservesTombstonesOtherLevelsAndNativeExchange(bool descending)
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-m16-fts4-"+Guid.NewGuid()+".db");
        try
        {
            using(var db=Database.Open(path))
            {
                db.Execute("CREATE VIRTUAL TABLE f USING fts4(a,b,prefix='2,3',order="+(descending?"DESC":"ASC")+");INSERT INTO f(f) VALUES('automerge=0')");
                for(int batch=0;batch<36;batch++)
                {
                    db.Execute("BEGIN");
                    for(int i=0;i<4;i++)db.Query("INSERT OR REPLACE INTO f(rowid,a,b) VALUES(?1,?2,'common second')",SqlValue.FromInteger((batch*4+i)%61-5),SqlValue.FromText("common alpha token"+batch));
                    db.Execute("COMMIT");
                }
                db.Execute("DELETE FROM f WHERE rowid IN(-5,0,7,19);BEGIN;SAVEPOINT keep;INSERT INTO f(f) VALUES('merge=1,2');ROLLBACK TO keep;RELEASE keep;COMMIT");
                for(int i=0;i<12;i++)db.Execute("INSERT INTO f(f) VALUES('merge=1,2')");
                Assert.That(db.TryCheckpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));
            }
            using(var native=new NativeDatabase(path))native.Execute("INSERT INTO f(f) VALUES('integrity-check');INSERT INTO f(rowid,a,b) VALUES(999,'native common','second');INSERT INTO f(f) VALUES('merge=2,2')");
            using(var db=Database.Open(path))using(var native=new NativeDatabase(path))
            {
                foreach(string query in new[]{"common","alpha","token*","\"common second\"","native","a:alpha","common NEAR/3 alpha"})
                {
                    const string sql="SELECT rowid,a,b FROM f WHERE f MATCH ?1 ORDER BY rowid";
                    SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(query)).Rows,db.Query(sql,SqlValue.FromText(query)));
                }
                db.Execute("INSERT INTO f(f) VALUES('optimize')");native.Execute("INSERT INTO f(f) VALUES('integrity-check')");
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase("full"),TestCase("column"),TestCase("none")]
    public void Fts5ReadMetadataRemainsSnapshotLocalAcrossPendingAndSavepoints(string detail)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"CREATE VIRTUAL TABLE f USING fts5(a,b,detail={detail},prefix='2 3',content='',contentless_delete=1);"+
            "INSERT INTO f(rowid,a,b) VALUES(9,'common alpha','common'),(-1,'common beta','delta'),(2,'common alpha','beta');";
        db.Execute(setup);native.Execute(setup);
        foreach(string command in new[]{"BEGIN","SAVEPOINT s","DELETE FROM f WHERE rowid=9","INSERT INTO f(rowid,a,b) VALUES(9,'common gamma','delta')","ROLLBACK TO s","RELEASE s","COMMIT"})
        {
            db.Execute(command);native.Execute(command);
            foreach(string term in new[]{"common","alpha","co*","beta OR delta","common NOT gamma"})
            {
                const string sql="SELECT rowid FROM f WHERE f MATCH ?1 ORDER BY rowid DESC";
                SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(term)).Rows,db.Query(sql,SqlValue.FromText(term)));
            }
        }
    }
}
