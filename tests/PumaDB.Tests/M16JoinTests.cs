using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16JoinTests
{
    [TestCase(0),TestCase(17),TestCase(9000)]
    public void PureLimitCostsAutomaticBuildAgainstExpectedProbes(int offset)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=BenchmarkFixtures.M16Fixtures.Setup(1000);db.Execute(setup);native.Execute(setup);
        string sql=$"SELECT t.id FROM t NOT INDEXED CROSS JOIN j ON j.k=t.a LIMIT 3 OFFSET {offset}";
        using var statement=db.Prepare(sql).Statement!;
        var rows=new List<SqlValue[]>();while(statement.Step()==ResultCode.Row)rows.Add([statement.CopyValue(0)]);
        SqlEngineTests.AssertRows(native.Query(sql).Rows,rows);
        Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows),offset<100?Is.Zero:Is.EqualTo(1000));
        statement.Reset();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));
        // Ordering and DISTINCT must consume enough input to establish their
        // result; their LIMIT does not authorize the early-probe estimate.
        foreach(string fenced in new[]{"SELECT t.id FROM t NOT INDEXED CROSS JOIN j ON j.k=t.a ORDER BY t.id LIMIT 3",
            "SELECT DISTINCT t.id FROM t NOT INDEXED CROSS JOIN j ON j.k=t.a LIMIT 3"})
        {
            using var check=db.Prepare(fenced).Statement!;while(check.Step()==ResultCode.Row){}
            Assert.That(check.GetStatus(StatementStatus.AutomaticIndexRows),Is.EqualTo(1000));
        }
    }
    [TestCase(1024),TestCase(16777216)]
    public void CompactAutomaticPayloadPreservesCompositeNullAndOuterMatches(long budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget,Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v INT,p BLOB);CREATE TABLE b(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v INT,p BLOB);"+
            "INSERT INTO a VALUES"+string.Join(',',Enumerable.Range(1,100).Select(i=>$"({i},{(i%9==0?"NULL":$"'k{i%4}'")},{i%11},zeroblob(1024))"))+";"+
            "INSERT INTO b SELECT id,upper(k),CASE WHEN id<30 THEN v ELSE v+100 END,p FROM a;"+
            "CREATE TABLE w(k TEXT COLLATE NOCASE,v INT,p BLOB,PRIMARY KEY(k,v)) WITHOUT ROWID;INSERT INTO w SELECT 'k'||id,id,p FROM a;ANALYZE;";
        db.Execute(setup);native.Execute(setup);
        foreach(string automatic in new[]{"ON","OFF"})
        {
            db.Execute("PRAGMA automatic_index="+automatic);native.Execute("PRAGMA automatic_index="+automatic);
            foreach(string sql in new[]{"SELECT a.id,b.id FROM a CROSS JOIN b ON a.k=b.k AND a.v=b.v ORDER BY a.id,b.id",
                "SELECT a.id,b.id,b.p FROM a LEFT JOIN b ON a.k=b.k AND a.v=b.v WHERE a.id<40 ORDER BY a.id,b.id",
                "SELECT a.id,b.id FROM a RIGHT JOIN b ON a.k IS b.k AND a.v=b.v ORDER BY a.id,b.id",
                "SELECT a.id,b.id FROM a FULL JOIN b ON a.k=b.k AND a.v=b.v ORDER BY a.id,b.id",
                "SELECT a.id,w.k,w.v FROM a LEFT JOIN w ON w.v=a.id ORDER BY a.id,w.k,w.v",
                "SELECT a.id,b.id FROM b JOIN a ON a.k=b.k AND a.v=b.v WHERE a.id<5 ORDER BY a.id,b.id",
                "SELECT a.id,b.id,c.id,d.id FROM a JOIN b ON a.id=b.id JOIN a c ON c.id=a.id JOIN b d ON d.id=c.id WHERE a.id<4 ORDER BY a.id",
                "SELECT a.k FROM a CROSS JOIN b ON a.k=b.k WHERE a.id=1 LIMIT 1"})
            {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql+expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
        }
        db.Execute("PRAGMA automatic_index=ON");native.Execute("PRAGMA automatic_index=ON");
        const string query="SELECT a.id,b.id FROM a CROSS JOIN b ON a.k=b.k AND a.v=b.v WHERE a.id<=?1 ORDER BY a.id,b.id";
        using var prepared=db.Prepare(query).Statement!;
        foreach(long limit in new[]{1L,100L,3L})
        {prepared.Bind(1,limit);var rows=new List<SqlValue[]>();while(prepared.Step()==ResultCode.Row)rows.Add([prepared.CopyValue(0),prepared.CopyValue(1)]);SqlEngineTests.AssertRows(native.Query(query,NativeValue.From(limit)).Rows,rows);prepared.Reset();}
        db.Execute("CREATE INDEX bv ON b(v);ANALYZE");prepared.Bind(1,1);Assert.That(prepared.Step(),Is.EqualTo(ResultCode.Row));
    }
    [Test]
    public void JoinFramesArePrivateDuringNestedCallbacksAndCancellation()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});using var native=new NativeDatabase();
        string setup=BenchmarkFixtures.M16Fixtures.Setup(100);db.Execute(setup);native.Execute(setup);
        using var fn=db.RegisterScalar("nested",1,(context,args)=>{Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer,Is.EqualTo(100));context.SetResult(args[0]);});
        const string sql="SELECT t.id,nested(j.v) FROM t CROSS JOIN j ON j.k=t.a WHERE t.id<4 ORDER BY t.id,j.id";
        SqlEngineTests.AssertRows(native.Query(sql.Replace("nested(j.v)","j.v",StringComparison.Ordinal)).Rows,db.Query(sql));
        int ticks=0;db.SetProgressHandler(1,()=>++ticks==15);using var s=db.Prepare("SELECT t.id,j.v FROM t CROSS JOIN j ON j.k=t.a ORDER BY t.id,j.id").Statement!;
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Interrupt));db.SetProgressHandler(0,null);s.Reset();Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));
    }
    [Test]
    public void CandidateReuseSupportsMoreThanEightSourcesAndCustomComparison()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v);INSERT INTO t VALUES(1,2),(2,3);ANALYZE;";db.Execute(setup);native.Execute(setup);
        string joins=string.Concat(Enumerable.Range(1,8).Select(i=>$" JOIN t a{i} ON a{i}.id=a0.id"));
        string sql="SELECT a0.id FROM t a0"+joins+" WHERE a0.id=1";SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        using var collation=db.RegisterCollation("fold",(a,b)=>SqliteText.Compare(a,b,BuiltinCollation.NoCase));
        db.Execute("CREATE TABLE a(k TEXT COLLATE fold);CREATE TABLE b(k TEXT COLLATE fold);INSERT INTO a VALUES('a'),('A'),('b');INSERT INTO b VALUES('A'),('B');ANALYZE");
        Assert.That(db.Query("SELECT a.k,b.k FROM a CROSS JOIN b ON a.k=b.k").Count,Is.EqualTo(3));
    }
}
