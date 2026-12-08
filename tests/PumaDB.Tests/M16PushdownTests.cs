using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16PushdownTests
{
    [TestCase("UNION"), TestCase("INTERSECT"), TestCase("EXCEPT")]
    public void CompoundPushdownPreservesEverySetKeyAndOuterJoinNull(string operation)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE a(id INT,k TEXT,v);CREATE INDEX ai ON a(id);" +
            "CREATE TABLE b(id INT,k TEXT,v);CREATE INDEX bi ON b(id);" +
            "CREATE TABLE c(k TEXT,name TEXT);" +
            "INSERT INTO a VALUES(1,'a',10),(1,'a',20),(2,'missing',30),(3,NULL,40);" +
            "INSERT INTO b VALUES(1,'a',10),(1,'a',30),(2,'missing',30),(3,NULL,50);" +
            "INSERT INTO c VALUES('a','first'),('a','second')";
        db.Execute(setup);
        native.Execute(setup);
        foreach (string predicate in new[] { "id=1", "id>=2", "name IS NULL", "name='first'", "id=1 OR name IS NULL" })
        foreach (string projection in new[] { "id", "id,name,v" })
        {
            string sql = $"SELECT {projection} FROM (SELECT a.id,c.name,a.v FROM a LEFT JOIN c ON a.k=c.k " +
                $"{operation} SELECT b.id,c.name,b.v FROM b LEFT JOIN c ON b.k=c.k) WHERE {predicate} ORDER BY {projection}";
            var expected = native.Query(sql);
            Assert.That(expected.ResultCode, Is.Zero, sql);
            SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
        }
        // Set representatives are not interchangeable under a later BINARY
        // comparison when the inner duplicate key uses NOCASE or RTRIM.
        foreach (string collation in new[] { "NOCASE", "RTRIM" })
        {
            string sql = $"SELECT id FROM (SELECT id,k COLLATE {collation} AS k,v FROM a {operation} SELECT id,k,v FROM b) " +
                "WHERE k COLLATE BINARY='a' ORDER BY id";
            SqlEngineTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        }
    }

    [TestCase(false),TestCase(true)]
    public void LargeIntegerParametersPreserveRealIndexBounds(bool clustered)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE r(v REAL PRIMARY KEY,p INT)"+(clustered?" WITHOUT ROWID":"")+";INSERT INTO r VALUES(3175546974276630385,1),(-3175546974276630385,2),(2.0,3);";
        db.Execute(setup);native.Execute(setup);
        foreach(string predicate in new[]{"?1<v","v>?1","v>=?1","v<?1","v<=?1","v=?1","v BETWEEN ?1 AND ?1+1024"})
        {
            string sql="SELECT p FROM r WHERE "+predicate+" ORDER BY p";using var s=db.Prepare(sql).Statement!;
            foreach(var value in new[]{SqlValue.FromInteger(3175546974276630385),SqlValue.FromInteger(-3175546974276630385),SqlValue.FromText("3175546974276630385"),SqlValue.FromInteger(2),SqlValue.FromReal(2)})
            {
                s.BindValue(1,value);var rows=new List<SqlValue[]>();while(s.Step()==ResultCode.Row)rows.Add([s.CopyValue(0)]);
                var parameter=value.Type switch{StorageClass.Integer=>NativeValue.From(value.Integer),StorageClass.Real=>NativeValue.From(value.Real),_=>NativeValue.From(value.GetText())};
                SqlEngineTests.AssertRows(native.Query(sql,parameter).Rows,rows);s.Reset();
            }
        }
    }
    [Test]
    public void PartialImplicationKeepsNullAffinityOriginAndOrContracts()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a NUMERIC,b TEXT);CREATE INDEX nn ON t(a) WHERE a IS NOT NULL;CREATE INDEX oo ON t(b) WHERE b='x' OR b='y';"+
            "INSERT INTO t VALUES(1,NULL,'x'),(2,0,'y'),(3,1,'z'),(4,1.5,'x'),(5,9007199254740993,'x'),(6,'abc','a'),(7,x'31','x');ANALYZE;";
        db.Execute(setup);native.Execute(setup);
        foreach(string where in new[]{"a=1","a>1","a<>0","a=?1","a IS NULL","a IS ?1","a=1 OR a IS NULL","a=1 OR a=2",
            "b='x'","b='y' AND a>0","b='z'","b='x' OR b='z'","b='X' COLLATE NOCASE","a=9007199254740993","a<9007199254740992.0"})
        {
            string sql="SELECT id,a,b FROM t WHERE "+where+" ORDER BY id";
            using var s=db.Prepare(sql).Statement!;
            if(s.ParameterCount!=0)s.BindNull(1);
            var rows=new List<SqlValue[]>();while(s.Step()==ResultCode.Row)rows.Add(Enumerable.Range(0,s.ColumnCount).Select(s.CopyValue).ToArray());
            SqlEngineTests.AssertRows(native.Query(sql,where.Contains("?1",StringComparison.Ordinal)?new[]{NativeValue.Null}:[]).Rows,rows);
        }
        using var indexed=db.Prepare("SELECT id FROM t INDEXED BY nn WHERE a>0").Statement!;
        Assert.That(indexed.GetQueryPlan().Any(p=>p.Detail.Contains("INDEX nn",StringComparison.Ordinal)),Is.True);
        foreach(string predicate in new[]{"b='x'","b='y'"})
            SqlEngineTests.AssertRows(native.Query("SELECT id FROM t INDEXED BY oo WHERE "+predicate+" ORDER BY id").Rows,db.Query("SELECT id FROM t INDEXED BY oo WHERE "+predicate+" ORDER BY id"));
    }
    [TestCase(1024),TestCase(16777216)]
    public void UnionPushdownPrunesDeadPayloadAndRespectsFences(long budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        string setup=BenchmarkFixtures.M16Fixtures.Setup(300,256)+"CREATE VIEW uv AS SELECT id,b,p FROM t UNION ALL SELECT id,b,p FROM t;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT id FROM uv WHERE b=123", "SELECT id FROM uv ORDER BY id LIMIT 3", "SELECT id,p FROM uv WHERE b=123",
            "SELECT id FROM (SELECT id,b,p FROM t UNION ALL SELECT id,b,p FROM t) x WHERE b>=120 AND b<123 ORDER BY id",
            "WITH c AS NOT MATERIALIZED(SELECT id,b,p FROM t UNION ALL SELECT id,b,p FROM t) SELECT id FROM c WHERE b=123",
            "WITH c AS MATERIALIZED(SELECT id,b,p FROM t UNION ALL SELECT id,b,p FROM t) SELECT id FROM c WHERE b=123",
            "SELECT id FROM (SELECT id,b FROM t UNION ALL SELECT id,b FROM t ORDER BY b LIMIT 4) x WHERE b=123",
            "SELECT id FROM (SELECT id,b FROM t UNION ALL SELECT id,b FROM t ORDER BY b LIMIT 4 OFFSET 242) x WHERE b=123",
            "SELECT b FROM (SELECT count(*) id,b FROM t GROUP BY b UNION ALL SELECT count(*) id,b FROM t GROUP BY b) x WHERE id=1 ORDER BY b LIMIT 3",
            "SELECT x.id FROM t LEFT JOIN (SELECT id,b FROM t UNION ALL SELECT id,b FROM t) x ON t.id=x.id WHERE t.id<3 ORDER BY t.id,x.id",
            "SELECT id FROM (SELECT id,CAST(b AS TEXT) b FROM t UNION ALL SELECT id,b FROM t) x WHERE b='123'",
            "SELECT id FROM (SELECT id,row_number() OVER(ORDER BY b) b FROM t UNION ALL SELECT id,b FROM t) x WHERE b=123",
            "WITH RECURSIVE c(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM c WHERE n<8),d(v) AS(SELECT 1 UNION ALL SELECT 2) SELECT n,v FROM c CROSS JOIN d ORDER BY n,v"})
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql+expected.Error);var actual=db.Query(sql);Assert.That(actual.Count,Is.EqualTo(expected.Rows.Length),sql);SqlEngineTests.AssertRows(expected.Rows,actual);}
        using var s=db.Prepare("SELECT id,p FROM uv WHERE b=?1").Statement!;
        foreach(long value in new[]{123L,299L,1000L,123L})
        {s.Bind(1,value);var rows=new List<SqlValue[]>();while(s.Step()==ResultCode.Row)rows.Add([s.CopyValue(0),s.CopyValue(1)]);SqlEngineTests.AssertRows(native.Query("SELECT id,p FROM uv WHERE b=?1",NativeValue.From(value)).Rows,rows);s.Reset();}
        db.Execute("DROP INDEX ib;ANALYZE");s.Bind(1,123);Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));
    }
    [Test]
    public void BoundariesRejectMalformedWidthsAndPreserveNonAsciiNamesAndBlobs()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,é INT,É INT,k REAL,p);CREATE INDEX ti ON t(é);"+
            "INSERT INTO t VALUES(1,1,2,9007199254740993,x'616263'),(2,2,1,9007199254740992,'abc');CREATE TABLE u(k INT);INSERT INTO u VALUES(1),(2);";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT t.id FROM t JOIN u ON t.É=u.k WHERE t.é=1 AND u.k=2",
            "SELECT id FROM (SELECT id,k FROM t UNION ALL SELECT id,k FROM t) x WHERE k=9007199254740993",
            "SELECT id FROM (SELECT id,p FROM t UNION ALL SELECT id,p FROM t) x WHERE p LIKE 'ab%' ORDER BY id",
            "SELECT id FROM (SELECT id,p FROM t UNION ALL SELECT id,p FROM t) x WHERE p GLOB 'ab*' ORDER BY id"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        Assert.That(db.Prepare("SELECT * FROM (SELECT id,k FROM t UNION ALL SELECT id FROM t) x WHERE k=1").Code,Is.EqualTo(ResultCode.Error));
        int calls=0;using var callback=db.RegisterScalar("seen",1,(c,a)=>{calls++;c.SetResult(a[0]);});
        db.Query("SELECT id FROM (SELECT id,seen(é) b FROM t UNION ALL SELECT id,seen(é) b FROM t) x WHERE b=1");Assert.That(calls,Is.EqualTo(4));
    }
}
