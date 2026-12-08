using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16CursorSetTests
{
    [TestCase(512),TestCase(4096)]
    public void SortedProbesHandleExtremaSparseGapsRecyclingAndRollback(int pageSize)
    {
        using var pager=PagePager.CreateMemory(new(){PageSize=pageSize,CachePages=1});var tree=new BtreeDatabase(pager);uint root=tree.CreateTable();
        long[] ids=[long.MinValue,-100,-3,0,7,21,99,long.MaxValue];
        foreach(long id in ids)tree.UpsertTable(root,id,RecordCodec.Encode([SqlValue.FromInteger(id),SqlValue.FromBlob(new byte[1200])]));
        var cursor=tree.CreateTableSetCursor(root,[long.MinValue,-101,-100,-2,0,1,21,100,long.MaxValue]);var seen=new List<long>();
        while(cursor.Next()){var record=cursor.CurrentRecord(out long id);Assert.That(RecordCodec.Decode(record)[0].Integer,Is.EqualTo(id));seen.Add(id);}
        Assert.That(seen,Is.EqualTo(new[]{long.MinValue,-100,0,21,long.MaxValue}));
        cursor=tree.CreateTableSetCursor(root,ids);Assert.That(cursor.Next(),Is.True);pager.Savepoint("s");
        tree.DeleteTable(root,-100);tree.UpsertTable(root,5,RecordCodec.Encode([SqlValue.FromInteger(5)]));
        Assert.That(cursor.Next(),Is.True);cursor.CurrentRecord(out long next);Assert.That(next,Is.EqualTo(-3));
        pager.RollbackTo("s");Assert.That(cursor.Next(),Is.True);cursor.CurrentRecord(out next);Assert.That(next,Is.Zero);
        Assert.Throws<ArgumentException>(()=>tree.CreateTableSetCursor(root,[3,3]));
        Assert.Throws<ArgumentOutOfRangeException>(()=>tree.CreateTableSetCursor(root,new long[65]));
        Assert.Throws<OperationCanceledException>(()=>cursor.Next(()=>throw new OperationCanceledException()));
    }
    [Test]
    public void LiteralSetsKeepOrderLimitFallbackAndOwnedPayloads()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,p);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<1000) INSERT INTO t SELECT i,zeroblob(300) FROM c";
        db.Execute(setup);native.Execute(setup);
        foreach(string members in new[]{"1,3,7,17,41,97,123,177,503,733,997","997,3,1,3,NULL,'7',9.5","-9223372036854775808,0,1,9223372036854775807"})
        foreach(string suffix in new[]{"ORDER BY id","ORDER BY id DESC LIMIT 3 OFFSET 1","ORDER BY id LIMIT 3"})
        {
            string sql=$"SELECT id,p FROM t WHERE id IN({members}) {suffix}";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
        using var s=db.Prepare("SELECT id,p FROM t WHERE id IN(1,3,7,17,41) ORDER BY id").Statement!;
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));var retained=s.CopyValue(1);s.Reset();db.Execute("DELETE FROM t WHERE id=3");
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.GetInt64(0),Is.EqualTo(7));s.Reset();
        Assert.That(retained.ByteLength,Is.EqualTo(300));
    }
}
