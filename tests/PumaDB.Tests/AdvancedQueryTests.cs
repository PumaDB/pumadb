using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class AdvancedQueryTests
{
    private const string Setup = "CREATE TABLE t(a INT,b TEXT COLLATE NOCASE);" +
        "INSERT INTO t VALUES(1,'A'),(2,'a'),(3,'B'),(4,NULL),(5,'c');";

    [TestCase("VALUES(1,'x'),(2,'y'),(NULL,'z')")]
    [TestCase("SELECT a FROM t WHERE a<3 UNION ALL SELECT a FROM t WHERE a>3 ORDER BY 1 DESC")]
    [TestCase("SELECT b FROM t UNION SELECT 'a' ORDER BY 1")]
    [TestCase("SELECT a FROM t INTERSECT SELECT 2 UNION SELECT 9 ORDER BY 1")]
    [TestCase("SELECT a FROM t EXCEPT SELECT 2 ORDER BY 1 DESC LIMIT 2 OFFSET 1")]
    [TestCase("SELECT 1 AS x UNION SELECT 2 AS y ORDER BY y DESC")]
    [TestCase("SELECT x.a,x.b FROM (SELECT a,b FROM t WHERE a>2) x ORDER BY a")]
    [TestCase("SELECT x.n FROM (SELECT count(*) AS n FROM t) AS x")]
    [TestCase("SELECT * FROM (SELECT 1 AS a,2 AS a)")]
    [TestCase("WITH x AS (SELECT a,b FROM t WHERE a<3) SELECT * FROM x ORDER BY a")]
    [TestCase("WITH x(c,d) AS MATERIALIZED (SELECT a,b FROM t WHERE a<3) SELECT c,d FROM x ORDER BY c")]
    [TestCase("WITH x AS NOT MATERIALIZED (SELECT a FROM t) SELECT l.a,r.a FROM x l JOIN x r ON l.a=r.a ORDER BY l.a")]
    [TestCase("WITH x AS (SELECT * FROM y), y AS (VALUES(7),(8)) SELECT * FROM x")]
    [TestCase("WITH x AS (VALUES(1)) SELECT (WITH x AS (VALUES(2)) SELECT * FROM x),* FROM x")]
    [TestCase("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<7) SELECT sum(x),count(*) FROM n")]
    [TestCase("WITH RECURSIVE n(x) AS (VALUES(1) UNION SELECT (x+1)%5 FROM n) SELECT x FROM n ORDER BY x")]
    [TestCase("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n LIMIT 5 OFFSET 2) SELECT x FROM n")]
    [TestCase("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x*2 FROM n WHERE x<4 UNION ALL SELECT x*2+1 FROM n WHERE x<4 ORDER BY 1 DESC) SELECT x FROM n")]
    [TestCase("SELECT a FROM t WHERE a IN (SELECT column1 FROM (VALUES(1),(3))) ORDER BY a")]
    [TestCase("SELECT a,(WITH x AS (SELECT t.a+1 AS n) SELECT n FROM x) FROM t ORDER BY a")]
    [TestCase("SELECT a,(WITH x AS (SELECT t.a AS n) SELECT n FROM x) FROM t ORDER BY a")]
    [TestCase("SELECT 'A' UNION SELECT 'a' COLLATE NOCASE ORDER BY 1")]
    [TestCase("SELECT 1 UNION SELECT 1.0 ORDER BY 1")]
    [TestCase("SELECT a AS b,b AS c FROM t ORDER BY b DESC")]
    [TestCase("SELECT b,count(*) AS n FROM t GROUP BY 1 ORDER BY n DESC,b")]
    [TestCase("SELECT DISTINCT b FROM t ORDER BY b")]
    public void QueryTreesMatchNative(string sql)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        db.Execute(Setup); native.Execute(Setup);
        var expected = native.Query(sql); Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
    }

    [TestCase("SELECT min(a),count(*),b FROM t")]
    [TestCase("SELECT max(a),sum(a),b FROM t")]
    [TestCase("SELECT min(a),max(a),b FROM t")]
    [TestCase("SELECT max(a),min(a),b FROM t")]
    [TestCase("SELECT min(a),max(a),min(a),b FROM t")]
    [TestCase("SELECT min(a),max(a),min(t.a),b FROM t")]
    [TestCase("SELECT min(a ORDER BY b),b FROM t")]
    [TestCase("SELECT min(a ORDER BY abs(-9223372036854775808)),b FROM t")]
    [TestCase("SELECT max(a),min(a) FILTER(WHERE 0),b FROM t")]
    [TestCase("SELECT min(a) FILTER(WHERE a<9),max(a) FILTER(WHERE a<5),b FROM t")]
    [TestCase("SELECT min(a) FILTER(WHERE 0),count(*),b FROM t")]
    [TestCase("SELECT g,min(a),count(*),b FROM t GROUP BY g ORDER BY g")]
    [TestCase("SELECT g,max(a),min(a) FILTER(WHERE 0),b FROM t GROUP BY g ORDER BY g")]
    [TestCase("SELECT g,min(a ORDER BY b),b FROM t GROUP BY g ORDER BY g")]
    [TestCase("SELECT g,min(a) FILTER(WHERE a<9),max(a) FILTER(WHERE a<5),b FROM t GROUP BY g ORDER BY g")]
    [TestCase("SELECT g,min(DISTINCT a),b FROM t GROUP BY g ORDER BY g")]
    [TestCase("SELECT min(a),b FROM t WHERE g=2")]
    [TestCase("SELECT min(a),count(*),b FROM t WHERE 0")]
    public void BareAggregateColumnsFollowNativeAccumulatorFlags(string sql)
    {
        const string setup="CREATE TABLE t(g,a,b);INSERT INTO t VALUES(1,5,'middle'),(1,1,'min'),(1,9,'max'),(2,NULL,'null first'),(2,NULL,'null last'),(3,2,'equal first'),(3,2,'equal last');";
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});using var native=new NativeDatabase();
        db.Execute(setup);native.Execute(setup);
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }

    [TestCase("SELECT avg(random())=avg(random()) FROM t")]
    [TestCase("SELECT avg(random()+a)=avg(random()+t.a) FROM t")]
    [TestCase("SELECT avg(CASE WHEN a>1 THEN random() ELSE 0 END)=avg(CASE WHEN a>1 THEN random() ELSE 0 END) FROM t")]
    [TestCase("SELECT avg((SELECT random()))=avg((SELECT random())) FROM t")]
    [TestCase("SELECT group_concat(a ORDER BY a DESC)=group_concat(a ORDER BY a DESC) FROM t")]
    [TestCase("SELECT sum(a) FILTER(WHERE a<3)=sum(a) FILTER(WHERE a<3) FROM t")]
    public void AggregateStateSharingMatchesNative(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(a);INSERT INTO t VALUES(1),(2),(3);";db.Execute(setup);native.Execute(setup);
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }
    [Test]
    public void AggregateSharingPreservesFilterOrderingDistinctAndCollation()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(a,b);INSERT INTO t VALUES(1,'A'),(1,'a'),(3,'b');";db.Execute(setup);native.Execute(setup);
        const string sql="SELECT sum(a),sum(DISTINCT a),sum(a) FILTER(WHERE a<3),sum(a) FILTER(WHERE a>1),group_concat(b ORDER BY b),group_concat(b ORDER BY b DESC),count(DISTINCT b COLLATE NOCASE),count(DISTINCT b COLLATE BINARY) FROM t";
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }

    [Test]
    public void RecursiveCoroutineStopsAtOuterLimitAndSurvivesInterleavedStatements()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=2048});
        const string sql="WITH RECURSIVE n(x) AS (VALUES(?1) UNION ALL SELECT x+1 FROM n) SELECT x FROM n LIMIT 6";
        using var a=db.Prepare(sql).Statement!;using var b=db.Prepare(sql).Statement!;a.Bind(1,0);b.Bind(1,100);
        for(int i=0;i<6;i++)
        {Assert.That(a.Step(),Is.EqualTo(ResultCode.Row));Assert.That(a.GetInt64(0),Is.EqualTo(i));Assert.That(b.Step(),Is.EqualTo(ResultCode.Row));Assert.That(b.GetInt64(0),Is.EqualTo(100+i));}
        Assert.That(a.Step(),Is.EqualTo(ResultCode.Done));Assert.That(b.Step(),Is.EqualTo(ResultCode.Done));
        a.Reset();a.Bind(1,20);Assert.That(a.Step(),Is.EqualTo(ResultCode.Row));Assert.That(a.GetInt64(0),Is.EqualTo(20));a.Reset();
        Assert.That(db.Query("SELECT 1")[0][0].Integer,Is.EqualTo(1));
    }
    [Test]
    public void RecursivePriorityQueueAndMaterializedRowsSpill()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});using var native=new NativeDatabase();
        foreach(string sql in new[]{
            "WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x*2 FROM n WHERE x<150 UNION ALL SELECT x*2+1 FROM n WHERE x<150 ORDER BY 1) SELECT x FROM n ORDER BY x",
            "WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<250),m AS MATERIALIZED (SELECT x FROM n) SELECT x FROM m ORDER BY x DESC LIMIT 7"})
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
    }

    [Test]
    public void WithAndAdvancedQueryOperandsDriveDml()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,v INT);CREATE TABLE b(id INTEGER PRIMARY KEY,v INT);INSERT INTO a VALUES(1,3),(2,7),(3,9);INSERT INTO b VALUES(1,4),(2,8);";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "WITH x AS (VALUES(4,10)) INSERT INTO a SELECT * FROM x RETURNING *",
            "WITH x AS (SELECT id,v+2 AS v FROM b) UPDATE a SET v=x.v FROM x WHERE a.id=x.id RETURNING *",
            "UPDATE a SET v=x.v FROM (SELECT id,sum(v) AS v FROM b GROUP BY id) x WHERE a.id=x.id RETURNING *",
            "WITH x AS (SELECT 4 AS id) DELETE FROM a WHERE id IN (SELECT id FROM x) RETURNING *"})
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));SqlEngineTests.AssertRows(native.Query("SELECT * FROM a ORDER BY id").Rows,db.Query("SELECT * FROM a ORDER BY id"));}
    }

    [TestCase("SELECT 1 UNION SELECT 1,2")]
    [TestCase("VALUES(1),(1,2)")]
    [TestCase("WITH x(a,b) AS (SELECT 1) SELECT * FROM x")]
    [TestCase("WITH x AS (SELECT * FROM x) SELECT * FROM x")]
    [TestCase("WITH x AS (SELECT * FROM y),y AS (SELECT * FROM x) SELECT * FROM x")]
    [TestCase("WITH RECURSIVE x(a) AS (VALUES(1) UNION ALL SELECT sum(a) FROM x) SELECT * FROM x")]
    [TestCase("SELECT 1 UNION SELECT 2 ORDER BY 3")]
    [TestCase("SELECT 1 UNION SELECT 2 ORDER BY 9223372036854775807")]
    public void InvalidQueryTreesFailAtPrepare(string sql)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        var expected = native.Query(sql); Assert.That(expected.ResultCode, Is.Not.Zero);
        var result = db.Prepare(sql); using var statement = result.Statement;
        Assert.That((int)result.Code & 255, Is.EqualTo(expected.ResultCode), db.LastError?.Message);
    }

    [TestCase("SELECT * FROM l LEFT JOIN r ON l.a=s.a JOIN s")]
    [TestCase("SELECT * FROM l JOIN r ON l.a=s.a FULL JOIN s")]
    [TestCase("SELECT * FROM l LEFT JOIN r ON EXISTS(SELECT 1 WHERE l.a=s.a) JOIN s")]
    public void OuterOnCannotReferenceLaterSources(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();const string setup="CREATE TABLE l(a);CREATE TABLE r(a);CREATE TABLE s(a);";
        db.Execute(setup);native.Execute(setup);Assert.That(native.Query(sql).ResultCode,Is.Not.Zero);Assert.That(db.Prepare(sql).Code,Is.EqualTo(ResultCode.Error));
    }

    [Test]
    public void MaterializationBelongsToEachExecutionAndUsesCurrentBindings()
    {
        using var db = Database.Open(":memory:");
        using var statement = db.Prepare("WITH x(a) AS (SELECT ?1) SELECT l.a+r.a FROM x l JOIN x r").Statement!;
        for (int i = 1; i < 5; i++)
        {
            statement.Bind(1, i);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row), db.LastError?.Message);
            Assert.That(statement.GetInt64(0), Is.EqualTo(i * 2));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        }
    }

    [TestCase("SELECT l.a,l.b,r.a,r.b FROM l RIGHT JOIN r ON l.a=r.a ORDER BY r.a,l.b")]
    [TestCase("SELECT l.a,l.b,r.a,r.b FROM l FULL JOIN r ON l.a=r.a ORDER BY coalesce(l.a,r.a),l.b,r.b")]
    [TestCase("SELECT * FROM l JOIN r USING(a) ORDER BY a,l.b,r.b")]
    [TestCase("SELECT * FROM l LEFT JOIN r USING(a) ORDER BY a,l.b,r.b")]
    [TestCase("SELECT * FROM l RIGHT JOIN r USING(a) ORDER BY a,l.b,r.b")]
    [TestCase("SELECT * FROM l FULL JOIN r USING(a) ORDER BY a,l.b,r.b")]
    [TestCase("SELECT a,l.a,r.a FROM l FULL JOIN r USING(a) ORDER BY a,l.a,r.a")]
    [TestCase("SELECT l.*,r.* FROM l FULL JOIN r USING(a) ORDER BY coalesce(l.a,r.a),l.b,r.b")]
    [TestCase("SELECT l.rowid,r.rowid FROM l FULL JOIN r ON l.a=r.a ORDER BY coalesce(l.a,r.a),l.b,r.b")]
    [TestCase("SELECT * FROM l NATURAL FULL JOIN r ORDER BY a,b")]
    [TestCase("SELECT * FROM l LEFT RIGHT JOIN r USING(a) ORDER BY a,l.b,r.b")]
    [TestCase("SELECT * FROM l NATURAL INNER JOIN r ORDER BY a,b")]
    [TestCase("SELECT * FROM l RIGHT OUTER JOIN r USING(a) WHERE l.a IS NULL ORDER BY a")]
    [TestCase("SELECT * FROM (SELECT * FROM l WHERE 0) x FULL JOIN r USING(a) ORDER BY a")]
    [TestCase("SELECT * FROM l FULL JOIN (SELECT * FROM r WHERE 0) x USING(a) ORDER BY a,b")]
    [TestCase("SELECT a,l.b,r.b,s.b FROM l FULL JOIN r USING(a) FULL JOIN s USING(a) ORDER BY a,l.b,r.b,s.b")]
    [TestCase("SELECT * FROM l NATURAL LEFT JOIN r NATURAL FULL JOIN s ORDER BY a,b")]
    [TestCase("SELECT l.a,r.a,l.b,r.b FROM (l LEFT JOIN r ON l.a=r.a) ORDER BY l.a,l.b,r.b")]
    [TestCase("SELECT * FROM l LEFT JOIN (r FULL JOIN s USING(a)) USING(a) ORDER BY a,l.b,r.b,s.b")]
    [TestCase("SELECT l.a,r.a,s.a,l.rowid,r.rowid FROM l FULL JOIN (r RIGHT JOIN s ON r.a=s.a) ON l.a=s.a ORDER BY l.a,r.a,s.a,l.rowid,r.rowid")]
    [TestCase("SELECT a,l.a,r.a FROM (l FULL JOIN r USING(a)) ORDER BY a,l.a,r.a")]
    [TestCase("SELECT x.a,l.b FROM (l JOIN r USING(a)) AS x ORDER BY x.a,l.b")]
    [TestCase("SELECT x.a FROM (l) AS x ORDER BY x.a")]
    public void JoinFormsMatchNative(string sql)
    {
        const string setup = "CREATE TABLE l(a INT,b TEXT);CREATE TABLE r(a INT,b TEXT);CREATE TABLE s(a INT,b TEXT);" +
            "INSERT INTO l VALUES(1,'left'),(2,'same'),(2,'other'),(NULL,'n');" +
            "INSERT INTO r VALUES(2,'same'),(3,'right'),(NULL,'n');INSERT INTO s VALUES(3,'third'),(4,'fourth');";
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        db.Execute(setup); native.Execute(setup);
        var expected = native.Query(sql); Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
    }
}
