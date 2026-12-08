using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class PlannerStatisticsTests
{
    private const string Setup="CREATE TABLE t(a INT,b TEXT COLLATE NOCASE,c INT);CREATE INDEX ta ON t(a);CREATE INDEX tab ON t(a,b);CREATE INDEX partial ON t(c) WHERE a>1;"+
        "INSERT INTO t VALUES(1,'A',1),(1,'a',2),(2,'B',3),(2,'b',4),(2,'C',5),(3,NULL,6);CREATE TABLE empty(x);CREATE INDEX empty_x ON empty(x);"+
        "CREATE TABLE unindexed(a);INSERT INTO unindexed VALUES(1),(2),(3);CREATE TABLE wr(a,b,PRIMARY KEY(a,b)) WITHOUT ROWID;INSERT INTO wr VALUES(1,2),(1,3),(2,4);";
    [TestCase("ANALYZE")]
    [TestCase("ANALYZE main")]
    [TestCase("ANALYZE t")]
    [TestCase("ANALYZE tab")]
    public void Stat1MatchesNative(string analyze)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();db.Execute(Setup);native.Execute(Setup);
        db.Execute(analyze);native.Execute(analyze);
        const string sql="SELECT tbl,idx,stat FROM sqlite_stat1 ORDER BY tbl,idx";
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
    }
    [Test]
    public void EmptyPartialAndNearUniqueStatisticsMatchPinnedSqlite()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE t(v);CREATE INDEX t_v ON t(v);CREATE INDEX empty_partial ON t(v) WHERE v<0;INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(0,50).Select(i=>$"({i/2+25*(i%2)})"))+",(1);ANALYZE";
        db.Execute(setup);native.Execute(setup);const string sql="SELECT tbl,idx,stat FROM sqlite_stat1 ORDER BY tbl,idx";SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
    [Test]
    public void AnalysisLimitBoundsWorkWithoutStat4()
    {
        using var db=Database.Open(":memory:");string setup="CREATE TABLE t(v);CREATE INDEX t_v ON t(v);INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(0,2000).Select(i=>$"({i%2})"));db.Execute(setup);
        db.Execute("PRAGMA analysis_limit=20");using var analyze=db.Prepare("ANALYZE t").Statement!;Assert.That(analyze.Step(),Is.EqualTo(ResultCode.Done));
        Assert.That(analyze.GetStatus(StatementStatus.FullScanSteps),Is.LessThanOrEqualTo(42));
        Assert.That(db.Query("SELECT count(*) FROM sqlite_schema WHERE name='sqlite_stat4'")[0][0].Integer,Is.Zero);
        db.Execute("PRAGMA analysis_limit=0;ANALYZE t");Assert.That(db.Query("SELECT stat FROM sqlite_stat1")[0][0].GetText(),Is.EqualTo("2000 1000"));
    }

    [Test]
    public void ExplainDoesNotExecuteAndSchemaChangesReprepareWithBindings()
    {
        using var db=Database.Open(":memory:");db.Execute(Setup);
        var explain=db.Query("EXPLAIN INSERT INTO unindexed VALUES(99)");Assert.That(explain.Count,Is.GreaterThan(0));
        Assert.That(db.Query("SELECT count(*) FROM unindexed")[0][0].Integer,Is.EqualTo(3));
        using var statement=db.Prepare("SELECT a,b FROM t WHERE a=?1 AND b>'A' ORDER BY b").Statement!;
        statement.Bind(1,2L);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();
        db.Execute("ANALYZE");
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(2));statement.Reset();
        Assert.That(statement.GetStatus(StatementStatus.Reprepares),Is.GreaterThanOrEqualTo(1));
        Assert.That(statement.GetStatus(StatementStatus.Runs),Is.EqualTo(2));
        Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("INDEX",StringComparison.Ordinal)),Is.True);
        var plan=db.Query("EXPLAIN QUERY PLAN SELECT a,b FROM t WHERE a=2 AND b>'A' ORDER BY b");
        Assert.That(plan.Any(r=>r[3].GetText().Contains("INDEX",StringComparison.Ordinal)),Is.True);
    }
    [Test]
    public void OptimizeUsesGrowthAndMissingStatisticsAcrossSchemas()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(v);CREATE INDEX tv ON t(v);INSERT INTO t VALUES(1),(2),(3);ATTACH ':memory:' AS aux;CREATE TABLE aux.t(v);CREATE INDEX aux.tv ON t(v);INSERT INTO aux.t VALUES(1),(2);";
        db.Execute(setup);native.Execute(setup);const string debug="PRAGMA optimize=0x10003";
        var expected=native.Query(debug);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(debug));
        db.Execute("PRAGMA optimize");native.Execute("PRAGMA optimize");SqlEngineTests.AssertRows(native.Query(debug).Rows,db.Query(debug));
        db.Execute("UPDATE sqlite_stat1 SET stat='100000 1';ANALYZE sqlite_schema");native.Execute("UPDATE sqlite_stat1 SET stat='100000 1';ANALYZE sqlite_schema");
        SqlEngineTests.AssertRows(native.Query(debug).Rows,db.Query(debug));
        Assert.That(db.Query("PRAGMA analysis_limit")[0][0].Integer,Is.Zero);
    }

    [Test]
    public void OptimizeAndPlannerRuntimeDefaults()
    {
        using var db=Database.Open(":memory:");db.Execute(Setup);
        Assert.That(db.QueryPlannerStability,Is.False);db.QueryPlannerStability=true;
        Assert.That(db.Query("PRAGMA threads")[0][0].Integer,Is.Zero);
        Assert.That(db.Query("PRAGMA threads=2")[0][0].Integer,Is.EqualTo(2));
        Assert.That(db.Query("PRAGMA automatic_index")[0][0].Integer,Is.EqualTo(1));
        db.Execute("PRAGMA automatic_index=OFF");Assert.That(db.Query("PRAGMA automatic_index")[0][0].Integer,Is.Zero);
        db.Execute("PRAGMA optimize=0x10002");Assert.That(db.Query("SELECT count(*) FROM sqlite_stat1")[0][0].Integer,Is.GreaterThan(0));
        db.Execute("ANALYZE sqlite_schema");
    }
}
