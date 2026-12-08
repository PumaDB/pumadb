using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16PackedRtreeTests
{
    [TestCase(2,1024,0),TestCase(3,4096,1),TestCase(5,2097152,-2048)]
    public void PackedOwnersSurviveEvictionOtherWritesRollbackAndEarlyDisposal(int dimensions,long budget,int cache)
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=budget,Storage=new(){PageSize=512,CachePages=1}});
        using var native=new NativeDatabase();
        string coords=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"x{d},y{d}"));
        string values=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"i%{31+d},i%{31+d}+0.1"));
        string setup=$"CREATE VIRTUAL TABLE r USING rtree(id,{coords},+label);CREATE TABLE unrelated(v);INSERT INTO unrelated VALUES(1);"+
            $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<800) INSERT INTO r SELECT i,{values},'row'||i FROM c";
        db.Execute(setup);native.Execute(setup);db.Execute("PRAGMA cache_size="+cache);
        foreach(string predicate in new[]{"1","x0>9999","x0>=3 AND y0<7","id=799","id<0","x0<9223372036854775807","x0>-9223372036854775808","x0<x'31'","x0<'x'"})
        {
            string sql="SELECT * FROM r WHERE "+predicate+" ORDER BY id";
            for(int i=0;i<2;i++)SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
        using(var reader=db.Prepare("SELECT id,label FROM r WHERE x0>=0").Statement!)
        {
            Assert.That(reader.Step(),Is.EqualTo(ResultCode.Row));var value=reader.CopyValue(1);
            db.Execute("UPDATE unrelated SET v=v+1");Assert.That(reader.Step(),Is.EqualTo(ResultCode.Row));reader.Reset();
            Assert.That(value.GetText(),Does.StartWith("row"));
        }
        db.Execute("BEGIN;SAVEPOINT s;DELETE FROM r WHERE id<700;ROLLBACK TO s;RELEASE s;COMMIT");
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM r ORDER BY id").Rows,db.Query("SELECT * FROM r ORDER BY id"));
        foreach(string change in new[]{"UPDATE r SET label='same bounds' WHERE id=799", "UPDATE r SET x0=100,y0=101 WHERE id=800", "DELETE FROM r WHERE id=1"})
        {
            db.Execute(change);native.Execute(change);
            // A write retains decoded and encoded ownership. The next bounds
            // read must use the latest snapshot, including identical bounds.
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM r WHERE x0>=0 ORDER BY id").Rows,
                db.Query("SELECT * FROM r WHERE x0>=0 ORDER BY id"));
        }
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
    }
    [Test]
    public void UnselectedCoordinatesAndCyclicChildrenAreStillValidated()
    {
        using var db=Database.Open(":memory:",new(){QueryMemoryBytes=1024});
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,x0,x1,y0,y1);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<100) INSERT INTO r SELECT i,i,i+1,0,1 FROM c");
        byte[] original=db.Query("SELECT data FROM r_node WHERE nodeno=1")[0][0].Bytes.ToArray();
        byte[] invalid=(byte[])original.Clone();BinaryPrimitives.WriteInt32BigEndian(invalid.AsSpan(20),BitConverter.SingleToInt32Bits(float.NaN));
        db.Query("UPDATE r_node SET data=?1 WHERE nodeno=1",SqlValue.FromBlob(invalid));
        Assert.That(Assert.Throws<EngineException>(()=>db.Query("SELECT id FROM r WHERE x0>9999"))!.Code,Is.EqualTo(ResultCode.CorruptVtab));
        invalid=(byte[])original.Clone();BinaryPrimitives.WriteInt64BigEndian(invalid.AsSpan(4),1);
        db.Query("UPDATE r_node SET data=?1 WHERE nodeno=1",SqlValue.FromBlob(invalid));
        Assert.That(Assert.Throws<EngineException>(()=>db.Query("SELECT id FROM r"))!.Code,Is.EqualTo(ResultCode.CorruptVtab));
        db.Query("UPDATE r_node SET data=?1 WHERE nodeno=1",SqlValue.FromBlob(original));
        Assert.That(db.Query("SELECT count(*) FROM r")[0][0].Integer,Is.EqualTo(100));
    }
}
