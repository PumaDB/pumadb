using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class WindowQueryTests
{
    [TestCase(1024)] [TestCase(2*1024*1024)]
    public void PreparedWindowOperandsAndFinalSortPreserveScopesRebindingAndOwnership(int memoryBytes)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=memoryBytes,Storage=new(){CachePages=1}});
        using var native=new NativeDatabase();db.Execute(Setup);native.Execute(Setup);
        string setup="INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(9,80).Select(i=>$"({i},'{(i%3==0?"A":"b")}',{i%7})"));
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT id,row_number() OVER(PARTITION BY k ORDER BY v DESC NULLS FIRST,id),row_number() OVER(PARTITION BY k ORDER BY v DESC NULLS FIRST,id) FROM t ORDER BY id DESC LIMIT 7 OFFSET ?1",
            "SELECT k,rank() OVER(ORDER BY k COLLATE RTRIM),sum(v) FILTER(WHERE id%2=0) OVER(PARTITION BY k ORDER BY id ROWS BETWEEN ?1 PRECEDING AND CURRENT ROW) FROM t ORDER BY k,id LIMIT 9",
            "SELECT t.id,u.id,lag(u.v,1,'missing') OVER(PARTITION BY t.k ORDER BY t.id,u.id),sum(u.id) OVER(ORDER BY t.id,u.id) FROM t LEFT JOIN t u ON u.id=t.id*3 WHERE t.id<15 ORDER BY t.id DESC LIMIT 6 OFFSET ?1",
            "SELECT k,count(*),sum(count(*)) OVER(ORDER BY k) FROM t GROUP BY k ORDER BY k LIMIT ?1",
            "SELECT id,lag((SELECT max(u.id) FROM t u WHERE u.id<t.id),1,?1) OVER(ORDER BY id) FROM t ORDER BY id DESC LIMIT 9",
            "SELECT DISTINCT k,row_number() OVER(ORDER BY id)%3 FROM t ORDER BY k,2 LIMIT 4 OFFSET ?1",
            "SELECT id,abs(row_number() OVER(ORDER BY id)),sum(v+?1) OVER(ORDER BY id ROWS 2 PRECEDING) FROM t ORDER BY id DESC LIMIT 8"})
        {
            using var statement=db.Prepare(sql).Statement!;
            foreach(int bound in new[]{2,5,0})
            {
                statement.Bind(1,bound);var rows=new List<PumaDB.Values.SqlValue[]>();ResultCode code;
                while((code=statement.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,statement.ColumnCount).Select(statement.CopyValue).ToArray());
                Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);statement.Reset();
                var expected=native.Query(sql,NativeValue.From(bound));Assert.That(expected.ResultCode,Is.Zero,expected.Error);
                SqlEngineTests.AssertRows(expected.Rows,rows);
            }
            statement.Bind(1,2);Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));statement.Reset();
        }
    }
    private const string Setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v);"+
        "INSERT INTO t VALUES(1,'a',2),(2,'A',2),(3,'b',5),(4,'b',NULL),(5,'a',8),(6,NULL,9),(7,NULL,11),(8,'b','x');";
    [TestCase("SELECT sum(v),avg(v),total(v) FROM t")]
    [TestCase("SELECT id,sum(v) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW),typeof(sum(v) OVER (ORDER BY id ROWS CURRENT ROW)) FROM t ORDER BY id")]
    [TestCase("SELECT id,sum(v) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND CURRENT ROW EXCLUDE NO OTHERS) FROM t ORDER BY id")]
    [TestCase("SELECT id,avg(v) OVER (ORDER BY id ROWS BETWEEN 1 FOLLOWING AND 2 FOLLOWING),total(v) OVER (ORDER BY id ROWS BETWEEN 2 PRECEDING AND 1 PRECEDING) FROM t ORDER BY id")]
    [TestCase("SELECT id,count(*) FILTER(WHERE id%2=0) OVER (ORDER BY id ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT sum(v) OVER w FROM t WINDOW w AS (ORDER BY id ROWS CURRENT ROW) ORDER BY id")]
    public void CompensatedAndInverseAggregatesPreserveNativeState(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v);INSERT INTO t VALUES(1,1.5),(2,2),(3,NULL),(4,3),(5,9007199254740993),(6,-9007199254740992),(7,'4.0'),(8,'x');";
        db.Execute(setup);native.Execute(setup);
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }
    [TestCase("SELECT sum(x) FROM (SELECT 9223372036854775807 AS x UNION ALL SELECT 1 UNION ALL SELECT 1)")]
    [TestCase("SELECT sum(x) FROM (SELECT 9223372036854775807 AS x UNION ALL SELECT 1 UNION ALL SELECT 0.0)")]
    [TestCase("SELECT sum(x),total(x),avg(x) FROM (SELECT 1e999 AS x UNION ALL SELECT 2)")]
    [TestCase("SELECT sum(x),total(x),avg(x) FROM (SELECT 1e999 AS x UNION ALL SELECT -1e999)")]
    public void OverflowAndNonFiniteAggregatesMatchNative(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();var expected=native.Query(sql);
        if(expected.ResultCode==0)SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
        else Assert.That((int)Assert.Throws<EngineException>(()=>db.Query(sql))!.Code&255,Is.EqualTo(expected.ResultCode));
    }
    [Test]
    public void ParenthesizedWindowReferenceCannotInheritExplicitFrame()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();const string sql="SELECT sum(1) OVER (w) WINDOW w AS (ROWS CURRENT ROW)";
        Assert.That(native.Query(sql).ResultCode,Is.Not.Zero);Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
    }

    [TestCase("SELECT id,row_number() OVER (),count(*) OVER () FROM t ORDER BY id")]
    [TestCase("SELECT id,row_number() OVER (PARTITION BY k ORDER BY v),rank() OVER (ORDER BY k),dense_rank() OVER (ORDER BY k) FROM t ORDER BY id")]
    [TestCase("SELECT id,percent_rank() OVER (ORDER BY k),cume_dist() OVER (ORDER BY k),ntile(3) OVER (ORDER BY id) FROM t ORDER BY id")]
    [TestCase("SELECT id,lead(v,2,'end') OVER (PARTITION BY k ORDER BY id),lag(v,-1) OVER (ORDER BY id) FROM t ORDER BY id")]
    [TestCase("SELECT id,sum(v) OVER (ORDER BY id),avg(v) OVER (PARTITION BY k),count(v) OVER (ORDER BY v) FROM t ORDER BY id")]
    [TestCase("SELECT id,first_value(v) OVER w,last_value(v) OVER w,nth_value(v,2) OVER w FROM t WINDOW w AS (ORDER BY id ROWS BETWEEN 1 PRECEDING AND 2 FOLLOWING) ORDER BY id")]
    [TestCase("SELECT id,sum(v) FILTER (WHERE id%2=0) OVER w FROM t WINDOW b AS (PARTITION BY k),w AS (b ORDER BY id ROWS 1 PRECEDING) ORDER BY id")]
    [TestCase("SELECT k,count(*),sum(count(*)) OVER (ORDER BY k) FROM t GROUP BY k ORDER BY k")]
    [TestCase("SELECT id FROM t ORDER BY row_number() OVER (ORDER BY id DESC)")]
    [TestCase("SELECT id,count(*) OVER (ORDER BY v NULLS LAST RANGE BETWEEN 2 PRECEDING AND 1 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT id,count(*) OVER (ORDER BY v DESC NULLS FIRST RANGE BETWEEN 2 PRECEDING AND 1 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT id,count(*) OVER (ORDER BY k COLLATE NOCASE RANGE BETWEEN 3 PRECEDING AND 2 FOLLOWING) FROM t ORDER BY id")]
    [TestCase("SELECT row_number() OVER (),sum(1) OVER ()")]
    public void WindowFamiliesMatchNative(string sql) => Compare(sql);

    [TestCase(1,0)] [TestCase(3,0)] [TestCase(4,2)] [TestCase(20,3)]
    public void LimitedRowsFrameUsesFollowingLookahead(int limit,int offset) =>
        Compare($"SELECT id,sum(id) OVER (ORDER BY id ROWS BETWEEN 3 PRECEDING AND 2 FOLLOWING EXCLUDE CURRENT ROW) FROM t ORDER BY id LIMIT {limit} OFFSET {offset}");

    public static IEnumerable<TestCaseData> Frames()
    {
        foreach(string mode in new[]{"ROWS","RANGE","GROUPS"})
        foreach(string bounds in new[]{"UNBOUNDED PRECEDING AND CURRENT ROW","2 PRECEDING AND 1 FOLLOWING","CURRENT ROW AND UNBOUNDED FOLLOWING","3 PRECEDING AND 1 PRECEDING","1 FOLLOWING AND 3 FOLLOWING","1 PRECEDING AND 3 PRECEDING"})
        foreach(string exclude in new[]{"NO OTHERS","CURRENT ROW","GROUP","TIES"})
            yield return new TestCaseData(mode,bounds,exclude);
    }
    [TestCaseSource(nameof(Frames))]
    public void FrameBoundariesAndExclusionsMatchNative(string mode,string bounds,string exclude) =>
        Compare($"SELECT id,count(*) OVER w,sum(id) OVER w,group_concat(id) OVER w FROM t WINDOW w AS (ORDER BY k {mode} BETWEEN {bounds} EXCLUDE {exclude}) ORDER BY id");

    [TestCase("SELECT k,group_concat(DISTINCT v ORDER BY id DESC),sum(DISTINCT id) FILTER(WHERE id>1) FROM t GROUP BY k ORDER BY k")]
    [TestCase("SELECT group_concat(id ORDER BY v DESC NULLS FIRST,id DESC),group_concat(v ORDER BY id) FILTER(WHERE id<5) FROM t")]
    [TestCase("SELECT count(DISTINCT k),group_concat(DISTINCT k ORDER BY id DESC) FROM t")]
    public void AggregateClausesMatchNative(string sql) => Compare(sql);

    [TestCase("SELECT id FROM t WHERE row_number() OVER ()>0")]
    [TestCase("SELECT sum(count(*)) FROM t")]
    [TestCase("SELECT sum(DISTINCT v) OVER () FROM t")]
    [TestCase("SELECT abs(v) OVER () FROM t")]
    [TestCase("SELECT rank() FROM t")]
    [TestCase("SELECT rank() FILTER(WHERE id>0) OVER () FROM t")]
    [TestCase("SELECT sum(id) OVER (ORDER BY id,k RANGE 1 PRECEDING) FROM t")]
    [TestCase("SELECT sum(id) OVER (ROWS BETWEEN CURRENT ROW AND 1 PRECEDING) FROM t")]
    [TestCase("SELECT sum(id) OVER missing FROM t")]
    public void InvalidWindowsFailAtPrepare(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();db.Execute(Setup);native.Execute(Setup);
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Not.Zero);
        var result=db.Prepare(sql);using var statement=result.Statement;Assert.That((int)result.Code&255,Is.EqualTo(expected.ResultCode),db.LastError?.Message);
    }
    private static void Compare(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();db.Execute(Setup);native.Execute(Setup);
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }
}
