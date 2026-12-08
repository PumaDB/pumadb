using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M17QueryExecutionTests
{
    [TestCase(false),TestCase(true)]
    public void BoundJoinProjectionKeepsLimitsNullExtensionAndVirtualOmissions(bool reverse)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,j);INSERT INTO t VALUES"+
            "(1,2,NULL,'{\"a\":1,\"b\":2}'),(2,2,'é','{\"a\":3}'),(3,99,4,'{\"b\":5}'),(4,NULL,x'00','[6,7]');"+
            "PRAGMA reverse_unordered_selects="+(reverse?"ON":"OFF");
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{
            "SELECT a.id,b.v,b.rowid FROM t a LEFT JOIN t b ON b.id=a.k WHERE a.id>1 LIMIT 2 OFFSET 1",
            "SELECT a.id,b.id FROM t a CROSS JOIN t b WHERE b.id=a.k AND a.id IS NOT NULL LIMIT 3 OFFSET 1",
            "SELECT a.id,e.value FROM t a,json_each(a.j) e WHERE e.key='a' LIMIT 3 OFFSET 1",
            "SELECT a.id,b.id FROM t a LEFT JOIN t b ON b.id=a.k WHERE b.id IS NULL",
            "SELECT a.id,b.id FROM t a CROSS JOIN t b LIMIT 0",
            "SELECT a.id,b.id FROM t a CROSS JOIN t b LIMIT -1 OFFSET 14"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }

    [TestCase("UTF-8"),TestCase("UTF-16le"),TestCase("UTF-16be")]
    public void ScalarCoveringRangesKeepNullMixedAffinityAndDescendingBounds(string encoding)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(id INTEGER PRIMARY KEY,k,v REAL);"+
            "INSERT INTO t VALUES(1,NULL,1),(2,1,2),(3,1,3),(4,2,4),(5,'2',5),(6,x'32',6),(7,'é',7),(8,'😀',8);";
        db.Execute(setup);native.Execute(setup);
        foreach(string direction in new[]{"ASC","DESC"})
        {
            string index=$"CREATE INDEX ti ON t(k COLLATE NOCASE {direction},v DESC)";db.Execute(index);native.Execute(index);
            foreach(string where in new[]{"k IS NULL","k=1 AND v>2","k>=1 AND k<='é'","k COLLATE NOCASE='É'","k>1","k IS NULL OR k=1"})
            foreach(string order in new[]{"id","k COLLATE NOCASE DESC,v DESC,id","k COLLATE NOCASE,v DESC,id"})
            {
                string sql=$"SELECT id,k,v FROM t INDEXED BY ti WHERE {where} ORDER BY {order}";
                SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
            db.Execute("DROP INDEX ti");native.Execute("DROP INDEX ti");
        }
    }
    [Test]
    public void RootResultRegistersKeepCopiedValuesAndIndependentActiveFrames()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v);CREATE INDEX ti ON t(k);"+
            "INSERT INTO t VALUES(1,1,'first'),(2,1,'second'),(3,2,'third');";
        db.Execute(setup);native.Execute(setup);
        const string sql="SELECT a.id,b.v FROM t a LEFT JOIN t b ON b.id=a.k";
        using var first=db.Prepare(sql).Statement!;using var second=db.Prepare(sql).Statement!;
        List<SqlValue[]> actual=[];
        while(first.Step()==ResultCode.Row)
        {
            actual.Add([first.CopyValue(0),first.CopyValue(1)]);
            first.GetText(0,TextEncoding.Utf16LittleEndian); // Mutates only this VM's current SQL cell.
            Assert.That(second.Step(),Is.EqualTo(ResultCode.Row));second.Reset();
        }
        first.Reset();db.Execute("UPDATE t SET v='changed'");
        SqlEngineTests.AssertRows(native.Query(sql).Rows,actual);
        Assert.That(first.Step(),Is.EqualTo(ResultCode.Row));Assert.That(first.GetText(1),Is.EqualTo("changed"));
    }
    [TestCase(TextEncoding.Utf8),TestCase(TextEncoding.Utf16LittleEndian),TestCase(TextEncoding.Utf16BigEndian)]
    public void NumericIndexRegistersValidateWidthsAndMixedFallbacks(TextEncoding encoding)
    {
        SqlValue[] cases=[SqlValue.Null,SqlValue.FromInteger(0),SqlValue.FromInteger(1),SqlValue.FromInteger(-128),
            SqlValue.FromInteger(32767),SqlValue.FromInteger(-8388608),SqlValue.FromInteger(int.MaxValue),
            SqlValue.FromInteger(-140737488355328),SqlValue.FromInteger(long.MaxValue),SqlValue.FromReal(-1.25),
            SqlValue.FromText("é😀"),SqlValue.FromBlob([0,255])];
        foreach(var value in cases)foreach(int width in new[]{2,3,4,5})
        {
            SqlValue[] row=Enumerable.Repeat(value,width).ToArray(),actual=new SqlValue[width];
            byte[] record=RecordCodec.Encode(row,encoding);
            Assert.That(RecordCodec.DecodeIndexInto(record,actual,encoding),Is.EqualTo(width));
            var expected=RecordCodec.Decode(record,encoding);
            for(int i=0;i<width;i++){Assert.That(actual[i].Type,Is.EqualTo(expected[i].Type));Assert.That(SqlValue.Compare(actual[i],expected[i],BuiltinCollation.Binary,encoding),Is.Zero);}
            foreach(byte[] damaged in new[]{record[..^1],record.Concat(new byte[]{0}).ToArray()})
                Assert.That(Assert.Throws<EngineException>(()=>RecordCodec.DecodeIndexInto(damaged,actual,encoding))!.Code,Is.EqualTo(ResultCode.Corrupt));
        }
        foreach(byte[] reserved in new[]{new byte[]{3,10,8},new byte[]{4,8,11,8}})
            Assert.That(Assert.Throws<EngineException>(()=>RecordCodec.DecodeIndexInto(reserved,new SqlValue[reserved.Length-1],encoding))!.Code,Is.EqualTo(ResultCode.Corrupt));
    }
    [TestCase(1024),TestCase(1048576)]
    public void OrUnionsKeepSignedRowidDuplicatesAndSpill(int budget)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v);CREATE INDEX ti ON t(k);"+
            "WITH RECURSIVE c(i) AS(VALUES(-100) UNION ALL SELECT i+1 FROM c WHERE i<300) INSERT INTO t SELECT i,i%7,printf('%05d',i) FROM c;"+
            "INSERT INTO t VALUES(-9223372036854775808,NULL,'low'),(9223372036854775807,7,'high');";
        db.Execute(setup);native.Execute(setup);
        foreach(string predicate in new[]{"k IN (1,3,1,NULL) OR id BETWEEN -80 AND 20",
            "id IN (-9223372036854775808,9223372036854775807,1,1) OR k IS NULL OR k=7",
            "k=1 OR k='1' OR id=1","id<0 OR id>0 OR k IS NULL"})
        foreach(string tail in new[]{"ORDER BY id","ORDER BY v COLLATE NOCASE,id LIMIT 17 OFFSET 5"})
        {
            string sql=$"SELECT id,v,k FROM t WHERE {predicate} {tail}";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
    }

    [TestCase("UTF-8"),TestCase("UTF-16le"),TestCase("UTF-16be")]
    public void ColumnProjectionKeepsMixedValuesRowidAndSortTies(string encoding)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"PRAGMA encoding='{encoding}';CREATE TABLE t(a,b,c);INSERT INTO t VALUES(NULL,1,'é'),(1,2,'😀'),(1.0,3,'a'),('1',4,'A'),(x'31',5,'z'),(-1,6,'b');";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT rowid,c,b,a,c FROM t ORDER BY a,c COLLATE NOCASE LIMIT 4 OFFSET 1",
            "SELECT c,rowid FROM t ORDER BY c COLLATE BINARY DESC NULLS FIRST LIMIT 5",
            "SELECT a,b FROM t WHERE rowid<5 UNION ALL SELECT a,b FROM t WHERE rowid>2"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
    }
}
