using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M17SqlSourceTests
{
    [Test]
    public void ChangingSourcesCanRewarmWithoutRetainingStaleText()
    {
        using var db=Database.Open(":memory:");
        for(int i=0;i<80;i++)
        {
            string sql="SELECT "+i+";"+new string(' ',5000)+i;
            using var statement=db.Prepare(Encoding.UTF8.GetBytes(sql)).Statement!;
            Assert.That(statement.Sql,Is.EqualTo(sql));Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(i));
        }
        string stable="SELECT 123;"+new string(' ',5000);
        for(int i=0;i<80;i++){using var statement=db.Prepare(Encoding.UTF8.GetBytes(stable)).Statement!;Assert.That(statement.Sql,Is.EqualTo(stable));}
    }

    [Test]
    public void LargeBatchPreservesRetainedSuffixes()
    {
        using var db=Database.Open(":memory:");List<Statement> retained=[];
        db.SetTrace(TraceEvents.Statement,e=>retained.Add(e.Statement!));
        const string first="SELECT 'é';";string sql=string.Concat(Enumerable.Repeat(first,5000));
        byte[] bytes=Encoding.UTF8.GetBytes(sql);
        Assert.That(db.TryExecute(bytes),Is.EqualTo(ResultCode.Ok));Array.Clear(bytes);
        Assert.That(retained,Has.Count.EqualTo(5000));
        foreach(int i in new[]{0,3700,4000,4500,4999})Assert.That(retained[i].Sql,Is.EqualTo(sql[(i*first.Length)..]));
    }
    [Test]
    public void RepeatedUtf8SourcesStillObserveMutationLimitsAndIndependentBindings()
    {
        using var db=Database.Open(":memory:");
        byte[] bytes=Encoding.UTF8.GetBytes("SELECT ?1+1 AS value;"+new string(' ',5000));
        for(int i=0;i<5;i++){using var warm=db.Prepare(bytes).Statement!;Assert.That(warm.Sql,Does.StartWith("SELECT ?1+1"));}
        using var first=db.Prepare(bytes).Statement!;first.Bind(1,10);
        bytes[10]=(byte)'2';using var second=db.Prepare(bytes).Statement!;second.Bind(1,20);
        Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));Assert.That(first.GetInt64(0),Is.EqualTo(11));
        Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));Assert.That(second.GetInt64(0),Is.EqualTo(22));
        db.Limits.Set(LimitCategory.SqlLength,bytes.Length-1);
        Assert.That(db.Prepare(bytes).Code,Is.EqualTo(ResultCode.TooBig));
        Assert.That(first.Sql,Does.StartWith("SELECT ?1+1"));
        Assert.That(second.Sql,Does.StartWith("SELECT ?1+2"));
    }

    [TestCase("SELECT ';' AS x;",20)]
    [TestCase("SELECT ?1 /* ; */ AS x;",0)]
    [TestCase("; ; -- ;\n SELECT 'é😀' AS \"名\";",0)]
    [TestCase("SELECT [;] FROM missing;",0)]
    [TestCase("CREATE TEMP TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO t VALUES(1); SELECT CASE WHEN 1 THEN ';' END; END;",0)]
    [TestCase("EXPLAIN CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END;",0)]
    public void FirstStatementBoundariesRemainExactWithRetainedTails(string first,int padding)
    {
        string sql=new string(' ',padding)+first+new string(' ',4096)+" SELECT 'tail';";
        var parsed=SqlParser.Parse(sql);
        string prefix=Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(sql).AsSpan(0,parsed.TailOffset));
        Assert.That(prefix,Is.EqualTo(new string(' ',padding)+first));
        Assert.That(SqlParser.Parse(prefix!).TailOffset,Is.EqualTo(Encoding.UTF8.GetByteCount(prefix!)));
    }

    [TestCase(250),TestCase(255),TestCase(256),TestCase(257)]
    public void ProbeBoundaryAndMalformedBytesKeepFullSqlAndOriginalByteTail(int position)
    {
        byte[] bytes=[..Encoding.UTF8.GetBytes("SELECT '"+new string('x',position)),0xff,0xe2,0x82,
            ..Encoding.UTF8.GetBytes("😀';"+new string(' ',4096)+" SELECT 2;")];
        string expected=Encoding.UTF8.GetString(bytes);
        using var db=Database.Open(":memory:");
        using var native = new NativeDatabase();
        var parsed=native.InspectPrepare(bytes);
        byte[] original=bytes.ToArray();
        var prepared=db.Prepare(bytes);Assert.That(prepared.Code,Is.EqualTo(ResultCode.Ok));
        var statement=prepared.Statement!;Array.Clear(bytes);
        Assert.That(prepared.ConsumedUtf8Bytes,Is.EqualTo(parsed.Tail));
        Assert.That(statement.GetSqlUtf8(), Is.EqualTo(original));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        statement.Dispose();Assert.That(statement.Sql,Is.EqualTo(expected));
    }

    [Test]
    public void SourceSurvivesTraceBindingResetExplainAndDisposal()
    {
        using var db=Database.Open(":memory:");
        string first="SELECT ?1 AS \"é\";",sql=first+new string(' ',5000)+"SELECT 2;";
        var bytes=Encoding.UTF8.GetBytes(sql);var prepared=db.Prepare(bytes);var statement=prepared.Statement!;
        Array.Clear(bytes);List<string> traced=[];
        db.SetTrace(TraceEvents.Statement,e=>traced.Add(e.Statement!.Sql));
        statement.Bind(1,7);Assert.That(statement.ExpandedSql,Is.EqualTo("SELECT 7 AS \"é\";"));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(7));
        statement.Reset();statement.Bind(1,9);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0),Is.EqualTo(9));statement.Reset();
        Assert.That(statement.SetExplainMode(1),Is.EqualTo(ResultCode.Ok));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Dispose();
        Assert.That(statement.Sql,Is.EqualTo(sql));Assert.That(traced,Has.All.EqualTo(sql));
    }

    [Test]
    public void BatchRetainsEachSuffixAndStopsAtFirstError()
    {
        using var db=Database.Open(":memory:");List<Statement> retained=[];
        db.SetTrace(TraceEvents.Statement,e=>retained.Add(e.Statement!));
        string sql="SELECT 'é;'; SELECT 2; SELECT broken FROM;"+new string(' ',5000)+" SELECT 4;";
        Assert.That(db.TryExecute(sql),Is.EqualTo(ResultCode.Error));
        Assert.That(retained,Has.Count.EqualTo(2));
        Assert.That(retained[0].Sql,Is.EqualTo(sql));
        Assert.That(retained[1].Sql,Is.EqualTo(sql[sql.IndexOf(';',sql.IndexOf(';')+1)..][1..]));
        Assert.That(db.Query("SELECT 5")[0][0].Integer,Is.EqualTo(5));
    }
}
