using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M16AggregateShortcutTests
{
    private sealed class ReplacementAggregate:AggregateFunction
    {public override void Step(FunctionContext context,ReadOnlySpan<SqlValue> arguments){}public override void Finish(FunctionContext context)=>context.SetResult(777L);}
    [Test]
    public void CustomAggregateAndCollationRegistrationsInvalidateShortcuts()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,a);INSERT INTO t VALUES(1,3),(2,5)");
        using var count=db.Prepare("SELECT count(*) FROM t").Statement!;count.Step();count.Reset();
        using(var replacement=db.RegisterAggregate("count",0,static()=>new ReplacementAggregate()))
        {Assert.That(count.Step(),Is.EqualTo(ResultCode.Row));Assert.That(count.GetInt64(0),Is.EqualTo(777));count.Reset();}
        Assert.That(count.Step(),Is.EqualTo(ResultCode.Row));Assert.That(count.GetInt64(0),Is.EqualTo(2));count.Reset();
        using(var replacement=db.RegisterAggregate("max",1,static()=>new ReplacementAggregate()))Assert.That(db.Query("SELECT max(a) FROM t")[0][0].Integer,Is.EqualTo(777));
        using var reverse=db.RegisterCollation("rev",(a,b)=>-a.SequenceCompareTo(b));
        db.Execute("CREATE TABLE c(a TEXT COLLATE rev);CREATE INDEX ca ON c(a);INSERT INTO c VALUES('a'),('z'),('m'),(NULL)");
        Assert.That(db.Query("SELECT min(a) FROM c")[0][0].GetText(),Is.EqualTo("z"));Assert.That(db.Query("SELECT max(a) FROM c")[0][0].GetText(),Is.EqualTo("a"));
    }
    [TestCase(512),TestCase(4096)]
    public void CountsIncludeInteriorIndexEntriesAndIgnoreOverflowPages(int pageSize)
    {
        using var pager=PagePager.CreateMemory(new(){PageSize=pageSize,CachePages=1});var tree=new BtreeDatabase(pager);
        uint t=tree.CreateTable(),ix=tree.CreateIndex();int visits=0;
        Assert.That(tree.CountEntries(t,()=>visits++),Is.Zero);
        for(int i=0;i<600;i++)
        {byte[] record=RecordCodec.Encode([SqlValue.FromInteger(i),SqlValue.FromBlob(new byte[1400])]);tree.UpsertTable(t,i,record);tree.InsertIndex(ix,record);}
        pager.Savepoint("s");
        Assert.That(tree.CountEntries(t,()=>visits++),Is.EqualTo(600));Assert.That(tree.CountEntries(ix,()=>visits++),Is.EqualTo(600));
        for(int i=0;i<90;i++)tree.DeleteTable(t,i);
        Assert.That(tree.CountEntries(t,static()=>{}),Is.EqualTo(510));pager.RollbackTo("s");
        Assert.That(tree.CountEntries(t,static()=>{}),Is.EqualTo(600));
        Assert.Throws<OperationCanceledException>(()=>tree.CountEntries(ix,()=>throw new OperationCanceledException()));
        byte[] root;using(var page=pager.ReadPage(t))root=page.Span.ToArray();
        Assert.That(root[0],Is.EqualTo(5));BinaryPrimitives.WriteUInt32BigEndian(root.AsSpan(8),t);pager.WritePage(t,root);
        Assert.That(Assert.Throws<EngineException>(()=>tree.CountEntries(t,static()=>{}))!.Code,Is.EqualTo(ResultCode.Corrupt));
        pager.RollbackTo("s");Assert.That(tree.CountEntries(t,static()=>{}),Is.EqualTo(600));
    }
    [TestCase("ASC"),TestCase("DESC")]
    public void ExtremaPreserveNullStorageClassesRangesResidualsAndRebind(string direction)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){CachePages=1}});using var native=new NativeDatabase();
        string setup=$"CREATE TABLE t(id INTEGER PRIMARY KEY,a,v,p);CREATE INDEX av ON t(a,v {direction});CREATE INDEX vv ON t(v {direction});"+
            "INSERT INTO t VALUES(1,1,NULL,7),(2,1,-2,0),(3,1,1.5,1),(4,1,'a',2),(5,1,x'00',3),(6,2,NULL,4),(7,2,NULL,5);"+
            "CREATE TABLE w(a INT,b TEXT COLLATE NOCASE,PRIMARY KEY(a,b DESC)) WITHOUT ROWID;INSERT INTO w VALUES(1,'Z'),(1,'a'),(2,'b');";
        db.Execute(setup);native.Execute(setup);
        foreach(string sql in new[]{"SELECT count(*) FROM t","SELECT count(*) FROM w","SELECT count(v) FROM t", "SELECT count(*) FROM t WHERE a=1",
            "SELECT min(v) FROM t","SELECT max(v) FROM t","SELECT min(v) FROM t WHERE a=1","SELECT max(v) FROM t WHERE a=1 AND p<2",
            "SELECT min(v) FROM t WHERE a=2","SELECT max(v) FROM t WHERE a=2","SELECT min(v) FROM t WHERE a=99",
            "SELECT min(b) FROM w WHERE a=1","SELECT max(b) FROM w WHERE a=1","SELECT min(v),max(v) FROM t",
            "SELECT id,max(v) FROM t","SELECT max(v) FILTER(WHERE p<2) FROM t","SELECT max(id) FROM t WHERE id<4.5",
            "SELECT min(id) FROM t WHERE id>2.5","SELECT id FROM t WHERE id>2 AND id<6.5 ORDER BY id DESC",
            "SELECT (SELECT min(v) FROM t WHERE a=1)","SELECT min(v COLLATE NOCASE) FROM t","SELECT max(v COLLATE RTRIM) FROM t"})
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        const string query="SELECT max(v) FROM t WHERE a=?1";using var s=db.Prepare(query).Statement!;
        foreach(long a in new[]{1L,2L,99L,1L}){s.Bind(1,a);Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));SqlEngineTests.AssertRows(native.Query(query,NativeValue.From(a)).Rows,new[]{new[]{s.CopyValue(0)}});s.Reset();}
        db.Execute("BEGIN;SAVEPOINT s;DELETE FROM t;INSERT INTO t VALUES(9,1,99,0)");native.Execute("BEGIN;SAVEPOINT s;DELETE FROM t;INSERT INTO t VALUES(9,1,99,0)");
        SqlEngineTests.AssertRows(native.Query("SELECT max(v) FROM t").Rows,db.Query("SELECT max(v) FROM t"));
        db.Execute("ROLLBACK TO s;RELEASE s;COMMIT;DROP INDEX vv;ANALYZE");native.Execute("ROLLBACK TO s;RELEASE s;COMMIT;DROP INDEX vv;ANALYZE");
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));SqlEngineTests.AssertRows(native.Query(query,NativeValue.From(1L)).Rows,new[]{new[]{s.CopyValue(0)}});
    }
    [Test]
    public void ReverseTableDispatchPreservesBoundsOwnedRowsAndEarlyReset()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB);INSERT INTO t VALUES(-2,x'01'),(0,x'02'),(2,x'03'),(5,x'04'),(9,x'05');";
        db.Execute(setup);native.Execute(setup);
        foreach(string bounds in new[]{"id>0 AND id<5.5","id>=-2.5 AND id<=2.5","id<'5'","id<'0'","id<NULL","id<x'00'","id>'x'","id<9223372036854775807","id<-9223372036854775808"})
        {
            string sql="SELECT id,v FROM t WHERE "+bounds+" ORDER BY id DESC LIMIT 3 OFFSET 1";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            sql="SELECT max(id) FROM t WHERE "+bounds;
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
        using var s=db.Prepare("SELECT id,v FROM t WHERE id<?1 ORDER BY id DESC").Statement!;
        s.Bind(1,6);Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));var retained=s.CopyValue(1);s.Reset();
        s.Bind(1,3);var rows=new List<SqlValue[]>();while(s.Step()==ResultCode.Row)rows.Add([s.CopyValue(0),s.CopyValue(1)]);
        SqlEngineTests.AssertRows(native.Query("SELECT id,v FROM t WHERE id<3 ORDER BY id DESC").Rows,rows);
        Assert.That(retained.Bytes.ToArray(),Is.EqualTo(new byte[]{4}));
    }
    [Test]
    public void QueryDispatchKeepsLimitEvaluationInsideExecutionAndInterruptsReverseReads()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,a,b);CREATE INDEX ta ON t(a);INSERT INTO t VALUES(1,1,3),(2,1,2),(3,2,1)");
        int calls=0;using var limit=db.RegisterScalar("row_limit",0,(context,arguments)=>{calls++;context.SetResult(1L);});
        foreach(string sql in new[]{"SELECT count(*) FROM t LIMIT row_limit()","SELECT a,b FROM t INDEXED BY ta ORDER BY a,b LIMIT row_limit()","SELECT id FROM t ORDER BY id DESC LIMIT row_limit()"})
        {
            calls=0;using var s=db.Prepare(sql).Statement!;Assert.That(calls,Is.Zero);
            Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(calls,Is.EqualTo(1));s.Reset();
            Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(calls,Is.EqualTo(2));
        }
        using var reverse=db.Prepare("SELECT id FROM t WHERE id<3.5 ORDER BY id DESC").Statement!;
        db.SetProgressHandler(1,()=>true);Assert.That(reverse.Step(),Is.EqualTo(ResultCode.Interrupt));
        db.SetProgressHandler(0,null);reverse.Reset();Assert.That(reverse.Step(),Is.EqualTo(ResultCode.Row));Assert.That(reverse.GetInt64(0),Is.EqualTo(3));
    }
    [Test]
    public void ShortcutsDoBoundedWorkAndFallbackForOverriddenFunctions()
    {
        using var db=Database.Open(":memory:");db.Execute(BenchmarkFixtures.M16Fixtures.Setup(1000));
        foreach(string sql in new[]{"SELECT count(*) FROM t","SELECT count(*) FROM w","SELECT max(b) FROM t","SELECT min(b) FROM t","SELECT max(id) FROM t"})
        {
            using var s=db.Prepare(sql).Statement!;Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.Step(),Is.EqualTo(ResultCode.Done));
            Assert.That(s.GetStatus(StatementStatus.FullScanSteps),Is.LessThanOrEqualTo(1),sql);
        }
        using var replacement=db.RegisterScalar("max",1,(context,args)=>context.SetResult(777L));
        Assert.That(db.Query("SELECT max(b) FROM t LIMIT 1")[0][0].Integer,Is.EqualTo(777));
    }
}
