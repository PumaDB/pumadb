using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsNearTests
{
    [TestCase("NEAR(alpha beta,0)")]
    [TestCase("NEAR(alpha beta,2)")]
    [TestCase("NEAR(alpha alpha beta,0)")]
    [TestCase("NEAR(\"alpha beta\" alpha,1)")]
    [TestCase("NEAR(alpha beta gamma,3)")]
    [TestCase("NEAR(alpha)")]
    [TestCase("NEAR(al* beta,2)")]
    [TestCase("a:NEAR(alpha beta,1)")]
    [TestCase("{a b}:NEAR(alpha beta,2)")]
    [TestCase("NEAR(alpha beta,2) OR gamma")]
    [TestCase("NEAR(alpha beta,2) NOT gamma")]
    [TestCase("NEAR(alpha beta,2) AND NEAR(beta gamma,1)")]
    [TestCase("NEAR(\"\" alpha)")]
    [TestCase("NEAR(alpha \"\")")]
    [TestCase("NEAR(\"\")")]
    [TestCase("NEAR(\"...\" alpha)")]
    [TestCase("NEAR(\"\" \"...\")")]
    [TestCase("NEAR(\"\" alpha \"...\" beta \"\",2) OR gamma")]
    public void StreamingNearKeepsEveryAcceptedHitAcrossColumnsBoundsAndWarmReads(string expression)
    {
        // A file shared with the native oracle permits a cold managed cursor
        // for each query, including the auxiliary consumers of accepted hits.
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-near-"+Guid.NewGuid()+".db");
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,b,prefix=2);INSERT INTO f(f,rank) VALUES('pgsz',64);"+
                "INSERT INTO f(rowid,a,b) VALUES(-99,'alpha beta alpha beta gamma','beta alpha'),(0,'alpha alpha beta beta alpha','gamma alpha beta'),(8,'alpha x x beta','beta gamma alpha'),(100,'alpha','beta'),(9223372036854775807,'beta alpha beta alpha','alpha gamma beta');"+
                "WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<100) INSERT INTO f(rowid,a,b) SELECT x+1000,CASE x%3 WHEN 0 THEN 'alpha beta alpha beta gamma' WHEN 1 THEN 'beta x alpha gamma beta' ELSE 'gamma alpha alpha beta' END,CASE x%2 WHEN 0 THEN 'alpha beta gamma' ELSE 'beta alpha' END FROM s;");
            foreach(string projection in new[]{"rowid","rowid,bm25(f)","rowid,highlight(f,0,'[',']'),highlight(f,1,'[',']'),snippet(f,-1,'[',']','...',8)"})
            foreach(string suffix in new[]{"ORDER BY rowid","AND rowid<=1075 ORDER BY rowid DESC","ORDER BY rowid LIMIT 3 OFFSET 2"})
            {
                string sql=$"SELECT {projection} FROM f WHERE f MATCH '{expression}' {suffix}";
                using var db=Database.Open(path);
                for(int pass=0;pass<2;pass++)BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
                using var statement=db.Prepare(sql).Statement!;
                Assert.That(statement.Step(),Is.AnyOf(ResultCode.Row,ResultCode.Done));statement.Reset();
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase("NEAR(\"\" alpha \"...\" beta \"\",0) OR gamma","alpha,beta,gamma")]
    [TestCase("gamma OR NEAR(\"\" alpha \"...\" beta \"\",0)","gamma,alpha,beta")]
    public void EmptyNearPhrasesKeepAuxiliaryPhraseNumbersContiguous(string expression,string tokens)
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE f USING fts5(body);INSERT INTO f VALUES('alpha beta gamma')");
        using var registration=db.RegisterFtsFunction("inspect",(context,_)=>
        {
            Assert.That(context.PhraseCount,Is.EqualTo(3));
            Assert.That(Enumerable.Range(0,3).Select(context.PhraseSize),Is.EqualTo(new[]{1,1,1}));
            Assert.That(string.Join(',',Enumerable.Range(0,3).Select(p=>System.Text.Encoding.UTF8.GetString(context.QueryToken(p,0)))),Is.EqualTo(tokens));
            Assert.That(context.Instances.Select(i=>i.Phrase).Distinct().Order(),Is.EqualTo(new[]{0,1,2}));
            return SqlValue.FromInteger(context.RowId);
        });
        for(int pass=0;pass<2;pass++)
            Assert.That(db.Query("SELECT inspect(f) FROM f WHERE f MATCH ?1",SqlValue.FromText(expression)).Single()[0].Integer,Is.EqualTo(1));
    }
}
