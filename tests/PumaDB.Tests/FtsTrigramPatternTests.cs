using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class FtsTrigramPatternTests
{
    [TestCase("full",0),TestCase("column",0),TestCase("none",0)]
    [TestCase("full",1),TestCase("column",1),TestCase("none",1)]
    public void TrigramCandidatesRetainTheCompleteLikeAndGlobResidual(string detail,int sensitive)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"CREATE VIRTUAL TABLE f USING fts5(x,y,tokenize='trigram case_sensitive {sensitive}',detail={detail})";
        db.Execute(setup);native.Execute(setup);
        foreach(string text in new[]{"abcdefg","ABcDeFg","abefcdg","abcXYZdef","αβγδε","a𐐀bcdef","abc[]def","abc_def","a\"bcdef","abcdefg\0suffix"})
        {
            const string insert="INSERT INTO f VALUES(?1,'other abc')";
            db.Query(insert,SqlValue.FromText(text));native.Query(insert,NativeValue.From(text));
        }
        foreach(string op in new[]{"LIKE","GLOB"})
        foreach(string pattern in new[]{"%abc%","%ABc%","*abc*","*ABc*","abc%def","abc*def","%bc%","*bc*","abc_def","abc?def","abc[]]def","abc[^x]def","abc[xyz]def","abc[","%αβγ%","*αβγ*","%𐐀bc%","*a\"bc*","abc%","abc*","%","*","","abc\0ignored"})
        {
            string sql=$"SELECT rowid,x FROM f WHERE x {op} ?1 ORDER BY rowid";
            var expected=native.Query(sql,NativeValue.From(pattern));
            Assert.That(expected.ResultCode,Is.Zero,expected.Error);
            BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql,SqlValue.FromText(pattern)));
        }
        const string escaped="SELECT rowid FROM f WHERE x LIKE '%abc!_def%' ESCAPE '!' ORDER BY rowid";
        BuiltinFunctionTests.AssertRows(native.Query(escaped).Rows,db.Query(escaped));
    }

    [TestCase("full"),TestCase("column"),TestCase("none")]
    public void SelectiveTrigramPatternAvoidsScanningTheContentTable(string detail)
    {
        using var db=Database.Open(":memory:");
        db.Execute($"CREATE VIRTUAL TABLE f USING fts5(x,tokenize=trigram,detail={detail});"+
            "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2000) "+
            "INSERT INTO f SELECT CASE WHEN x=1500 THEN 'unique needle here' ELSE 'ordinary haystack' END FROM n");
        int work=0;db.SetProgressHandler(1,()=>{work++;return false;});
        var indexed=db.Query("SELECT rowid FROM f WHERE x LIKE '%needle%'");int filtered=work;work=0;
        var scan=db.Query("SELECT rowid FROM f WHERE +x LIKE '%needle%'");int scanned=work;
        db.SetProgressHandler(0,null);
        Assert.That(indexed.Single()[0].ToInteger(),Is.EqualTo(1500));
        Assert.That(scan.Single()[0].ToInteger(),Is.EqualTo(1500));
        Assert.That(filtered,Is.LessThan(scanned/10),$"Index work {filtered}; content scan work {scanned}");
    }
}
