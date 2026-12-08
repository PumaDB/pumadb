using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class ReverseIndexQueryTests
{
    [TestCase(false,false)] [TestCase(false,true)] [TestCase(true,false)] [TestCase(true,true)]
    public void ReverseRangeSeeksVisitInteriorKeysAndHonorLimits(bool withoutRowid,bool descending)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=2}});using var native=new NativeDatabase();
        string direction=descending?" DESC":"";
        string setup=withoutRowid?"CREATE TABLE t(a,b,c,PRIMARY KEY(a,b"+direction+")) WITHOUT ROWID":"CREATE TABLE t(a,b,c);CREATE INDEX ix ON t(a,b"+direction+")";
        db.Execute(setup+";BEGIN");native.Execute(setup+";BEGIN");
        for(int i=0;i<900;i++)
        {
            string sql=$"INSERT INTO t VALUES({i%3},{i/3-150},'payload {i}')";db.Execute(sql);native.Execute(sql);
        }
        db.Execute("COMMIT");native.Execute("COMMIT");
        string order=descending?"ASC":"DESC";
        foreach(int group in new[]{-1,0,1,2,3})foreach(string bound in new[]{""," AND b<-149"," AND b<=-149"," AND b<0"," AND b<=0"," AND b>=0"," AND b>0"," AND b>=149"," AND b>149"," AND b>-97 AND b<107"})
        {
            string sql=$"SELECT a,b,c FROM t WHERE a={group}{bound} ORDER BY b {order} LIMIT 17 OFFSET 3";
            var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));
        }
        // Also exhaust the whole backwards traversal, including each interior
        // separator and transitions between distant leaves under cache eviction.
        string full="SELECT a,b,c FROM t"+(withoutRowid?"":" INDEXED BY ix")+" ORDER BY a DESC,b "+(descending?"ASC":"DESC");
        BuiltinFunctionTests.AssertRows(native.Query(full).Rows,db.Query(full));
        using var statement=db.Prepare($"SELECT c FROM t WHERE a=1 AND b<=77 ORDER BY b {order} LIMIT 1").Statement!;
        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero);
        Assert.That(db.Query("EXPLAIN QUERY PLAN "+full).Any(r=>r[^1].GetText().Contains("TEMP B-TREE",StringComparison.Ordinal)),Is.False);
    }
    [Test]
    public void ReverseCollationsDuplicatesNullsAndNestedUsesMatchNative()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,a,b TEXT COLLATE nocase);CREATE INDEX ix ON t(a,b);INSERT INTO t VALUES(1,1,NULL),(2,1,'Alpha'),(3,1,'ALPHA'),(4,1,'beta'),(5,2,'Beta'),(6,2,NULL),(7,NULL,'gamma')";
        db.Execute(setup);native.Execute(setup);
        string[] queries=["SELECT id,b FROM t WHERE a=1 ORDER BY b DESC,id DESC", "SELECT id,b FROM t WHERE a=1 AND b<'beta' ORDER BY b DESC,id DESC", "SELECT id,b FROM t WHERE a=1 AND b<='Alpha' ORDER BY b DESC,id DESC", "SELECT id,b FROM t WHERE a IS NULL ORDER BY b DESC,id DESC", "SELECT id,b FROM t WHERE a IN(1,2) ORDER BY b DESC,id DESC", "SELECT id,b FROM t WHERE a=1 ORDER BY b DESC NULLS FIRST,id DESC", "SELECT id,b FROM t WHERE a=1 ORDER BY b COLLATE binary DESC,id DESC", "SELECT id,b FROM t ORDER BY a DESC,b DESC,id DESC", "SELECT id,(SELECT id FROM t AS s WHERE s.a=t.a ORDER BY b DESC,id DESC LIMIT 1) FROM t ORDER BY id", "SELECT id,rank() OVER(ORDER BY b DESC) FROM t WHERE a=1 ORDER BY id"];
        foreach(string sql in queries){var expected=native.Query(sql);Assert.That(expected.ResultCode,Is.Zero,sql);BuiltinFunctionTests.AssertRows(expected.Rows,db.Query(sql));}
    }
    [TestCase("CREATE TABLE 'f'(v TEXT DEFAULT 'f')")]
    [TestCase("CREATE TABLE IF NOT EXISTS main.'f'(v TEXT DEFAULT 'f')")]
    public void NativeQuotedTableDeclarationRenamesWithoutChangingLiteralDefaults(string create)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();string sql=create+";INSERT INTO f DEFAULT VALUES;ALTER TABLE f RENAME TO g;INSERT INTO g DEFAULT VALUES";
        db.Execute(sql);native.Execute(sql);BuiltinFunctionTests.AssertRows(native.Query("SELECT * FROM g").Rows,db.Query("SELECT * FROM g"));
        Assert.That(db.Query("PRAGMA integrity_check").Single()[0].GetText(),Is.EqualTo("ok"));
    }
}
