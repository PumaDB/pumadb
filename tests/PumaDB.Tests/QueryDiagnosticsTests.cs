using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class QueryDiagnosticsTests
{
    [Test]
    public void DriverExplainsItsPipelineAndPlansRefreshBeforeExecution()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a,b);INSERT INTO t VALUES(1,2),(2,3),(3,4)");
        using var statement=db.Prepare("SELECT b FROM t WHERE a=?1").Statement!;statement.Bind(1,2);
        Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("SCAN")),Is.True);
        db.Execute("CREATE INDEX ta ON t(a)");
        Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("ta")),Is.True);
        Assert.That(statement.GetStatus(StatementStatus.Reprepares),Is.GreaterThan(0));
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(3));statement.Reset();
        var explain=db.Query("EXPLAIN SELECT a,(SELECT sum(b) FROM t i WHERE i.a=o.a) FROM t o ORDER BY b");
        Assert.That(explain.Select(r=>r[1].GetText()),Does.Contain("InitCoroutine").And.Contain("Yield").And.Contain("EndCoroutine"));
        Assert.That(explain.Single(r=>r[1].GetText()=="InitCoroutine")[5].GetText(),Does.Contain("CORRELATED SUBQUERY").And.Contain("ORDER BY"));
        statement.Dispose();Assert.Throws<ObjectDisposedException>(()=>statement.GetQueryPlan());
    }
    [Test]
    public void CountersCoverFastAndGeneralExecutionAndCanBeReset()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)");
        foreach(string sql in new[]{"SELECT 1","SELECT a FROM t","SELECT sum(a) FROM t","INSERT INTO t VALUES(4)"})
        {
            using var statement=db.Prepare(sql).Statement!;while(statement.Step()==ResultCode.Row){}
            Assert.That(statement.GetStatus(StatementStatus.Runs),Is.EqualTo(1));Assert.That(statement.GetStatus(StatementStatus.VmSteps),Is.GreaterThan(0));
            if(sql=="SELECT a FROM t")Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.EqualTo(2));
            Assert.That(statement.GetStatus(StatementStatus.VmSteps,true),Is.GreaterThan(0));Assert.That(statement.GetStatus(StatementStatus.VmSteps),Is.Zero);
        }
    }
    [Test]
    public void FastCountersAreExactDuringPartialExecutionResetAndEmptyResults()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)");
        using var scan=db.Prepare("SELECT a FROM t").Statement!;
        Assert.That(scan.Step(),Is.EqualTo(ResultCode.Row));Assert.That(scan.GetStatus(StatementStatus.Rows,true),Is.EqualTo(1));
        Assert.That(scan.Step(),Is.EqualTo(ResultCode.Row));Assert.That(scan.GetStatus(StatementStatus.Rows),Is.EqualTo(1));
        scan.Reset();Assert.That(scan.GetStatus(StatementStatus.Rows),Is.EqualTo(1));Assert.That(scan.GetStatus(StatementStatus.FullScanSteps),Is.EqualTo(1));
        while(scan.Step()==ResultCode.Row){}Assert.That(scan.GetStatus(StatementStatus.Rows),Is.EqualTo(4));Assert.That(scan.GetStatus(StatementStatus.FullScanSteps),Is.EqualTo(3));
        foreach(string sql in new[]{"SELECT 1 WHERE 0","SELECT a FROM t WHERE rowid=9"})
        {using var empty=db.Prepare(sql).Statement!;Assert.That(empty.Step(),Is.EqualTo(ResultCode.Done));Assert.That(empty.GetStatus(StatementStatus.Rows),Is.Zero);empty.Reset();Assert.That(empty.GetStatus(StatementStatus.Rows),Is.Zero);}
        using var failure=db.Prepare("SELECT abs(-9223372036854775808)").Statement!;
        Assert.That(failure.Step(),Is.EqualTo(ResultCode.Error));Assert.That(failure.GetStatus(StatementStatus.Rows),Is.Zero);
    }
    [TestCase(0)]
    [TestCase(2)]
    public void InterruptedScanDoesNotCountOrSubtractTheFailedRow(int completedRows)
    {
        bool cancel=false;using var db=Database.Open(":memory:",new(){ProgressInterval=1,Progress=()=>cancel});
        db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3)");
        using var scan=db.Prepare("SELECT a FROM t").Statement!;
        for(int i=0;i<completedRows;i++)Assert.That(scan.Step(),Is.EqualTo(ResultCode.Row));
        cancel=true;Assert.That(scan.Step(),Is.EqualTo(ResultCode.Interrupt));
        Assert.That(scan.GetStatus(StatementStatus.Rows),Is.EqualTo(completedRows));
        Assert.That(scan.GetStatus(StatementStatus.FullScanSteps),Is.EqualTo(Math.Max(0,completedRows-1)));
        cancel=false;scan.Reset();while(scan.Step()==ResultCode.Row){}
        Assert.That(scan.GetStatus(StatementStatus.Rows),Is.EqualTo(completedRows+3));
    }
    [TestCase("SELECT DISTINCT a FROM t")]
    [TestCase("SELECT a FROM t UNION SELECT a FROM t")]
    [TestCase("WITH x AS MATERIALIZED (SELECT * FROM t) SELECT * FROM x")]
    [TestCase("SELECT a FROM t WHERE a IN (SELECT a FROM t)")]
    [TestCase("WITH RECURSIVE x(a) AS (SELECT a FROM t UNION ALL SELECT a+200 FROM x WHERE a<3) SELECT * FROM x")]
    public void EveryTemporaryStoreReportsPayloadWrites(string sql)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});
        db.Execute("CREATE TABLE t(a);INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,200).Select(i=>$"({i})")));
        using var statement=db.Prepare(sql).Statement!;ResultCode code;int count=0;while((code=statement.Step())==ResultCode.Row)count++;
        Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);Assert.That(count,Is.GreaterThan(0));Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.GreaterThan(0));
    }
}
