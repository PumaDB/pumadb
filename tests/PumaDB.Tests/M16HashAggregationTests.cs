using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16HashAggregationTests
{
    [TestCase(4096),TestCase(65536),TestCase(16777216)]
    public void HashPrefixAndSpilledTailPreserveInputOrderRepresentativesAndMixedKeys(long budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget,Storage=new(){CachePages=1}});
        using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,p);"+
            "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<600) INSERT INTO t SELECT i,"+
            "CASE i%7 WHEN 0 THEN NULL WHEN 1 THEN i%173 WHEN 2 THEN i%173+0.0 WHEN 3 THEN 'a' WHEN 4 THEN 'A' WHEN 5 THEN x'61' ELSE 'z' END,"+
            "CASE i%5 WHEN 0 THEN 1e16 WHEN 1 THEN 1.0 WHEN 2 THEN -1e16 ELSE i END,zeroblob(150) FROM c;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT k,id,count(*),sum(v),avg(v),total(v),p FROM t NOT INDEXED GROUP BY k",
            "SELECT k,id,sum(v*3+id%7) FILTER(WHERE id%3=0) FROM t GROUP BY k HAVING count(*)>2 ORDER BY k DESC",
            "SELECT k COLLATE NOCASE,id,sum(v),count(*) FROM t GROUP BY k COLLATE NOCASE",
            "SELECT id,sum(v) FROM t WHERE id%2=1 GROUP BY id",
            "SELECT k,count(DISTINCT v),sum(v ORDER BY id DESC),median(v) FROM t GROUP BY k"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    [TestCase("UTF-16le"),TestCase("UTF-16be")]
    public void HashAndSpilledTailUseTheSameConnectionEncodingOrder(string encoding)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=4096});using var native=new NativeDatabase();
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(k,v,p);INSERT INTO t VALUES('\ue000',1,zeroblob(700)),('𐀀',2,zeroblob(700)),('\ue000',3,zeroblob(700)),('a',4,zeroblob(700)),('𐀀',5,zeroblob(700));";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT k,sum(v),count(*),p FROM t GROUP BY k ORDER BY k";
        SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    [Test]
    public void GroupStatisticsChooseOnlyStrategyAndInvalidateAfterAnalyze()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=4096});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(k,v);CREATE INDEX tk ON t(k);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<400) INSERT INTO t SELECT i,i FROM c";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT k,sum(v),count(*) FROM t NOT INDEXED GROUP BY k ORDER BY k";
        using var statement=db.Prepare(sql).Statement!;
        foreach(string change in new[]{"ANALYZE","UPDATE t SET k=k%7;ANALYZE","UPDATE sqlite_stat1 SET stat='400 1';ANALYZE sqlite_schema"})
        {
            db.Execute(change);native.Execute(change);var rows=new List<SqlValue[]>();
            while(statement.Step()==ResultCode.Row)rows.Add([statement.CopyValue(0),statement.CopyValue(1),statement.CopyValue(2)]);
            statement.Reset();SqlEngineTests.AssertRows(native.Query(sql).Rows,rows);
        }
    }
    [Test]
    public void DescendingCoveringGroupsRetainRealAffinityAndAscendingPresentation()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v REAL);CREATE INDEX kv ON t(k DESC,v DESC);"+
            "INSERT INTO t VALUES(1,1,4),(2,1,8),(3,2,7),(4,2,NULL),(5,NULL,11),(6,3,13)";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT k,sum(v),avg(v),count(*) FROM t INDEXED BY kv GROUP BY k ORDER BY k",
            "SELECT k,total(v),count(v) FROM t INDEXED BY kv WHERE k>=1 AND k<3 GROUP BY k ORDER BY k DESC",
            "SELECT k,sum(v) FILTER(WHERE v>5),median(v) FROM t INDEXED BY kv GROUP BY k ORDER BY k"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    [Test]
    public void OverflowWaitsForFinalizeAndLaterRealClearsOverflowEvenAcrossExhaustion()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=4096});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(k,v);INSERT INTO t VALUES(1,9223372036854775807),(2,3),(3,4),(1,1),(1,0.5)";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT k,sum(v),avg(v),total(v) FROM t GROUP BY k";
        SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        db.Execute("DELETE FROM t WHERE typeof(v)='real'");
        Assert.That(Assert.Throws<EngineException>(()=>db.Query(sql))!.Message,Does.Contain("overflow"));
    }
    [Test]
    public void CallbacksRunOnceAndResetInterruptAndTinyBudgetsRemainSafe()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=4096});
        db.Execute("CREATE TABLE t(k,v);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<500) INSERT INTO t SELECT i%211,i FROM c");
        int calls=0;using var f=db.RegisterScalar("observe",1,(context,args)=>{calls++;context.SetResult(args[0]);});
        db.Query("SELECT k,sum(observe(v)) FROM t GROUP BY k");Assert.That(calls,Is.EqualTo(500));
        calls=0;db.Query("SELECT k,sum(v) FROM t GROUP BY k HAVING observe(k)>=0");Assert.That(calls,Is.EqualTo(211));
        using var statement=db.Prepare("SELECT k,sum(v) FROM t GROUP BY k").Statement!;
        db.SetProgressHandler(10,()=>true);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Interrupt));
        db.SetProgressHandler(0,null);statement.Reset();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        var retained=statement.CopyValue(1);statement.Reset();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(statement.CopyValue(1),Is.EqualTo(retained));statement.Reset();
        using var collation=db.RegisterCollation("reverse",(a,b)=>-a.SequenceCompareTo(b));
        db.Execute("CREATE TABLE s(k TEXT COLLATE reverse,v);INSERT INTO s VALUES('a',1),('b',2),('a',3)");
        Assert.That(db.Query("SELECT k,sum(v) FROM s GROUP BY k").Select(r=>r[0].GetText()),Is.EqualTo(new[]{"b","a"}));
    }
}
