using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class QueryAccessResidualTests
{
    [TestCase(1)] [TestCase(32)]
    public void IndexedResidualsPreserveTypesCollationsBindingsAndOwnedPayloads(int cachePages)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=cachePages},QueryMemoryBytes=1024});
        using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k INTEGER,r REAL,s TEXT COLLATE NOCASE,b,payload);"+
            "CREATE INDEX tx ON t(k,r,s,b);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,72).Select(i=>$"({i},{i%3},{(i%7==0?"NULL":i.ToString())},'{(i%2==0?"A":"a ")}',{(i%4==0?"NULL":i%4==1?"'2'":i%4==2?"2":"x'32'")},'{i}:{new string('x',5000)}')"))+";";
        db.Execute(setup);native.Execute(setup);
        foreach(string predicate in new[]{"r<8","r IS NULL","r BETWEEN 3 AND 7","s COLLATE RTRIM='a'",
            "b IN (2,'2',NULL)","NOT (b=2)","r<8 OR b IS NULL","id<8","rowid<8","r+1<9"})
        foreach(string columns in new[]{"id,r,s,b","id,payload"})
            AssertMatches(db,native,$"SELECT {columns} FROM t INDEXED BY tx WHERE k>=1 AND ({predicate}) ORDER BY id");
        foreach(string sql in new[]{
            "SELECT count(*),sum(r) FROM t INDEXED BY tx WHERE k>=1 AND r<8",
            "SELECT id,row_number() OVER(ORDER BY id) FROM t INDEXED BY tx WHERE k>=1 AND r<8 ORDER BY id",
            "SELECT id FROM t INDEXED BY tx WHERE k>=1 AND r<8 UNION ALL SELECT id FROM t WHERE id=72",
            "SELECT u.id,t.payload FROM t u LEFT JOIN t INDEXED BY tx ON t.k=u.k AND t.r<8 WHERE u.id<4 ORDER BY u.id,t.id",
            "SELECT id FROM t INDEXED BY tx WHERE k>=1 AND r<8 OR id=72 ORDER BY id"})AssertMatches(db,native,sql);
        const string query="SELECT id,payload FROM t INDEXED BY tx WHERE k>=1 AND r<?1 ORDER BY id";
        using var statement=db.Prepare(query).Statement!;
        foreach(int bound in new[]{8,0,71,3})
        {
            statement.Bind(1,bound);var actual=new List<SqlValue[]>();ResultCode code;
            while((code=statement.Step())==ResultCode.Row)actual.Add([statement.CopyValue(0),statement.CopyValue(1)]);
            Assert.That(code,Is.EqualTo(ResultCode.Done));statement.Reset();
            SqlEngineTests.AssertRows(native.Query(query,NativeValue.From(bound)).Rows,actual);
        }
    }
    [Test]
    public void RejectedIndexEntriesStillObserveProgressAndReset()
    {
        bool active=false;int progress=0;
        using var db=Database.Open(":memory:",new(){ProgressInterval=1,Progress=()=>active && ++progress>20});
        db.Execute("CREATE TABLE t(k,v,payload);CREATE INDEX tx ON t(k,v);INSERT INTO t VALUES"+
            string.Join(',',Enumerable.Range(1,100).Select(i=>$"(1,{i},'payload')")));
        using var statement=db.Prepare("SELECT payload FROM t INDEXED BY tx WHERE k=1 AND v+1<0").Statement!;
        active=true;Assert.That(statement.Step(),Is.EqualTo(ResultCode.Interrupt));
        Assert.That(statement.GetStatus(StatementStatus.Rows),Is.Zero);
        active=false;statement.Reset();Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
    }
    [TestCase(1)] [TestCase(32)]
    public void NestedCursorFramesAndScratchRowsSurviveInterleavingResetAndSpill(int cachePages)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=cachePages},QueryMemoryBytes=1024});
        using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k INTEGER,v INTEGER,s TEXT);CREATE INDEX tk ON t(k,v);"+
            "INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,140).Select(i=>$"({i},{i%13},{i},'{i}:{new string('x',700)}')"))+
            ";CREATE TABLE u(id INTEGER PRIMARY KEY,k INTEGER);INSERT INTO u VALUES(1,1),(2,2),(3,12),(4,NULL),(5,99);";
        db.Execute(setup);native.Execute(setup);
        const string correlated="SELECT u.id,(SELECT sum(v) FROM t WHERE t.k=u.k AND v>=?1),(SELECT (SELECT max(v) FROM t WHERE t.k=u.k AND v<?1)) FROM u";
        const string joined="SELECT u.id,t.id,t.s,z.id FROM u LEFT JOIN t ON t.k=u.k LEFT JOIN t z ON z.id=t.id+1 WHERE u.id<=?1";
        foreach(string sql in new[]{correlated,joined})
        {
            using var first=db.Prepare(sql).Statement!;using var second=db.Prepare(sql).Statement!;
            foreach(int limit in new[]{2,70,1,5})
            {
                first.Bind(1,limit);second.Bind(1,3);
                Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));
                var rows=new List<SqlValue[]>{Enumerable.Range(0,first.ColumnCount).Select(first.CopyValue).ToArray()};
                Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));second.Reset();
                ResultCode code;
                while((code=first.Step())==ResultCode.Row)rows.Add(Enumerable.Range(0,first.ColumnCount).Select(first.CopyValue).ToArray());
                Assert.That(code,Is.EqualTo(ResultCode.Done));
                SqlEngineTests.AssertRows(native.Query(sql,NativeValue.From(limit)).Rows,rows);first.Reset();
            }
            first.Bind(1,70);Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));first.Reset();
        }
        foreach(string sql in new[]{
            "SELECT u.id,t.id,t.s FROM u LEFT JOIN t ON t.k=u.k ORDER BY t.s DESC,u.id LIMIT 13 OFFSET 4",
            "SELECT DISTINCT u.id,t.s FROM u LEFT JOIN t ON t.k=u.k ORDER BY t.s,u.id",
            "SELECT u.id,t.id,t.s FROM u FULL JOIN t ON t.k=u.k ORDER BY u.id,t.id",
            "SELECT u.id,t.id,t.s FROM u RIGHT JOIN t ON t.k=u.k ORDER BY u.id,t.id",
            "SELECT k,count(*),sum(v),min(s) FROM t GROUP BY k ORDER BY k",
            "SELECT k,count(*),sum(v),min(s) FROM t NOT INDEXED GROUP BY k ORDER BY k"})AssertMatches(db,native,sql);
    }
    private static void AssertMatches(Database db,NativeDatabase native,string sql)
    {
        TestContext.WriteLine(sql);var expected=native.Query(sql);
        Assert.That(expected.ResultCode,Is.Zero,sql);
        SqlEngineTests.AssertRows(expected.Rows,db.Query(sql));
    }

    [TestCase("x ASC",1)] [TestCase("x DESC",1)]
    [TestCase("x COLLATE NOCASE ASC",32)] [TestCase("x COLLATE RTRIM DESC",32)]
    public void IndexRangesMembershipAndNullsMatchSqlite(string index,int cachePages)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=cachePages}});
        using var native=new NativeDatabase();
        string setup=$"CREATE TABLE t(id INTEGER PRIMARY KEY,x,v);CREATE INDEX tx ON t({index});"+
            "INSERT INTO t(x,v) VALUES(NULL,0),(NULL,1),(-2,2),(-1.5,3),(0,4),(1,5),(1,6),(1.5,7),(2,8),(3,9),('1',10),('A',11),('a',12),('a ',13),(x'61',14);";
        db.Execute(setup);native.Execute(setup);
        string collation=index.Contains("NOCASE")?" COLLATE NOCASE":index.Contains("RTRIM")?" COLLATE RTRIM":"";
        string key="x"+collation;
        var predicates=new List<string>{key+" IS NULL",key+" IS 1",key+" IN (NULL,1,1,2,'1','a')","x IS TRUE","x IS FALSE",
            key+" BETWEEN 1 AND 2",key+" BETWEEN NULL AND 2",key+" BETWEEN 1 AND NULL",key+" BETWEEN 1 AND 2 AND "+key+">1",
            key+"=1 OR id=15",key+">0 AND v<7",key+"=1 AND v>5","(x,v)=(1,6)"};
        foreach(string bound in new[]{"NULL","-1.5","1","'1'","'a'","x'61'"})
            foreach(string op in new[]{"=","IS",">",">=","<","<="})predicates.Add(key+" "+op+" "+bound);
        foreach(string predicate in predicates)
        {
            string sql=$"SELECT id FROM t INDEXED BY tx WHERE {predicate} ORDER BY id";
            AssertMatches(db,native,sql);
        }
    }

    [TestCase(1)] [TestCase(32)]
    public void ExpressionIndexCanCoverOnlyWhenAllRequiredTermsAreEnforced(int cachePages)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=cachePages}});
        using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v,payload);CREATE INDEX te ON t(v%17);"+
            "INSERT INTO t VALUES"+string.Join(',',Enumerable.Range(1,120).Select(i=>$"({i},{(i%11==0?"NULL":i.ToString())},'{new string('x',5000)}')"))+
            ";CREATE TABLE u(k);INSERT INTO u VALUES(3),(7),(NULL),(99);";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT id FROM t INDEXED BY te WHERE v%17=3",
            "SELECT id FROM t INDEXED BY te WHERE v%17>3 AND v%17<=7 ORDER BY id",
            "SELECT id FROM t INDEXED BY te WHERE v%17 BETWEEN 3 AND 7 ORDER BY id",
            "SELECT id FROM t INDEXED BY te WHERE v%17 IS NULL ORDER BY id",
            "SELECT id FROM t INDEXED BY te WHERE v%17 IN (3,7,NULL) ORDER BY id",
            "SELECT id,v,payload FROM t INDEXED BY te WHERE v%17=3 ORDER BY id",
            "SELECT id FROM t INDEXED BY te WHERE v%17=3 AND v>80 ORDER BY id",
            "SELECT id FROM t INDEXED BY te WHERE v%17=3 OR v%17 IS NULL ORDER BY id",
            "SELECT count(*) FROM t INDEXED BY te WHERE v%17=3",
            "SELECT u.k,t.id FROM u LEFT JOIN t INDEXED BY te ON t.v%17=u.k ORDER BY u.rowid,t.id",
            "SELECT u.k,t.id FROM u FULL JOIN t INDEXED BY te ON t.v%17=u.k WHERE u.k IS NULL OR t.v>90 ORDER BY u.rowid,t.id",
            "SELECT id,row_number() OVER(ORDER BY id) FROM t INDEXED BY te WHERE v%17=3 ORDER BY id"})
            AssertMatches(db,native,sql);
        using var covered=db.Prepare("SELECT id FROM t INDEXED BY te WHERE v%17=3").Statement!;
        Assert.That(covered.GetQueryPlan()!.Any(p=>p.Detail.Contains("COVERING INDEX te")),Is.True);
        using var residual=db.Prepare("SELECT id FROM t INDEXED BY te WHERE v%17=3 AND v>80").Statement!;
        Assert.That(residual.GetQueryPlan()!.Any(p=>p.Detail.Contains("COVERING")),Is.False);
    }

    [Test]
    public void AffinityChangesAndPartialBetweenBoundsKeepResiduals()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,n NUMERIC,s TEXT COLLATE NOCASE,b BLOB);"+
            "CREATE INDEX tn ON t(n);CREATE INDEX ts ON t(s);CREATE INDEX tb ON t(b);"+
            "INSERT INTO t VALUES(1,1,'1',1),(2,2,'02','2'),(3,3,'3',3),(4,NULL,NULL,NULL),(5,'x','X','x');"+
            "CREATE TABLE u(n NUMERIC,s TEXT,b BLOB);INSERT INTO u VALUES(1,'1','1'),(2,'2',2),(NULL,NULL,NULL);";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT id FROM t WHERE n BETWEEN 1 AND id-1 ORDER BY id",
            "SELECT id FROM t WHERE n BETWEEN id-1 AND 3 ORDER BY id",
            "SELECT id FROM t WHERE n BETWEEN 1 AND 3 AND n>1 ORDER BY id",
            "SELECT t.id,u.rowid FROM t JOIN u ON t.s=u.n ORDER BY t.id,u.rowid",
            "SELECT t.id,u.rowid FROM t JOIN u ON t.b=u.n ORDER BY t.id,u.rowid",
            "SELECT u.rowid,t.id FROM u LEFT JOIN t ON t.n=u.s WHERE t.n IS NULL OR t.n>1 ORDER BY u.rowid,t.id",
            "SELECT id FROM t WHERE s COLLATE BINARY='x' ORDER BY id",
            "SELECT id FROM t WHERE s LIKE '0_' ORDER BY id"})
            AssertMatches(db,native,sql);
    }
}
