using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class SubqueryExecutionTests
{
    [TestCase("SELECT (SELECT a FROM t)='1',(SELECT b FROM t)='a'")]
    [TestCase("SELECT (SELECT a,b FROM t)=('1','a'),('1','a')=(SELECT a,b FROM t)")]
    [TestCase("SELECT (SELECT b,a FROM t)=('a','1')")]
    [TestCase("SELECT (SELECT b COLLATE RTRIM,a FROM t)=('A ','1')")]
    [TestCase("SELECT '1' IN (SELECT a FROM t),'a' IN (SELECT b FROM t)")]
    [TestCase("SELECT ('1','a') IN (SELECT a,b FROM t),('1','a') NOT IN (SELECT a,b FROM t)")]
    [TestCase("SELECT (SELECT a,b FROM t WHERE 0)=(NULL,NULL),(SELECT a,b FROM t WHERE 0) IS (NULL,NULL)")]
    [TestCase("SELECT (SELECT a,b FROM t) BETWEEN ('0','a') AND ('3','z')")]
    [TestCase("SELECT (SELECT b,a FROM t) IN (VALUES('a','1'))")]
    [TestCase("SELECT CASE (a,b) WHEN ('1','a') THEN 1 ELSE 0 END FROM t ORDER BY rowid")]
    [TestCase("SELECT CASE (SELECT a,b FROM t) WHEN ('1','A') THEN 1 ELSE 0 END")]
    [TestCase("SELECT rowid='1',rowid IN (SELECT '1'),rowid IN ('1') FROM t ORDER BY rowid")]
    [TestCase("SELECT a,a IN (SELECT a FROM t WHERE a<2),a NOT IN (SELECT a FROM t WHERE 0) FROM t ORDER BY rowid")]
    [TestCase("SELECT a,(a,b) IN (SELECT a,b FROM t),('9','B') IN (SELECT a,b FROM t) FROM t ORDER BY rowid")]
    [TestCase("SELECT a,(SELECT a FROM t AS i WHERE i.a=o.a),(SELECT o.a),(SELECT (SELECT o.a)) FROM t AS o ORDER BY o.rowid")]
    [TestCase("SELECT a,(WITH x AS (SELECT o.a) SELECT * FROM x) FROM t AS o ORDER BY o.rowid")]
    [TestCase("SELECT a,a IN (SELECT a FROM t AS i WHERE i.b=o.b) FROM t AS o ORDER BY o.rowid")]
    [TestCase("SELECT a,(SELECT max(t.a)) FROM t")]
    [TestCase("SELECT (SELECT sum(t.a+1)) FROM t")]
    [TestCase("SELECT (SELECT sum((SELECT t.a))) FROM t")]
    [TestCase("SELECT (SELECT sum(t.a) FILTER (WHERE t.b='A')) FROM t")]
    [TestCase("SELECT (SELECT sum(t.a ORDER BY t.b)) FROM t")]
    [TestCase("SELECT (SELECT sum(t.a) FROM t i WHERE i.a=1) FROM t")]
    [TestCase("SELECT (SELECT (SELECT sum(t.a))) FROM t")]
    [TestCase("SELECT b,(SELECT sum(t.a)) FROM t GROUP BY b ORDER BY b")]
    [TestCase("SELECT a,(SELECT sum(t.a+i.a) FROM t i) FROM t ORDER BY rowid")]
    [TestCase("SELECT EXISTS(SELECT abs(-9223372036854775808) FROM t)")]
    [TestCase("SELECT EXISTS(SELECT abs(-9223372036854775808) UNION ALL SELECT 2)")]
    [TestCase("SELECT 0 WHERE 0 AND (SELECT 1,2)")]
    [TestCase("SELECT EXISTS(SELECT DISTINCT a FROM t LIMIT -1 OFFSET 1)")]
    [TestCase("SELECT EXISTS(SELECT sum(a) FROM t WHERE 0)")]
    [TestCase("SELECT EXISTS(SELECT count(*) FROM t HAVING count(*)>3)")]
    [TestCase("SELECT EXISTS(SELECT count(*) FROM t LIMIT 1 OFFSET 1)")]
    [TestCase("SELECT (SELECT a FROM t LIMIT '1'),(SELECT a FROM t LIMIT -1 OFFSET 1)")]
    [TestCase("SELECT EXISTS(SELECT a FROM t INTERSECT SELECT 4)")]
    [TestCase("SELECT (SELECT 1 LIMIT 'x')")]
    [TestCase("SELECT EXISTS(SELECT 1 LIMIT 0.5)")]
    public void SemanticsMatchNative(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(a INT,b TEXT COLLATE NOCASE);INSERT INTO t VALUES(1,'A'),(1,'A'),(NULL,'B');";
        db.Execute(setup);native.Execute(setup);var expected=native.Query(sql);
        Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }
    [TestCase("SELECT 1 LIMIT 1.5")]
    [TestCase("SELECT 1 LIMIT NULL")]
    public void InvalidLimitMatchesNative(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Not.Zero);
        var error=Assert.Throws<EngineException>(()=>db.Query(sql));Assert.That((int)error!.Code&255,Is.EqualTo(expected.ResultCode));
    }
    [TestCase("SELECT (SELECT 1,2)")]
    [TestCase("SELECT 0 WHERE ?1 AND (SELECT 1,2)")]
    [TestCase("SELECT 1 IN (SELECT 1,2)")]
    [TestCase("SELECT (1,2)=(SELECT 1)")]
    [TestCase("SELECT (1,2) BETWEEN (1,2) AND (3,4,5)")]
    [TestCase("SELECT sum((1,2))")]
    [TestCase("SELECT (SELECT sum(sum(t.a))) FROM t")]
    [TestCase("SELECT a FROM t GROUP BY (SELECT sum(t.a))")]
    [TestCase("WITH RECURSIVE x(a) AS (VALUES(1) UNION ALL SELECT a+(SELECT a FROM x) FROM x) SELECT * FROM x")]
    [TestCase("WITH RECURSIVE x(a) AS (VALUES(1) UNION ALL SELECT row_number() OVER () FROM x) SELECT * FROM x")]
    public void InvalidVectorsAndAggregateScopesFailAtPrepare(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        db.Execute("CREATE TABLE t(a)");native.Execute("CREATE TABLE t(a)");
        Assert.That(native.Query(sql).ResultCode,Is.Not.Zero);
        Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
    }
    [Test]
    public void ScalarAndExistsStopAfterTheirFirstResult()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)");
        foreach(string sql in new[]{"SELECT (SELECT a FROM t)","SELECT EXISTS(SELECT a FROM t)"})
        {
            using var statement=db.Prepare(sql).Statement!;Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
            Assert.That(statement.GetInt64(0),Is.EqualTo(1));Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.LessThanOrEqualTo(1));
        }
    }
    [Test]
    public void UncorrelatedSubqueriesAreReusedOnlyWithinOneExecution()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});
        db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,100).Select(i=>$"({i})")));
        using var statement=db.Prepare("SELECT a,(SELECT random()),a IN (SELECT a FROM t WHERE a<=?1) FROM t ORDER BY a").Statement!;
        foreach(int bound in new[]{30,60})
        {
            statement.Bind(1,bound);long? random=null;int count=0;
            while(statement.Step()==ResultCode.Row)
            {random??=statement.GetInt64(1);Assert.That(statement.GetInt64(1),Is.EqualTo(random));Assert.That(statement.GetInt64(2),Is.EqualTo(++count<=bound?1:0));}
            Assert.That(count,Is.EqualTo(100));statement.Reset();
        }
    }
}
