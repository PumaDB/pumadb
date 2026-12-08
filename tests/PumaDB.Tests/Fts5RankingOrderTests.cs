using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts5RankingOrderTests
{
    [TestCase(""),TestCase(",1,0"),TestCase(",-1,2"),TestCase(",0,0")]
    public void Bm25UsesNativeArithmeticForWeightedPhraseFrequencies(string weights)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts5(a,b);"+
            "INSERT INTO f VALUES('a a b','a'),('a b b','b'),('a','a b a b'),('a b',''),('b','a b b');";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT rowid,bm25(f"+weights+") FROM f('a OR b') ORDER BY rowid";
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero);
        var actual=db.Query(sql);Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length));
        for(int i=0;i<actual.Count;i++)
            Assert.That(actual[i][1].ToReal(),Is.EqualTo(expected.Rows[i][1].Real).Within(1e-15),"row "+(i+1));
    }
}
