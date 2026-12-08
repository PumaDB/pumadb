using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

public sealed class Fts4BasicGrammarTests
{
    [TestCase("*lOl* *h4h*"),TestCase("*"),TestCase("*a"),TestCase("a*b")]
    [TestCase("*a*b"),TestCase("*\"abc\""),TestCase("\"abc\"*"),TestCase("\"ab*c\"")]
    [TestCase("abc *"),TestCase("abc*"),TestCase("\"abc\" *")]
    public void PrefixMarkersFollowNativeBasicPhraseBoundaries(string expression)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE f USING fts4(x);"+
            "INSERT INTO f VALUES('abc'),('abcd'),('ab c'),('abc c'),('lol h4h'),('a b'),('a b ab');";
        db.Execute(setup);native.Execute(setup);
        string sql="SELECT rowid,x FROM f WHERE f MATCH '"+expression+"' ORDER BY rowid";
        var expected=native.Query(sql);
        Assert.That(expected.ResultCode,Is.Zero);
        BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
    }
}
