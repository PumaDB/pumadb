using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

// SQL imported from the pinned, public-domain SQLite regression suite. IDs are
// retained so each case can be compared with its original Tcl fixture.
[TestFixture,NonParallelizable]
public sealed class UpstreamQueryRegressionsTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        yield return Case("selectF.test/2",
            "CREATE TABLE t1(a,b,c);INSERT INTO t1 VALUES(1,'one','I');CREATE TABLE t2(d,e,f);INSERT INTO t2 VALUES(5,'ten','XX'),(6,NULL,NULL);CREATE INDEX i1 ON t1(b,a);",
            "SELECT * FROM t2 UNION ALL SELECT * FROM t1 WHERE a<5 ORDER BY 2,1",true);
        yield return Case("join8.test/join8-10","CREATE TABLE t1(a,b,c);CREATE TABLE t2(x,y);CREATE INDEX t2x ON t2(x);",
            "SELECT avg(DISTINCT b) FROM (SELECT * FROM t2 LEFT RIGHT JOIN t1 ON c)",false);
        yield return Case("join8.test/join8-2010",
            "CREATE TABLE t1(a int,b int,c int);INSERT INTO t1 VALUES(1,2,3),(4,5,6);CREATE TABLE t2(d int,e int);INSERT INTO t2 VALUES(3,333),(4,444);CREATE TABLE t3(f int,g int);PRAGMA automatic_index=off;",
            "SELECT * FROM t1 RIGHT JOIN t2 ON c=d JOIN t3 ON f=e",false);
        yield return Case("join8.test/join8-4000",
            "CREATE TABLE t1(x INTEGER PRIMARY KEY,a,b);INSERT INTO t1 VALUES(1,5555,4);CREATE INDEX i1a ON t1(a);CREATE INDEX i1b ON t1(b);",
            "SELECT a FROM t1 NATURAL RIGHT JOIN t1 WHERE a=5555 OR (1,b)==(SELECT 2 IN (2,2),4)",false);
        yield return Case("whereL.test/200","CREATE TABLE c3(x COLLATE binary,y COLLATE nocase,z COLLATE binary);CREATE INDEX c3x ON c3(x);INSERT INTO c3 VALUES('ABC','ABC','abc');",
            "SELECT * FROM c3 WHERE x=y AND y=z AND z='abc'",false);
        yield return Case("whereL.test/300",
            "CREATE TABLE A(id INTEGER PRIMARY KEY,label TEXT);CREATE TABLE B(id INTEGER PRIMARY KEY,label TEXT,Aid INTEGER);CREATE TABLE C(id INTEGER PRIMARY KEY,xx INTEGER NOT NULL,yy INTEGER,zz INTEGER);CREATE UNIQUE INDEX x2 ON C(yy);CREATE UNIQUE INDEX x4 ON C(yy,zz);INSERT INTO A(id) VALUES(1);INSERT INTO B(id) VALUES(2);INSERT INTO C(id,xx,yy,zz) VALUES(99,50,1,2);",
            "SELECT 1 FROM A,(SELECT id,xx,yy,zz FROM C) subq,B WHERE A.id='1' AND A.id=subq.yy AND B.id=subq.zz",false);
        yield return Case("whereL.test/400","CREATE TABLE x(a,b,c);CREATE TABLE y(a,b);INSERT INTO x VALUES(1,0,1);INSERT INTO y VALUES(1,2);",
            "SELECT x.a FROM x JOIN y ON x.c=y.a WHERE x.b=1 AND x.b=1",false);
        yield return Case("with1.test/1.0","CREATE TABLE t1(x INTEGER,y INTEGER);","WITH x(a) AS (SELECT * FROM t1) SELECT 10",false);
        yield return Case("with1.test/5.1","","WITH i(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM i) SELECT x FROM i LIMIT 10",false);
        yield return Case("with1.test/5.2","","WITH i(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM i ORDER BY 1) SELECT x FROM i LIMIT 10",false);
        yield return Case("with1.test/5.2.1",
            "CREATE TABLE edge(xfrom,xto,seq,PRIMARY KEY(xfrom,xto)) WITHOUT ROWID;INSERT INTO edge VALUES(0,1,10),(1,2,20),(0,3,30),(2,4,40),(3,4,40),(2,5,50),(3,6,60),(5,7,70),(3,7,70),(4,8,80),(7,8,80),(8,9,90);",
            "WITH RECURSIVE ancest(id,mtime) AS (VALUES(0,0) UNION SELECT edge.xto,edge.seq FROM edge,ancest WHERE edge.xfrom=ancest.id ORDER BY 2) SELECT * FROM ancest",false);
        yield return Case("window1.test/4.1",
            "CREATE TABLE t2(a,b,c);INSERT INTO t2 VALUES(0,0,0),(1,1,1),(2,0,2),(3,1,0),(4,0,1),(5,1,2),(6,0,0);",
            "SELECT a,sum(a) OVER (PARTITION BY b) FROM t2",false);
        string[] tuples=["1,2,3","1,0,3","1,2,NULL","NULL,NULL,NULL","1,NULL,1"];
        foreach(string tuple in tuples)
        foreach(string op in new[]{"=","!=","IS","IS NOT","<",">=","<="})
            yield return Case("rowvalue.test/1-2/"+tuple+"/"+op,"",$"SELECT ({tuple}) {op} (SELECT 1,2,3)",true);
    }
    private static TestCaseData Case(string id,string setup,string sql,bool ordered)=>new TestCaseData(setup,sql,ordered).SetName("Upstream_"+id);

    [TestCaseSource(nameof(Cases))]
    public void ImportedSqlMatchesPinnedEngine(string setup,string sql,bool ordered)
    {
        using var native=new NativeDatabase();using var db=Database.Open(":memory:",new(){QueryMemoryBytes=2048});
        if(setup.Length!=0){native.Execute(setup);db.Execute(setup);}
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,expected.Error);
        var actual=db.Query(sql);
        if(ordered)SqlEngineTests.AssertRows(expected.Rows,actual);
        else AssertMultiset(expected.Rows,actual);
    }
    internal static void AssertMultiset(NativeValue[][] expected,IReadOnlyList<SqlValue[]> actual)
    {
        static string Cell(SqlValue value)=>value.Type switch
        {
            StorageClass.Null=>"N",StorageClass.Integer=>"I"+value.Integer.ToString(System.Globalization.CultureInfo.InvariantCulture),
            StorageClass.Real=>"R"+value.Real.ToString("R",System.Globalization.CultureInfo.InvariantCulture),
            StorageClass.Text=>"T"+Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(value.GetText())),
            _=>"B"+Convert.ToHexString(value.Bytes)
        };
        static SqlValue Native(NativeValue value)=>value.StorageClass switch
        {1=>SqlValue.FromInteger(value.Integer),2=>SqlValue.FromReal(value.Real),3=>SqlValue.FromText(value.Text??System.Text.Encoding.UTF8.GetString(value.Utf8!)),4=>SqlValue.FromBlob(value.Blob!),_=>SqlValue.Null};
        Assert.That(actual.Select(row=>string.Join('|',row.Select(Cell))),Is.EquivalentTo(expected.Select(row=>string.Join('|',row.Select(v=>Cell(Native(v)))))));
    }
    [Test]
    public void UnorderedComparatorPreservesDuplicateCountsAndStorageClasses()
    {
        AssertMultiset([ [new(1,Integer:1)],[new(1,Integer:1)],[new(2,Real:1)] ],[[SqlValue.FromReal(1)],[SqlValue.FromInteger(1)],[SqlValue.FromInteger(1)]]);
        Assert.Throws<AssertionException>(()=>AssertMultiset([[new(1,Integer:1)],[new(1,Integer:1)]],[[SqlValue.FromInteger(1)]]));
    }
}
