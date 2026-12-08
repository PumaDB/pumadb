using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts5ExpressionStreamTests
{
    [TestCase("full",false)][TestCase("column",false)][TestCase("none",false)][TestCase("full",true)]
    public void ColdCompoundQueriesRetainNativeRowsBoundsAndAuxiliaryValues(string detail,bool contentless)
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-expression-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))
            {
                native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix='2',detail="+detail+(contentless?",content='',contentless_delete=1":"")+");INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('pgsz',64)");
                for(int batch=0;batch<4;batch++)native.Execute($"WITH RECURSIVE s(x) AS (VALUES({batch*550}) UNION ALL SELECT x+1 FROM s WHERE x<{batch*550+549}) INSERT INTO f(rowid,a,b) SELECT x-100,CASE x%4 WHEN 0 THEN 'alpha beta gamma' WHEN 1 THEN 'alpha gap beta alpha' WHEN 2 THEN 'beta alpha alpha' ELSE 'gamma delta beta' END||' prefix'||(x%5),CASE x%3 WHEN 0 THEN 'alpha beta' ELSE 'gamma gap delta' END FROM s");
                native.Execute("DELETE FROM f WHERE rowid%13=0;INSERT OR REPLACE INTO f(rowid,a,b) VALUES(0,'replacement alpha beta','prefixother'),(123,'alpha gap gamma beta','alpha beta')");
                Assert.That(native.Query("SELECT count(*) FROM f WHERE f MATCH 'pre*'").Rows[0][0].Integer,Is.GreaterThan(2000));
            }
            string[] basic=["alpha AND beta","alpha OR gamma","alpha NOT beta","(alpha OR gamma) AND (beta NOT delta)","pre*","pr* OR alpha","absent OR alpha","alpha NOT absent","absent AND alpha","alpha AND alpha"];
            string[] positional=["\"alpha beta\"","\"alpha alpha\"","NEAR(alpha beta,0)","NEAR(alpha beta gamma,2)","NEAR(\"alpha beta\" gamma,2)","a : (alpha OR beta)","{a b}:^alpha","NEAR(alpha pr*,3)","\"alpha\" + \"beta\"", "a:alpha NOT b:beta"];
            using var reference=new NativeDatabase(path);
            foreach(string expression in detail=="full"?basic.Concat(positional):basic)
            foreach(bool descending in new[]{false,true})
            {
                using var managed=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
                string tail=$" FROM f WHERE f MATCH '{expression}' AND rowid>-87 AND rowid<=2003 ORDER BY rowid {(descending?"DESC":"ASC")} LIMIT 11 OFFSET 7";
                var expected=reference.Query("SELECT rowid"+tail);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                BuiltinFunctionTests.AssertRows(expected.Rows,managed.Query("SELECT rowid"+tail));
                if(detail=="full" && !contentless)
                {
                    // A new connection forces the streaming path even when
                    // snippets/ranking ask for global query statistics.
                    using var auxiliary=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
                    string sql="SELECT rowid,highlight(f,0,'[',']'),snippet(f,-1,'[',']','...',8),bm25(f)"+tail;
                    expected=reference.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                    BuiltinFunctionTests.AssertRows(expected.Rows,auxiliary.Query(sql));
                }
                // Completing and repeating the query tests stream admission,
                // warm cache ownership and immutable active borrowers.
                string full=$"SELECT rowid FROM f WHERE f MATCH '{expression}' ORDER BY rowid";
                BuiltinFunctionTests.AssertRows(reference.Query(full).Rows,managed.Query(full));
                BuiltinFunctionTests.AssertRows(reference.Query(full).Rows,managed.Query(full));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [Test]
    public void EarlyDisposalSnapshotChangesAndSameConnectionReseekRemainValid()
    {
        string path=Path.Combine(Path.GetTempPath(),"puma-expression-snapshot-"+Guid.NewGuid()+".db");
        try
        {
            using(var native=new NativeDatabase(path))native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a);WITH RECURSIVE s(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<1000) INSERT INTO f(rowid,a) SELECT x,'alpha beta gamma' FROM s");
            using var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});
            for(int i=0;i<100;i++){using var early=db.Prepare("SELECT rowid FROM f WHERE f MATCH '\"alpha beta\" OR gamma' LIMIT 1").Statement!;Assert.That(early.Step(),Is.EqualTo(ResultCode.Row));Assert.That(early.GetInt64(0),Is.EqualTo(1));}
            using(var reader=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha AND beta' ORDER BY rowid").Statement!)
            {
                Assert.That(reader.Step(),Is.EqualTo(ResultCode.Row));Assert.That(reader.GetInt64(0),Is.EqualTo(1));
                using(var writer=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}}))writer.Execute("DELETE FROM f WHERE rowid=2;INSERT INTO f(rowid,a) VALUES(1001,'alpha beta')");
                Assert.That(reader.Step(),Is.EqualTo(ResultCode.Row));Assert.That(reader.GetInt64(0),Is.EqualTo(2),"The existing cursor retains its WAL snapshot.");
            }
            Assert.That(db.Query("SELECT rowid FROM f WHERE f MATCH 'alpha AND beta' ORDER BY rowid LIMIT 2")[1][0].Integer,Is.EqualTo(3));
            using var own=db.Prepare("SELECT rowid FROM f WHERE f MATCH 'alpha AND beta' ORDER BY rowid").Statement!;
            Assert.That(own.Step(),Is.EqualTo(ResultCode.Row));db.Execute("DELETE FROM f WHERE rowid=3");
            Assert.That(own.Step(),Is.EqualTo(ResultCode.Row));Assert.That(own.GetInt64(0),Is.EqualTo(4));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
