using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsAuxiliaryTests
{
    [TestCase(1)][TestCase(4)][TestCase(12)][TestCase(64)]
    [TestCase(-1)][TestCase(-17)][TestCase(-64)]
    public void Fts4SnippetMasksPreserveFragmentScoringAndBoundaryHighlights(int length)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string create="CREATE VIRTUAL TABLE f USING fts4(a,b,tokenize=unicode61)";db.Execute(create);native.Execute(create);
        string[] documents=[string.Join(' ',Enumerable.Range(0,160).Select(i=>i%19==0?"alpha":i%13==0?"beta":i%7==0?"café":"word")),
            string.Join(' ',Enumerable.Range(0,70).Select(i=>"term"+i)),string.Join(' ',Enumerable.Repeat("alpha",70)),"alpha beta café",""];
        for(int i=0;i<documents.Length;i++)
        {
            const string insert="INSERT INTO f(a,b) VALUES(?1,?2)";string a=documents[i],b=documents[(i+1)%documents.Length];
            native.Query(insert,NativeValue.From(a),NativeValue.From(b));db.Query(insert,SqlValue.FromText(a),SqlValue.FromText(b));
        }
        string[] queries=["alpha","alpha OR beta OR café","\"alpha beta\" OR café","alpha NEAR/10 beta","alpha NOT beta",
            string.Join(" OR ",Enumerable.Range(0,70).Select(i=>"term"+i)),"\""+string.Join(' ',Enumerable.Repeat("alpha",70))+"\""];
        foreach(string query in queries)foreach(int column in new[]{-1,0,1})
        {
            string sql=$"SELECT rowid,snippet(f,'[',']','…',{column},{length}) FROM f WHERE f MATCH ?1 ORDER BY rowid";
            TestContext.WriteLine($"{column}/{length}: {query}");
            BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(query)).Rows,db.Query(sql,SqlValue.FromText(query)));
        }
    }

    [Test]
    public void Fts4OptimizeFunctionUsesStreamingMergeAndPreservesNoWorkResult()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        void Both(string sql){db.Execute(sql);native.Execute(sql);}
        Both("CREATE VIRTUAL TABLE f USING fts4(a,prefix='2,3');INSERT INTO f(f) VALUES('automerge=0')");
        for(int i=0;i<6;i++)Both($"INSERT INTO f(rowid,a) VALUES({i},'common alpha token{i}')");
        const string sql="SELECT optimize(f) FROM f WHERE f MATCH 'common' LIMIT 1";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        string before=string.Join(';',db.Query("SELECT level,idx,hex(root) FROM f_segdir ORDER BY level,idx").Select(r=>string.Join('|',r.Select(v=>v.ToString()))));
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        Assert.That(string.Join(';',db.Query("SELECT level,idx,hex(root) FROM f_segdir ORDER BY level,idx").Select(r=>string.Join('|',r.Select(v=>v.ToString())))),Is.EqualTo(before));
        Both("INSERT INTO f(f) VALUES('integrity-check')");
    }
}
