using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Platform;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class RandomizedQueryTests
{
    [TestCase(31,1024,false)] [TestCase(31,2097152,true)]
    [TestCase(9281,1024,true)] [TestCase(9281,2097152,false)]
    [TestCase(73219,1024,false)] [TestCase(73219,2097152,true)]
    public void SkewNullsMixedAffinitiesAndCollationsMatchNative(int seed,int memory,bool analyze)
    {
        var random=new Random(seed);var vfs=new MemoryVfs();using var db=Database.Open(":memory:",new(){Vfs=vfs,QueryMemoryBytes=memory});using var native=new NativeDatabase();
        string Key()=>random.Next(8)==0?"NULL":random.Next(4)==0?random.Next(12).ToString():"1";
        string Value()=>random.Next(7)==0?"NULL":random.Next(3)==0?"'"+random.Next(11)+"'":(random.Next(40)/4.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        string setup="CREATE TABLE a(id INTEGER PRIMARY KEY,k INTEGER,s TEXT COLLATE NOCASE,v);CREATE TABLE b(id INTEGER PRIMARY KEY,k TEXT,s TEXT COLLATE RTRIM);"+
            "INSERT INTO a VALUES"+string.Join(',',Enumerable.Range(1,63).Select(i=>$"({i},{Key()},'{(i%2==0?"A":"a")}{i%5}',{Value()})"))+";"+
            "INSERT INTO b VALUES"+string.Join(',',Enumerable.Range(1,17).Select(i=>$"({i},{Key()},'b{i%4}{(i%3==0?" ":"")}')"))+";"+
            "CREATE INDEX ak ON a(k,v);CREATE INDEX av ON a(v);CREATE INDEX ax ON a(v%3);CREATE INDEX ap ON a(v) WHERE k>2;CREATE INDEX bk ON b(k);"+(analyze?"ANALYZE;":"");
        db.Execute(setup);native.Execute(setup);
        // Normalize collated duplicate spellings in result-producing DISTINCT
        // and UNION cases; SQL does not promise which equal spelling survives.
        string[] queries=
        [
            "SELECT id,k,v FROM a WHERE k IN (1,3,7,NULL) AND v>=2",
            "SELECT id,k,v FROM a WHERE v<3 AND (k=1 OR id>59)",
            "SELECT id,k,v FROM a WHERE v%3=1 OR k>2 AND v<5",
            "SELECT k,count(*),sum(CAST(v AS REAL)),avg(CAST(v AS REAL)),count(DISTINCT s) FROM a GROUP BY k",
            "SELECT k,group_concat(DISTINCT lower(s) ORDER BY lower(s)),group_concat(id ORDER BY v,id) FILTER (WHERE id%4=0) FROM a GROUP BY k",
            "SELECT a.id,b.id FROM a JOIN b ON a.k=b.k WHERE a.id%3=0",
            "SELECT a.id,b.id FROM a LEFT JOIN b ON a.k=b.k AND b.id>8 WHERE a.id<20 OR b.id IS NULL",
            "SELECT a.id,b.id FROM a RIGHT JOIN b ON a.k=b.k AND a.id<12",
            "SELECT a.id,b.id FROM a FULL JOIN b ON a.k=b.k AND a.id<12 WHERE a.id IS NULL OR b.id<4",
            "SELECT k,a.id,b.id FROM a FULL JOIN b USING(k)",
            "SELECT DISTINCT a.k,b.s FROM a JOIN b ON a.k=b.k",
            "SELECT a.k,count(*),sum(b.id) FROM a JOIN b ON a.k=b.k GROUP BY a.k",
            "SELECT id,k IN (SELECT k FROM b),k NOT IN (SELECT k FROM b),EXISTS(SELECT 1 FROM b WHERE b.k=a.k) FROM a",
            "SELECT id,(SELECT count(*) FROM b WHERE b.k=a.k),(SELECT s FROM b WHERE b.k=a.k ORDER BY id DESC LIMIT 1) FROM a",
            "SELECT id,(k,s) IN (SELECT k,s FROM a WHERE id<20) FROM a",
            "SELECT lower(s) COLLATE NOCASE FROM a UNION SELECT lower(s) COLLATE NOCASE FROM b",
            "SELECT k FROM a INTERSECT SELECT k FROM b",
            "SELECT k FROM a EXCEPT SELECT k FROM b",
            "SELECT k FROM a WHERE id<12 UNION ALL SELECT k FROM b",
            "SELECT k FROM a UNION SELECT k FROM b ORDER BY 1 DESC LIMIT 8 OFFSET 1",
            "WITH x AS MATERIALIZED (SELECT k,sum(CAST(v AS REAL)) AS v FROM a GROUP BY k) SELECT l.k,l.v,r.v FROM x l JOIN x r ON l.k IS r.k",
            "SELECT * FROM (SELECT DISTINCT k,lower(s) COLLATE NOCASE AS s FROM a) WHERE k>=1",
            "SELECT id,row_number() OVER (PARTITION BY k ORDER BY v,id),rank() OVER (PARTITION BY k ORDER BY v) FROM a",
            "SELECT id,sum(CAST(v AS REAL)) OVER (ORDER BY id ROWS BETWEEN 2 PRECEDING AND 1 FOLLOWING EXCLUDE CURRENT ROW) FROM a",
            "SELECT id,count(*) OVER (ORDER BY s GROUPS BETWEEN 1 PRECEDING AND 1 FOLLOWING EXCLUDE GROUP) FROM a",
            "SELECT k,count(*),sum(count(*)) OVER (ORDER BY k) FROM a GROUP BY k"
        ];
        foreach(string sql in queries)
        {
            var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql+": "+expected.Error);
            var actual=db.Query(sql).Select(r=>r.Select(Convert).ToArray()).ToArray();
            // No ORDER BY means a multiset, never a sequence or a set: keep
            // duplicate multiplicity and exact storage classes in this oracle.
            bool same=expected.EquivalentTo(expected with {Rows=actual},ordered:sql.EndsWith("OFFSET 1",StringComparison.Ordinal));
            if(!same){TestContext.WriteLine("native: "+string.Join(" | ",expected.Rows.Select(r=>string.Join(",",r.Select(c=>c.Text??c.Integer.ToString())))));TestContext.WriteLine("managed: "+string.Join(" | ",actual.Select(r=>string.Join(",",r.Select(c=>c.Text??c.Integer.ToString())))));}
            Assert.That(same,Is.True,$"seed={seed}, memory={memory}: {sql}");
        }
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(),Is.EqualTo("ok"));
        foreach(string path in vfs.Operations.Where(o=>o.Kind==VfsOperationKind.Open).Select(o=>o.Path).Distinct())Assert.That(vfs.Exists(path),Is.False,path);
    }
    private static NativeValue Convert(SqlValue value)=>value.Type switch
    {StorageClass.Integer=>NativeValue.From(value.Integer),StorageClass.Real=>NativeValue.From(value.Real),StorageClass.Text=>NativeValue.FromUtf8(value.Reencode(TextEncoding.Utf8).Bytes.ToArray()),StorageClass.Blob=>NativeValue.From(value.Bytes.ToArray()),_=>NativeValue.Null};

    [TestCase("SELECT a FROM t HAVING a>0")]
    [TestCase("SELECT a FROM t HAVING count(*)>0")]
    [TestCase("SELECT a FROM t ORDER BY count(*)")]
    [TestCase("SELECT row_number() OVER () FROM t HAVING a>0")]
    public void AggregateScopeErrorsAreRejectedAtPrepare(string sql)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();db.Execute("CREATE TABLE t(a)");native.Execute("CREATE TABLE t(a)");
        var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Not.Zero);var result=db.Prepare(sql);using var statement=result.Statement;
        Assert.That((int)result.Code&255,Is.EqualTo(expected.ResultCode),sql);
    }
}
