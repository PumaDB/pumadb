using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16SortOwnershipTests
{
    [TestCase(1024),TestCase(4096),TestCase(16777216)]
    public void SharedKeysAndRecycledSurvivorsMatchAcrossResidentAndSpilledPaths(long budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a,p);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<350) " +
            "INSERT INTO t SELECT i,CASE i%7 WHEN 0 THEN NULL WHEN 1 THEN i%13 WHEN 2 THEN i%13+0.5 WHEN 3 THEN 'A' WHEN 4 THEN 'a' WHEN 5 THEN x'61' ELSE -i END,zeroblob(1200+i%17) FROM c";
        db.Execute(setup);native.Execute(setup);
        foreach(string projection in new[]{"id,a,p","id,a","id,a+1 AS a","id"})
        foreach(string order in new[]{"a,id","a DESC NULLS LAST,id","a COLLATE NOCASE DESC,id DESC"})
        foreach(string limit in new[]{"","LIMIT 17","LIMIT 17 OFFSET 23"})
        {
            string sql=$"SELECT {projection} FROM t NOT INDEXED ORDER BY {order} {limit}";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
        using var s=db.Prepare("SELECT id,a,p FROM t ORDER BY a DESC,id LIMIT 17").Statement!;
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));var retained=s.CopyValue(2);s.Reset();
        db.Execute("UPDATE t SET a='changed',p=x'01'");Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));s.Reset();
        Assert.That(retained.ByteLength,Is.GreaterThanOrEqualTo(1200));
    }
    [Test]
    public void LosingCandidatesStillEvaluateCallbacksAndSubtypesSurviveSpill()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<200) INSERT INTO t SELECT i,i%7 FROM c";
        db.Execute(setup);native.Execute(setup);
        int calls=0;using var function=db.RegisterScalar("observe",1,(context,args)=>{calls++;context.SetResult(args[0]);});
        db.Query("SELECT id,observe(a) AS v FROM t ORDER BY v,id LIMIT 3");Assert.That(calls,Is.EqualTo(200));
        foreach(string sql in new[]{"SELECT id,json_array(a) AS j FROM t ORDER BY j,id LIMIT 7",
            "SELECT json_group_array(json_array(a) ORDER BY id DESC) FROM t"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        using var collation=db.RegisterCollation("fail",(_,_)=>throw new InvalidOperationException("comparison marker"));
        Assert.That(Assert.Throws<EngineException>(()=>db.Query("SELECT id,cast(a AS TEXT) AS k FROM t ORDER BY k COLLATE fail LIMIT 3"))!.Message,Does.Contain("comparison marker"));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(200));
    }
}
