using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17FtsTokenizerTests
{
    [TestCase("unicode61")]
    [TestCase("unicode61 remove_diacritics 0")]
    [TestCase("unicode61 remove_diacritics 2")]
    [TestCase("unicode61 tokenchars '-_' separators 'X7'")]
    [TestCase("unicode61 categories 'Lu Nd Pc'")]
    [TestCase("unicode61 categories 'L* N* Co Cc'")]
    public void AsciiRunsAndUnicodeBoundariesMatchNative(string options)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE f USING fts5(body,prefix='2 4',tokenize=\""+options+"\");CREATE VIRTUAL TABLE v USING fts5vocab(f,instance)";
        native.Execute(setup);db.Execute(setup);
        string[] documents=[string.Concat(Enumerable.Range(0,128).Select(i=>"a"+(char)i+"Z ")),
            "lower UPPER AbCd café A\u0301bc A界B 😀ascii caféEND trailing\u0301 done",
            new string('A',17000)+" café "+new string('b',33000),"a-b_c X7 z9", "", "\0a\0Z"];
        foreach(string document in documents)
        {
            native.Query("INSERT INTO f VALUES(?1)",NativeValue.From(document));
            db.Query("INSERT INTO f VALUES(?1)",SqlValue.FromText(document));
        }
        BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM v ORDER BY term,doc,col,offset").Rows,db.Query("SELECT * FROM v ORDER BY term,doc,col,offset"));
        foreach(string term in new[]{"ascii","café","upper","ab*","done"})
        {
            const string sql="SELECT rowid,highlight(f,0,'[',']'),snippet(f,0,'[',']','...',8) FROM f WHERE f MATCH ?1 ORDER BY rowid";
            BuiltinFunctionTests.AssertRows(native.Query(sql,NativeValue.From(term)).Rows,db.Query(sql,SqlValue.FromText(term)));
        }
    }

    [Test]
    public void TokenizerScratchIsPrivateToEachReentrantInvocation()
    {
        using var db=Database.Open(":memory:");using var tokenizer=db.CreateFtsTokenizer("unicode61");
        List<string> result=[];byte[] source=Encoding.UTF8.GetBytes("UPPER lower café END");
        tokenizer.Tokenize(source,new(FtsTokenizeFlags.Document),(token,start,end,flags)=>
        {
            string before=Encoding.UTF8.GetString(token);
            tokenizer.Tokenize("NESTED next"u8,new(FtsTokenizeFlags.Query),(inner,_,_,_)=>Assert.That(inner.Length,Is.GreaterThan(0)));
            Assert.That(Encoding.UTF8.GetString(token),Is.EqualTo(before));
            result.Add(before+":"+start+":"+end);
        });
        Assert.That(result,Is.EqualTo(new[]{"upper:0:5","lower:6:11","cafe:12:17","end:18:21"}));
        Assert.That(Encoding.UTF8.GetString(source),Is.EqualTo("UPPER lower café END"));
    }
}
