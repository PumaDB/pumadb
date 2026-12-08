using System.Collections;
using System.Buffers.Binary;
using System.Reflection;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public sealed class M17RtreeMutationTests
{
    [TestCase("rtree")][TestCase("rtree_i32")]
    public void PublicationAfterDirectNodeEditsPreservesUnchangedPrefixesAndRemovedTails(string module)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup=$"CREATE VIRTUAL TABLE r USING {module}(id,lo,hi);"+
            "INSERT INTO r VALUES(1,0,1),(2,10,11),(3,20,21);UPDATE r SET hi=hi+1 WHERE id=3";
        db.Execute(setup);native.Execute(setup);
        var bytes=db.Query("SELECT data FROM r_node WHERE nodeno=1")[0][0].Bytes.ToArray();
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(12),module=="rtree_i32"?100:BitConverter.SingleToInt32Bits(100));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16),module=="rtree_i32"?101:BitConverter.SingleToInt32Bits(101));
        const string edit="UPDATE r_node SET data=?1 WHERE nodeno=1";
        db.Query(edit,SqlValue.FromBlob(bytes));
        Assert.That(native.Query(edit,NativeValue.From(bytes)).ResultCode,Is.Zero);
        foreach(string sql in new[]{"INSERT INTO r VALUES(4,30,31)","DELETE FROM r WHERE id=2",
            "UPDATE r SET lo=40,hi=41 WHERE id=3","DELETE FROM r WHERE id=4",
            "SAVEPOINT s;DELETE FROM r;INSERT INTO r VALUES(5,50,51);ROLLBACK TO s;RELEASE s",
            "INSERT INTO r VALUES(6,60,61)"})
        {
            db.Execute(sql);native.Execute(sql);
            SqlEngineTests.AssertRows(native.Query("SELECT * FROM r ORDER BY id").Rows,db.Query("SELECT * FROM r ORDER BY id"));
            Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
            Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
        }
    }

    [Test]
    public void CachedTriggerProgramsRespectTheirOwningStatementsPrepareOptions()
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi);CREATE TABLE t(x);"+
            "CREATE TRIGGER inspect_r AFTER INSERT ON t BEGIN SELECT count(*) FROM r; END");
        db.Execute("INSERT INTO t VALUES(1)");
        using var restricted=db.Prepare("INSERT INTO t VALUES(2)",new(NoVirtualTables:true)).Statement!;
        Assert.That(restricted.Step(),Is.EqualTo(ResultCode.Error));
        db.Execute("INSERT INTO t VALUES(3)");
        Assert.That(db.Query("SELECT x FROM t ORDER BY x").Select(row=>row[0].Integer),Is.EqualTo(new long[]{1,3}));
    }

    [Test]
    public void NodeAllocationDoesNotInvokeApplicationAggregateNames()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi)");
        int calls=0;
        using var maximum=db.RegisterScalar("max",1,(context,_)=>{calls++;context.SetResult(0);});
        using var coalesce=db.RegisterScalar("coalesce",2,(context,_)=>{calls++;context.SetResult(0);});
        db.Execute("WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<400) INSERT INTO r SELECT i,i,i+1 FROM c");
        Assert.That(calls,Is.Zero);
        Assert.That(db.Query("SELECT count(*) FROM r")[0][0].Integer,Is.EqualTo(400));
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase("BEFORE")][TestCase("AFTER")]
    public void NodeWriteTriggerCanRetainAnOwnedBlobAcrossLaterMutations(string timing)
    {
        using var db=Database.Open(":memory:");
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi)");
        SqlValue saved=SqlValue.Null;byte[]? expected=null;
        using var registration=db.RegisterScalar("hold_node",1,(context,values)=>
        {
            if(expected is null){saved=values[0].OwnedCopy();expected=values[0].Bytes.ToArray();}
            context.SetNull();
        });
        db.Execute($"CREATE TRIGGER watch_node {timing} INSERT ON r_node BEGIN SELECT hold_node(new.data); END");
        db.Execute("INSERT INTO r VALUES(1,0,1)");
        Assert.That(expected,Is.Not.Null);
        db.Execute("INSERT INTO r VALUES(2,10,11);UPDATE r SET lo=100,hi=101 WHERE id=1;DELETE FROM r WHERE id=2");
        Assert.That(saved.Bytes.ToArray(),Is.EqualTo(expected));
    }

    [TestCase("BEFORE")][TestCase("AFTER")]
    public void RecursiveShadowTriggerCannotMutateTheActiveRtree(string timing)
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        string setup="CREATE VIRTUAL TABLE r USING rtree(id,lo,hi);"+
            $"CREATE TRIGGER again {timing} INSERT ON r_node BEGIN INSERT INTO r VALUES(99,20,21); END";
        db.Execute(setup);native.Execute(setup);
        const string insert="INSERT INTO r VALUES(1,0,1)";
        int expected=native.Query(insert).ResultCode;
        // rtreeSqlInit prepares shadow statements with NO_VTAB; a direct
        // trigger dependency is rejected before the recursive update executes.
        Assert.That(expected,Is.EqualTo((int)ResultCode.Error));
        Assert.That((int)db.TryExecute(insert),Is.EqualTo(expected));
        db.Execute("DROP TRIGGER again;INSERT INTO r VALUES(2,0,1)");
        native.Execute("DROP TRIGGER again;INSERT INTO r VALUES(2,0,1)");
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
        SqlEngineTests.AssertRows(native.Query("SELECT * FROM r").Rows,db.Query("SELECT * FROM r"));
    }

    [TestCase("BEFORE")][TestCase("AFTER")]
    public void HandledRecursiveWriteFailurePreservesTheOuterMutation(string timing)
    {
        using var db=Database.Open(":memory:");
        const string setup="CREATE VIRTUAL TABLE r USING rtree(id,lo,hi)";
        db.Execute(setup);
        List<ResultCode> codes=[];
        using var registration=db.RegisterScalar("try_write",0,(context,_)=>
        {codes.Add(db.TryExecute("INSERT INTO r VALUES(99,20,21)"));context.SetNull();});
        string trigger=$"CREATE TRIGGER again {timing} INSERT ON r_node BEGIN SELECT try_write(); END";
        db.Execute(trigger);
        db.Execute("INSERT INTO r VALUES(1,0,1)");
        Assert.That(codes,Is.Not.Empty.And.All.EqualTo(ResultCode.LockedVtab));
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
        Assert.That(db.Query("SELECT id FROM r")[0][0].Integer,Is.EqualTo(1));
    }

    [TestCase(2,"rtree_i32",0)][TestCase(5,"rtree",1)]
    public void PublishedOwnersSurviveRepeatedMovesSplitsAndRollback(int dimensions,string module,int cache)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=1}});
        using var native=new NativeDatabase();
        string columns=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"lo{d},hi{d}"));
        string coords=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"i%{11+d},i%{11+d}+1"));
        string setup=$"PRAGMA page_size=512;CREATE VIRTUAL TABLE r USING {module}(id,{columns},+label);"+
            $"WITH RECURSIVE c(i) AS(VALUES(-120) UNION ALL SELECT i+1 FROM c WHERE i<120) INSERT INTO r SELECT i,{coords},'initial' FROM c";
        db.Execute(setup);native.Execute(setup);db.Execute("PRAGMA cache_size="+cache);
        for(int pass=0;pass<12;pass++)
        {
            int shift=pass%2==0?1000:-1000;
            string mutation="SAVEPOINT moving;"+
                $"UPDATE r SET lo0=lo0+({shift}),hi0=hi0+({shift}),label='move{pass}' WHERE id%3=0;"+
                $"DELETE FROM r WHERE id%4={pass%4};"+
                $"WITH RECURSIVE c(i) AS(VALUES(-120) UNION ALL SELECT i+1 FROM c WHERE i<120) INSERT OR REPLACE INTO r SELECT i,{coords},'replace{pass}' FROM c WHERE i%5={pass%5};"+
                (pass%3==0?"ROLLBACK TO moving;":"")+"RELEASE moving;";
            db.Execute(mutation);native.Execute(mutation);
            foreach(string where in new[]{"1","id=-120","id=120","lo0>=0 AND hi0<=15"})
                SqlEngineTests.AssertRows(native.Query("SELECT * FROM r WHERE "+where+" ORDER BY id").Rows,
                    db.Query("SELECT * FROM r WHERE "+where+" ORDER BY id"));
        }
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
        Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));
    }

    [Test]
    public void EvictedDecodedNodeReadmissionStillChargesItsEncodedOwner()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<180) INSERT INTO r SELECT i,i,i+1 FROM c");
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static object? Member(object value,string name)
            =>value.GetType().GetField(name,flags)?.GetValue(value)??value.GetType().GetProperty(name,flags)?.GetValue(value);
        var tables=(IDictionary)Member(db,"_virtualTables")!;
        object table=Member(Member(tables.Values.Cast<object>().Single(),"Virtual")!,"Table")!;
        var cache=(IDictionary)Member(table,"_readNodes")!;
        object entry=cache.Values.Cast<object>()
            .First(e=>Member(e,"Decoded") is { } decoded && Member(decoded,"EncodedBytes") is byte[]);
        object node=Member(entry,"Decoded")!;long id=(long)Member(entry,"Id")!;
        long charge=(long)Member(entry,"Charge")!;
        // A mutation can hold the decoded owner while unrelated admissions
        // evict its packed entry. Load clears WrittenBytes until a new Flush.
        table.GetType().GetMethod("RemoveReadNode",flags)!.Invoke(table,[id]);
        node.GetType().GetField("WrittenBytes",flags)!.SetValue(node,null);
        table.GetType().GetMethod("CacheDecoded",flags)!.Invoke(table,[node]);
        object admitted=cache[id]!;
        Assert.That(Member(admitted,"Charge"),Is.EqualTo(charge),
            "Eviction does not release the encoded byte array held by the decoded node.");
        Assert.That((long)Member(table,"_readBytes")!,Is.LessThanOrEqualTo((long)Member(table,"ReadBudget")!));
        Assert.That(db.Query("SELECT count(*) FROM r WHERE lo>=1 AND hi<=181")[0][0].Integer,Is.EqualTo(180));
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)]
    public void EqualRectangleSplitsAndRegrowthKeepEveryRow(int dimensions)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        using var native=new NativeDatabase();
        string columns=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"lo{d},hi{d}"));
        string equal=string.Join(',',Enumerable.Repeat("0,1",dimensions));
        string skewed=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"i%{3+d},i%{3+d}+1"));
        string setup=$"PRAGMA page_size=512;CREATE VIRTUAL TABLE r USING rtree(id,{columns},+label);"+
            $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<360) INSERT INTO r SELECT i,{equal},'equal' FROM c";
        foreach(string sql in new[]{setup,"DELETE FROM r WHERE id%3=0",
            $"WITH RECURSIVE c(i) AS(VALUES(361) UNION ALL SELECT i+1 FROM c WHERE i<720) INSERT INTO r SELECT i,{skewed},'skewed' FROM c",
            "UPDATE r SET lo0=-1,hi0=1 WHERE id%5=0"})
        {
            db.Execute(sql);native.Execute(sql);
            Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
            foreach(string where in new[]{"1","lo0=0 AND hi0=1","lo0<0","id=359","id=717"})
                SqlEngineTests.AssertRows(native.Query("SELECT * FROM r WHERE "+where+" ORDER BY id").Rows,
                    db.Query("SELECT * FROM r WHERE "+where+" ORDER BY id"));
        }
    }

    [TestCase("rtree")][TestCase("rtree_i32")]
    public void CoordinateRelationsMatchNativeAtNumericAndAffinityBoundaries(string module)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        using var native=new NativeDatabase();
        string setup=$"PRAGMA page_size=512;CREATE VIRTUAL TABLE r USING {module}(id,lo,hi);"+
            "WITH RECURSIVE c(i) AS(VALUES(-150) UNION ALL SELECT i+1 FROM c WHERE i<150) INSERT INTO r SELECT i,i/7.0,i/7.0+0.25 FROM c";
        db.Execute(setup);native.Execute(setup);
        foreach(string operand in new[]{"NULL","0","-0.0","0.25","-3.125","'3'","'text'","x'01'",
            "2147483647","-2147483648","9007199254740993","-9007199254740993","1e999","-1e999"})
        foreach(string op in new[]{"=","<","<=",">",">="})
        foreach(string coordinate in new[]{"lo","hi"})
        {
            string sql=$"SELECT id,lo,hi FROM r WHERE {coordinate}{op}{operand} ORDER BY id";
            SqlEngineTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
        }
    }

    [Test]
    public void ParentReuseInvalidatesAfterDirectShadowWrites()
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512}});
        db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<300) INSERT INTO r SELECT i,i,i+2 FROM c");
        db.Execute("UPDATE r SET lo=lo+1000,hi=hi+1000 WHERE id=17");
        long node=db.Query("SELECT nodeno FROM r_rowid WHERE rowid=17")[0][0].Integer;
        long parent=db.Query("SELECT parentnode FROM r_parent WHERE nodeno="+node)[0][0].Integer;
        db.Execute("UPDATE r_parent SET parentnode=nodeno WHERE nodeno="+node);
        Assert.That(db.TryExecute("DELETE FROM r WHERE id=17"),Is.EqualTo(ResultCode.CorruptVtab));
        db.Execute($"UPDATE r_parent SET parentnode={parent} WHERE nodeno={node}");
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
        db.Execute("DELETE FROM r WHERE id=17");
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [Test]
    public void ClearedCursorLeasesKeepConcurrentReadersAndBindingsIndependent()
    {
        using var db=Database.Open(":memory:");using var native=new NativeDatabase();
        const string setup="CREATE VIRTUAL TABLE r USING rtree(id,lo,hi,+label);WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<120) INSERT INTO r SELECT i,i,i+2,'r'||i FROM c;CREATE TABLE u(x);INSERT INTO u VALUES(0)";
        db.Execute(setup);native.Execute(setup);
        using var outer=db.Prepare("SELECT id,label FROM r WHERE lo>=?1").Statement!;
        using var inner=db.Prepare("SELECT id FROM r WHERE id=?1").Statement!;
        for(int pass=0;pass<3;pass++)
        {
            int start=119-pass*10;outer.Bind(1,start);List<long> ids=[];
            ResultCode code;
            while((code=outer.Step())==ResultCode.Row)
            {
                long id=outer.GetInt64(0);ids.Add(id);var owned=outer.CopyValue(1);
                inner.Bind(1,121-id);Assert.That(inner.Step(),Is.EqualTo(ResultCode.Row));
                Assert.That(inner.GetInt64(0),Is.EqualTo(121-id));inner.Reset();
                db.Execute("UPDATE u SET x=x+1");
                Assert.That(owned.GetText(),Is.EqualTo("r"+id));
            }
            Assert.That(code,Is.EqualTo(ResultCode.Done));outer.Reset();
            Assert.That(ids.Order(),Is.EqualTo(native.Query("SELECT id FROM r WHERE lo>=?1 ORDER BY id",NativeValue.From(start)).Rows.Select(r=>r[0].Integer)));
            inner.Bind(1,9999);Assert.That(inner.Step(),Is.EqualTo(ResultCode.Done));inner.Reset();
        }
        outer.Bind(1,1);Assert.That(outer.Step(),Is.EqualTo(ResultCode.Row));
        Assert.That(db.TryExecute("DELETE FROM r WHERE id=1"),Is.EqualTo(ResultCode.LockedVtab));
        // A failed write rolls back its virtual-table statement savepoint.
        // Preserve the existing rollback epoch contract for active readers.
        Assert.That(outer.Step(),Is.EqualTo(ResultCode.Abort));outer.Reset();
        db.Execute("UPDATE r SET lo=lo+1000,hi=hi+1000 WHERE id=1");
        Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
    }

    [TestCase(2,"rtree",0)][TestCase(3,"rtree_i32",1)]
    [TestCase(4,"rtree",1)][TestCase(5,"rtree_i32",0)]
    public void DeferredNodePublicationPreservesReplacementUnderflowAndRenameRollback(int dimensions,string module,int cache)
    {
        using var db=Database.Open(":memory:",new(){Storage=new(){PageSize=512,CachePages=1}});
        using var native=new NativeDatabase();
        string columns=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"lo{d},hi{d}"));
        string coords=string.Join(',',Enumerable.Range(0,dimensions).Select(d=>$"i%{19+d},i%{19+d}+2"));
        string setup=$"PRAGMA page_size=512;CREATE VIRTUAL TABLE r USING {module}(id,{columns},+label);"+
            $"WITH RECURSIVE s(i) AS(VALUES(-160) UNION ALL SELECT i+1 FROM s WHERE i<160) INSERT INTO r SELECT i,{coords},'row'||i FROM s";
        db.Execute(setup);native.Execute(setup);db.Execute("PRAGMA cache_size="+cache);
        void Same()
        {
            Assert.That(db.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
            foreach(string where in new[]{"1","lo0>=-3 AND hi0<9","id=-160","id=0","id=160"})
            {
                string sql="SELECT * FROM r WHERE "+where+" ORDER BY id";
                BuiltinFunctionTests.AssertRows(native.Query(sql).Rows,db.Query(sql));
            }
        }
        void Both(string sql){db.Execute(sql);native.Execute(sql);Same();}
        Both("UPDATE r SET lo0=lo0+1000,hi0=hi0+1000,label='moved' WHERE id%3=0");
        Both("UPDATE OR REPLACE r SET id=159,lo0=-500,hi0=-499,label='replacement' WHERE id=-159");
        Both("DELETE FROM r WHERE id%13!=0 AND id NOT IN(-160,0,160)");
        Both("BEGIN;SAVEPOINT a;ALTER TABLE r RENAME TO moved;UPDATE moved SET lo0=300,hi0=301;SAVEPOINT b;ALTER TABLE moved RENAME TO twice;DELETE FROM twice;ROLLBACK TO a;RELEASE a;COMMIT");
        Both($"WITH RECURSIVE s(i) AS(VALUES(200) UNION ALL SELECT i+1 FROM s WHERE i<500) INSERT INTO r SELECT i,{coords},'regrown' FROM s");
        Both("UPDATE r SET label='same bounds' WHERE id=0");
        var before=db.Query("SELECT * FROM r ORDER BY id");
        Assert.That(db.TryExecute("UPDATE r SET lo0=CASE WHEN id=0 THEN hi0+1 ELSE lo0+100 END,hi0=CASE WHEN id=0 THEN hi0 ELSE hi0+100 END WHERE id IN(-160,0)"),Is.EqualTo(ResultCode.Constraint));
        Same();Assert.That(db.Query("SELECT count(*) FROM r")[0][0].Integer,Is.EqualTo(before.Count));
    }

    [TestCase(Durability.Normal)][TestCase(Durability.Full)]
    public void ChangingUpdatePublicationFailuresRecoverCompleteNativeReadableTrees(Durability durability)
    {
        DatabaseOptions Options(MemoryVfs fs)=>new(){Vfs=fs,Storage=new(){PageSize=512,CachePages=2,Durability=durability,AutoCheckpointPages=0,CheckpointOnClose=false,UndoMemoryBytes=1024}};
        const string mutation="UPDATE r SET lo=lo+1000,hi=hi+1000,label='changed' WHERE id=17";
        const string query="SELECT id,lo,hi,label FROM r ORDER BY id";
        (MemoryVfs Fs,Database Db) Fixture()
        {
            var fs=new MemoryVfs();var db=Database.Open("/rtree",Options(fs));
            db.Execute("CREATE VIRTUAL TABLE r USING rtree(id,lo,hi,+label);WITH RECURSIVE s(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM s WHERE i<180) INSERT INTO r SELECT i,i,i+1,'old' FROM s");
            Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));return(fs,db);
        }
        string Rows(Database db)=>string.Join(';',db.Query(query).Select(r=>string.Join('|',r.Select(v=>v.ToString()))));
        var (traceFs,traceDb)=Fixture();string before,after;VfsOperation[] trace;
        using(traceDb){before=Rows(traceDb);traceFs.ClearOperations();traceDb.Execute(mutation);after=Rows(traceDb);trace=traceFs.Operations.Where(o=>o.Path==System.IO.Path.GetFullPath("/rtree-wal") && o.Kind is VfsOperationKind.Write or VfsOperationKind.Sync).ToArray();}
        int[] writes=Enumerable.Range(0,trace.Length).Where(i=>trace[i].Kind==VfsOperationKind.Write).ToArray();Assert.That(writes,Is.Not.Empty);
        int[] points=new[]{writes[0],writes[writes.Length/2],writes[^1]}.Concat(Enumerable.Range(0,trace.Length).Where(i=>trace[i].Kind==VfsOperationKind.Sync)).Distinct().ToArray();
        string path=Path.Combine(Path.GetTempPath(),"puma-m17-rtree-fault-"+Guid.NewGuid()+".db");
        try
        {
            foreach(int point in points)foreach(bool afterIo in new[]{false,true})
            {
                var (fs,db)=Fixture();var op=trace[point];int skip=trace.Take(point).Count(o=>o.Kind==op.Kind);
                fs.EnqueueFault(new(op.Kind,Skip:skip,After:afterIo,Path:"/rtree-wal"));bool failed=false;
                try{db.Execute(mutation);}catch(Exception e)when(e is EngineException or VfsException){failed=true;}
                Assert.That(failed,Is.True);fs.ClearFaults();fs.Crash();try{db.Dispose();}catch(IOException){}
                using var recovered=Database.Open("/rtree",Options(fs));
                Assert.That(Rows(recovered),Is.EqualTo(before).Or.EqualTo(after));
                Assert.That(recovered.Query("SELECT rtreecheck('r')")[0][0].GetText(),Is.EqualTo("ok"));
                File.WriteAllBytes(path,recovered.Serialize());
                using(var native=new NativeDatabase(path))
                {Assert.That(native.Query("SELECT rtreecheck('r')").Rows[0][0].Text,Is.EqualTo("ok"));BuiltinFunctionTests.AssertRows(native.Query(query).Rows,recovered.Query(query));}
                foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);
            }
            TestContext.WriteLine($"{points.Length*2} write/sync failure histories checked, before and after I/O.");
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
}
