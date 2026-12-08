using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class BoundQueryExpressionTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,n NUMERIC,s TEXT COLLATE NOCASE,r REAL,b BLOB);" +
        "CREATE INDEX tn ON t(n,s);CREATE TABLE u(k TEXT COLLATE RTRIM);" +
        "INSERT INTO t VALUES(1,1,'A',1,x'01'),(2,'2','a',2.5,x'02'),(3,NULL,NULL,NULL,NULL),(4,'x','B',4,x'00'),(5,0,'a ',0,x'01');" +
        "INSERT INTO u VALUES('1'),('2'),('5'),('missing'),(NULL);";

    [TestCase("SELECT id,n='1',s='a',s COLLATE BINARY='a',r='1',b=x'01' FROM t NOT INDEXED WHERE n IS NOT NULL ORDER BY id")]
    [TestCase("SELECT id,n FROM t WHERE n BETWEEN '0' AND '2' AND (s='a' OR r IS NULL) ORDER BY id")]
    [TestCase("SELECT id,n NOT BETWEEN 1 AND NULL,NOT n,~n,-n FROM t NOT INDEXED ORDER BY id")]
    [TestCase("SELECT id,n IS NULL,n IS NOT NULL,n IS 1,n IS NOT 1 FROM t NOT INDEXED ORDER BY id")]
    [TestCase("SELECT id,n IS TRUE,n IS FALSE,n IS NOT TRUE,n IS NOT FALSE FROM t NOT INDEXED ORDER BY id")]
    [TestCase("SELECT id,n IN ('1',NULL,2),n NOT IN ('1',NULL,2),s IN ('a','b'),s COLLATE BINARY IN ('a','b') FROM t NOT INDEXED WHERE id IN (1,2,3,4,5) ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE n IN ('1',2) OR id=5 ORDER BY id")]
    [TestCase("WITH x(v) AS (SELECT s FROM t UNION ALL SELECT 1) SELECT v,v IN (1,2,3),v IN (1,2),v NOT IN (1,NULL) FROM x ORDER BY typeof(v),v")]
    [TestCase("WITH x(v) AS (SELECT s FROM t UNION ALL SELECT 1 UNION ALL SELECT '1') SELECT v,v IN (1,2,3),v='1',v=1 FROM x ORDER BY typeof(v),v")]
    [TestCase("SELECT v,v='1',v=1 FROM (SELECT n AS v FROM t UNION ALL SELECT '1') ORDER BY typeof(v),v")]
    [TestCase("WITH x(v) AS (SELECT NULL UNION ALL SELECT s FROM t) SELECT v,v='1',v=1 FROM x ORDER BY typeof(v),v")]
    [TestCase("SELECT v,v='1',v=1 FROM (SELECT s AS v FROM t UNION ALL SELECT CASE WHEN 1 THEN 1 ELSE '1' END) ORDER BY typeof(v),v")]
    [TestCase("SELECT a.id,a.n=b.k,b.k=a.n,a.s=b.k FROM t a CROSS JOIN u b WHERE a.id<4 ORDER BY a.id,b.rowid")]
    [TestCase("SELECT a.rowid,b.rowid,b.n FROM u a LEFT JOIN t b ON b.id=a.k AND b.n>0 ORDER BY a.rowid")]
    [TestCase("SELECT a.rowid,b.rowid FROM u a FULL JOIN t b ON b.n=a.k WHERE b.n IS NULL OR a.k IS NULL ORDER BY a.rowid,b.rowid")]
    [TestCase("SELECT a.id,b.id FROM t a JOIN t b ON a.n=b.n AND b.s COLLATE BINARY=a.s WHERE a.id<4 ORDER BY a.id,b.id")]
    [TestCase("SELECT k,(SELECT sum(n) FILTER(WHERE n>0) FROM t WHERE t.id=u.k) FROM u ORDER BY rowid")]
    [TestCase("SELECT k,(SELECT (SELECT sum(n) FROM t WHERE id=u.k)) FROM u ORDER BY rowid")]
    [TestCase("SELECT s,sum(n+1) FILTER(WHERE r>0),min(id) FROM t GROUP BY s ORDER BY s")]
    [TestCase("SELECT id FROM t NOT INDEXED WHERE (n=0 AND abs(-9223372036854775808)) OR id=1")]
    [TestCase("SELECT id FROM t NOT INDEXED WHERE (id=1 OR abs(-9223372036854775808)) AND id=1")]
    [TestCase("SELECT a.id,b.id FROM t a CROSS JOIN t b WHERE a.id=b.id AND b.n=abs(-2) ORDER BY a.id,b.id")]
    [TestCase("SELECT a.id,b.id FROM t a LEFT JOIN t b ON a.id=b.id AND b.n=abs(-2) ORDER BY a.id")]
    [TestCase("SELECT a.id,b.id FROM t a FULL JOIN t b ON a.id=b.id AND b.n=abs(-2) ORDER BY a.id,b.id")]
    [TestCase("SELECT a.id,coalesce(NULL,abs(-2)),hex('x') FROM t a CROSS JOIN t b WHERE a.id=b.id AND a.id=1")]
    [TestCase("SELECT a.id FROM t a CROSS JOIN t b WHERE a.id=b.id AND (b.id=1 OR abs(-9223372036854775808)) AND a.id=1")]
    [TestCase("SELECT a.id FROM t a CROSS JOIN t b WHERE a.id=b.id AND (b.id=0 AND abs(-9223372036854775808))")]
    public void BoundAndFallbackExpressionsMatchSqlite(string sql)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = 1024 });
        using var native = new NativeDatabase(); db.Execute(Setup); native.Execute(Setup);
        var expected = native.Query(sql);
        if (expected.ResultCode == 0) SqlEngineTests.AssertRows(expected.Rows, db.Query(sql));
        else Assert.That((int)Assert.Throws<EngineException>(() => db.Query(sql))!.Code & 255, Is.EqualTo(expected.ResultCode));
    }

    [Test]
    public void InterleavedStatementsResetTheirOwnBindingsAndRetainRows()
    {
        using var db = Database.Open(":memory:"); db.Execute(Setup);
        const string sql = "SELECT a.id,(SELECT sum(b.n) FROM t b WHERE b.id<=a.id AND b.id<=?1) FROM t a NOT INDEXED WHERE a.id<=?1 ORDER BY a.id";
        using var first = db.Prepare(sql).Statement!; using var second = db.Prepare(sql).Statement!;
        foreach (int limit in new[] { 2, 1, 2 })
        {
            first.Bind(1, limit); second.Bind(1, 1);
            Assert.That(first.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(first.GetInt64(1), Is.EqualTo(1));
            Assert.That(second.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(second.GetInt64(1), Is.EqualTo(1));
            Assert.That(second.Step(), Is.EqualTo(ResultCode.Done));
            if (limit == 2) { Assert.That(first.Step(), Is.EqualTo(ResultCode.Row)); Assert.That(first.GetInt64(1), Is.EqualTo(3)); }
            Assert.That(first.Step(), Is.EqualTo(ResultCode.Done)); first.Reset(); second.Reset();
        }
    }

    [Test]
    public void UnusedInlinePayloadsDoNotAllocateForEachInputRow()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,n REAL,payload TEXT);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,128).Select(i=>$"({i},{i},'{new string('x',1800)}')")));
        foreach(string sql in new[]{"SELECT n FROM t NOT INDEXED WHERE n>=0","SELECT sum(n) FROM t NOT INDEXED WHERE n>=0"})
        {
            using var statement=db.Prepare(sql).Statement!;
            while(statement.Step()==ResultCode.Row){}statement.Reset();
            long before=GC.GetAllocatedBytesForCurrentThread();double sum=0;ResultCode code;
            while((code=statement.Step())==ResultCode.Row)sum+=statement.GetDouble(0);
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.That(code,Is.EqualTo(ResultCode.Done));Assert.That(sum,Is.EqualTo(8256));
            Assert.That(allocated,Is.LessThan(100_000),sql+" must not copy the 230 KB of unused text.");
        }
    }

    [TestCase(1)] [TestCase(32)]
    public void ColumnMasksPreserveOldRecordDefaultsRealValuesAndGeneratedColumns(int cachePages)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=cachePages}});using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,n INTEGER,r REAL,payload TEXT);CREATE INDEX tr ON t(n,r);"+
            "INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,40).Select(i=>$"({i},{i%5},{i},'{new string('x',5000)}')"))+
            ";ALTER TABLE t ADD COLUMN d INTEGER DEFAULT 99;CREATE TABLE g(id INTEGER PRIMARY KEY,n INTEGER,r REAL,v AS(n+1));"+
            "CREATE INDEX gn ON g(n);INSERT INTO g(id,n,r) SELECT id,n,r FROM t;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT id,r,d FROM t WHERE n=2 ORDER BY id","SELECT id,r FROM t INDEXED BY tr WHERE n=3 ORDER BY id",
            "SELECT id,r,d FROM t NOT INDEXED WHERE id BETWEEN 7 AND 21 ORDER BY id","SELECT id,v,r FROM g WHERE n=1 OR id=3 ORDER BY id"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
}
