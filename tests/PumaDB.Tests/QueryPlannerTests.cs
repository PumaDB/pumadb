using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class QueryPlannerTests
{
    [Test]
    public void WinningJoinPathsPreserveDependenciesAfterReorderingAndSchemaReprepare()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,k INT);CREATE TABLE b(id INTEGER PRIMARY KEY,k INT);CREATE TABLE c(id INTEGER PRIMARY KEY,k INT);"+
            "CREATE INDEX ak ON a(k);CREATE INDEX bk ON b(k);CREATE INDEX ck ON c(k);"+
            string.Concat(new[]{("a",24),("b",5),("c",12)}.Select(t=>"INSERT INTO "+t.Item1+" VALUES"+string.Join(',',Enumerable.Range(1,t.Item2).Select(i=>$"({i},{i%4})"))+";"))+"ANALYZE;";
        db.Execute(setup);native.Execute(setup);int changes=0;
        foreach(string sources in new[]{"a,b,c","a,c,b","b,a,c","b,c,a","c,a,b","c,b,a","a CROSS JOIN b CROSS JOIN c"})
        foreach(string predicate in new[]{"a.k=b.k AND b.k=c.k AND c.id<=?1","a.k=b.k AND b.k=c.k AND (a.id<3 OR a.id>20) AND c.id<=?1"})
        {
            string sql=$"SELECT a.id,b.id,c.id FROM {sources} WHERE {predicate} ORDER BY a.id,b.id,c.id";
            using var statement=db.Prepare(sql).Statement!;
            foreach(int bound in new[]{2,9})
            {
                if(bound==9){string ddl=$"CREATE INDEX extra{changes++} ON b(id,k)";db.Execute(ddl);native.Execute(ddl);}
                statement.Bind(1,bound);var rows=new List<PumaDB.Values.SqlValue[]>();ResultCode code;
                while((code=statement.Step())==ResultCode.Row)rows.Add([statement.CopyValue(0),statement.CopyValue(1),statement.CopyValue(2)]);
                Assert.That(code,Is.EqualTo(ResultCode.Done),db.LastError?.Message);statement.Reset();
                SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(bound)).Rows,rows);
            }
            Assert.That(statement.GetStatus(StatementStatus.Reprepares),Is.GreaterThan(0));
        }
    }
    [TestCase("SELECT id,k,v FROM t WHERE k=3 AND v BETWEEN 100 AND 400 ORDER BY v,id")]
    [TestCase("SELECT id,k,v FROM t INDEXED BY tv WHERE k=3 AND v>100 AND v<400 ORDER BY v,id")]
    [TestCase("SELECT id,k,v FROM t WHERE k IN (2,2,4,NULL) AND v>=100 ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE v%17=3 ORDER BY id")]
    [TestCase("SELECT id,v FROM t WHERE k>2 AND v<100 ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE k IN (1,3,5) OR id=99 ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE id>12.5 AND id<19.5 ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE id=12.5 OR id=15 ORDER BY id")]
    [TestCase("SELECT id FROM t WHERE id<'x' AND id>195 ORDER BY id")]
    [TestCase("SELECT id,k FROM t WHERE k IS NULL ORDER BY id")]
    [TestCase("SELECT t.id,u.id FROM t JOIN u ON t.k=u.k WHERE t.id<10 ORDER BY t.id,u.id")]
    [TestCase("SELECT u.id,t.v FROM u LEFT JOIN t ON t.id=u.id*71 ORDER BY u.id")]
    [TestCase("SELECT u.id,t.v FROM u FULL JOIN t ON t.id=u.id*71 ORDER BY u.id,t.v")]
    [TestCase("SELECT id,(SELECT sum(v) FROM t WHERE t.k=u.k) FROM u ORDER BY id")]
    [TestCase("SELECT id,k,v FROM t NOT INDEXED WHERE k=3 AND v<400 ORDER BY id")]
    public void BoundedAccessMatchesNative(string sql)
    {
        const string schema="CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,v INT);CREATE TABLE u(id INTEGER PRIMARY KEY,k INT);"+
            "CREATE INDEX tv ON t(k,v DESC);CREATE INDEX te ON t(v%17);CREATE INDEX tp ON t(v) WHERE k>2;CREATE INDEX uk ON u(k);";
        using var native=new NativeDatabase(); using var db=Database.Open(":memory:");
        db.Execute(schema); native.Execute(schema);
        string setup="INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,200).Select(i=>$"({i},{(i%19==0?"NULL":(i%7).ToString())},{i*7919%1009})"))+";"+
            "INSERT INTO u VALUES"+string.Join(',',Enumerable.Range(1,9).Select(i=>$"({i},{i%7})"))+";";
        db.Execute(setup); native.Execute(setup);
        var expected=native.Query(sql); Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }

    [Test]
    public void StatisticsEnableSkipScanAndTextPrefixPaths()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE s(a INT,b INT,label TEXT COLLATE NOCASE);CREATE INDEX sab ON s(a,b);CREATE INDEX sl ON s(label);INSERT INTO s VALUES"+
            string.Join(',',Enumerable.Range(1,400).Select(i=>$"({i%2},{i},'{(i%2==0?"az":"AZ")}{i}')"))+";ANALYZE;";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT a,b FROM s WHERE b=17 ORDER BY a,b","SELECT a,b FROM s WHERE (a,b)=(1,17)","SELECT b FROM s WHERE label LIKE 'az1%' ORDER BY b"})
        {
            var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
        }
        using var statement=db.Prepare("SELECT a,b FROM s WHERE b=17 ORDER BY a,b").Statement!;
        Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("SKIP-SCAN",StringComparison.Ordinal)),Is.True);
    }
    [Test]
    public void FlattenedDerivedTablesAndJoinOrderingPreserveResults()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,v INT);CREATE TABLE b(id INTEGER PRIMARY KEY,v INT);INSERT INTO a VALUES(1,3),(2,7),(3,9);INSERT INTO b VALUES(1,4),(2,8);";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT x.k FROM (SELECT id+1 AS k,v FROM a WHERE v>3) x WHERE x.v<10 ORDER BY x.k","SELECT a.id,b.v FROM a,b WHERE b.id=1 AND a.id=b.id ORDER BY a.id","SELECT a.id,b.id,c.id FROM a JOIN b ON b.id=c.id JOIN a c ON a.id=b.id ORDER BY a.id"})
        {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
    }
    [Test]
    public void IndexCursorVisitsInteriorAndOverflowKeysWithSinglePageCache()
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-index-range-"+Guid.NewGuid().ToString("N")+".db");
        try
        {
            using var native=new NativeDatabase(path);
            native.Execute("PRAGMA page_size=512;PRAGMA journal_mode=WAL;CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT,v INT);CREATE INDEX tk ON t(k COLLATE NOCASE,v DESC)");
            native.Execute("WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<800) INSERT INTO t SELECT x,printf('%s%0500d',char(65+x%5),x%31),x FROM n");
            using var db=Database.Open(path,new() { Storage=new() { CachePages=1 } });
            foreach(string sql in new[]{"SELECT id,k,v FROM t INDEXED BY tk ORDER BY id","SELECT id,k FROM t INDEXED BY tk WHERE k COLLATE NOCASE>='C' AND k COLLATE NOCASE<'E' ORDER BY id"})
            {var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));}
        }
        finally {foreach(string suffix in new[]{"","-wal","-shm"}) File.Delete(path+suffix);}
    }
}
