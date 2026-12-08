using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16OrderProofTests
{
    [TestCase(1000),TestCase(10000)]
    public void DirectOrderedRangeBeatsRepeatedSkipSeeksAndKeepsSkipFallback(int rows)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=BenchmarkFixtures.M16Fixtures.Setup(rows);db.Execute(setup);native.Execute(setup);
        const string sql="SELECT id FROM t WHERE b>=120 AND b<123 ORDER BY b";
        using var statement=db.Prepare(sql).Statement!;
        Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("INDEX ib",StringComparison.Ordinal)),Is.True);
        var values=new List<PumaDB.Values.SqlValue[]>();ResultCode code;
        while((code=statement.Step())==ResultCode.Row)values.Add([statement.CopyValue(0)]);
        Assert.That(code,Is.EqualTo(ResultCode.Done));Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero);
        SqlEngineTests.AssertRows(native.Query(sql).Rows,values);
        statement.Reset();db.Execute("DROP INDEX ib");native.Execute("DROP INDEX ib");
        values.Clear();while((code=statement.Step())==ResultCode.Row)values.Add([statement.CopyValue(0)]);
        Assert.That(code,Is.EqualTo(ResultCode.Done));Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("SKIP-SCAN",StringComparison.Ordinal)),Is.True);
        SqlEngineTests.AssertRows(native.Query(sql).Rows,values);
    }
    [TestCase(1024),TestCase(16777216)]
    public void BlockSortAndDistinctPreserveOffsetsNullsDirectionsAndSpills(long budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,v,p);CREATE INDEX ab ON t(a,b);CREATE INDEX da ON t(a DESC,b);"+
            "INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,350).Select(i=>$"({i},{(i%17==0?"NULL":(i%7).ToString())},{i},{i%11},zeroblob(80))"))+";ANALYZE;"+
            "CREATE TABLE u(a INTEGER UNIQUE,b TEXT COLLATE NOCASE NOT NULL UNIQUE);INSERT INTO u VALUES(NULL,'a'),(NULL,'B'),(3,'c');"+
            "CREATE TABLE w(a TEXT COLLATE NOCASE,b INT,PRIMARY KEY(a,b)) WITHOUT ROWID;INSERT INTO w VALUES('a',1),('A',2),('b',1);";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT a,v,id FROM t INDEXED BY ab ORDER BY a,v,id LIMIT 7 OFFSET 48",
            "SELECT a,v,id,p FROM t INDEXED BY ab ORDER BY a,v,id", "SELECT a,v,id FROM t INDEXED BY da ORDER BY a DESC,v DESC,id LIMIT 9 OFFSET 105",
            "SELECT a,v,id FROM t INDEXED BY ab ORDER BY a DESC,v,id LIMIT 9", "SELECT a,v,id FROM t INDEXED BY ab ORDER BY a NULLS LAST,v,id LIMIT 12",
            "SELECT DISTINCT a FROM t INDEXED BY ab ORDER BY a", "SELECT DISTINCT a FROM t INDEXED BY da ORDER BY a DESC LIMIT 3 OFFSET 2",
            "SELECT DISTINCT a FROM t INDEXED BY ab WHERE v>7 ORDER BY a LIMIT 3", "SELECT DISTINCT a,v FROM t INDEXED BY ab ORDER BY a,v",
            "SELECT DISTINCT id FROM t ORDER BY id LIMIT 3", "SELECT DISTINCT a FROM u ORDER BY a", "SELECT DISTINCT b COLLATE BINARY FROM u ORDER BY b COLLATE BINARY",
            "SELECT DISTINCT a FROM w ORDER BY a", "SELECT DISTINCT a,b FROM w ORDER BY a,b", "SELECT a,count(*) FROM t GROUP BY a ORDER BY a",
            "SELECT DISTINCT t.a FROM t JOIN u ON u.a=t.a ORDER BY t.a"})
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql+expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
    }
    [Test]
    public void ProofsReduceWorkAndResetAfterEarlyDisposalAndMutation()
    {
        using var db=Database.Open(":memory:");db.Execute(BenchmarkFixtures.M16Fixtures.Setup(1000));
        foreach(var (sql,maximum) in new[]{("SELECT a,v FROM t INDEXED BY ab ORDER BY a,v LIMIT 3",101L),
            ("SELECT DISTINCT a FROM t INDEXED BY ab ORDER BY a LIMIT 3",3L), ("SELECT DISTINCT id FROM t ORDER BY id LIMIT 3",3L)})
        {
            using var s=db.Prepare(sql).Statement!;
            Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));s.Reset();s.GetStatus(StatementStatus.FullScanSteps,true);
            while(s.Step()==ResultCode.Row){}
            Assert.That(s.GetStatus(StatementStatus.FullScanSteps),Is.LessThanOrEqualTo(maximum),sql);
            Assert.That(s.GetQueryPlan().Any(p=>p.Detail.Contains("LAST TERM OF ORDER BY",StringComparison.Ordinal)),Is.EqualTo(sql.Contains("a,v",StringComparison.Ordinal)));
        }
        using var prepared=db.Prepare("SELECT DISTINCT a FROM t INDEXED BY ab ORDER BY a").Statement!;
        prepared.Step();prepared.Reset();db.Execute("INSERT INTO t VALUES(1001,11,1001,0,x'00');ANALYZE");
        var values=new List<long>();while(prepared.Step()==ResultCode.Row)values.Add(prepared.GetInt64(0));Assert.That(values,Does.Contain(11L));
    }
    [Test]
    public void CustomCollationAndObservableProjectionKeepGeneralContracts()
    {
        using var db=Database.Open(":memory:");using var collation=db.RegisterCollation("fold",(a,b)=>SqliteText.Compare(a,b,BuiltinCollation.NoCase));
        db.Execute("CREATE TABLE t(a TEXT COLLATE fold,b INTEGER);CREATE INDEX ix ON t(a);INSERT INTO t VALUES('a',3),('A',1),('b',2)");
        Assert.That(db.Query("SELECT DISTINCT a FROM t INDEXED BY ix ORDER BY a").Count,Is.EqualTo(2));
        int callbacks=0;using var function=db.RegisterScalar("seen",1,(c,a)=>{callbacks++;c.SetResult(a[0]);});
        Assert.That(db.Query("SELECT a,seen(b) FROM t INDEXED BY ix ORDER BY a,b LIMIT 1").Count,Is.EqualTo(1));
        Assert.That(callbacks,Is.EqualTo(3));
        db.SetProgressHandler(1,()=>true);using var statement=db.Prepare("SELECT a,b FROM t INDEXED BY ix ORDER BY a,b").Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Interrupt));db.SetProgressHandler(0,null);statement.Reset();
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
    }
}
