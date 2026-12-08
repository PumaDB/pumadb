using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

public partial class ManagedApiTests
{
    [Test]
    public void CollationsApplyToIndexesGroupingForeignKeysAndStayConnectionLocal()
    {
        using var db=Database.Open(":memory:",new(){ForeignKeys=true,QueryMemoryBytes=128});
        using var registration=db.RegisterCollation("fold",(a,b)=>SqliteText.Compare(a,b,BuiltinCollation.NoCase));
        Assert.That(db.Query("PRAGMA collation_list").Select(r=>r[1].GetText()),Does.Contain("fold"));
        db.Execute("CREATE TABLE parent(x TEXT COLLATE fold PRIMARY KEY);CREATE TABLE child(x REFERENCES parent);INSERT INTO parent VALUES('Alpha'),('beta');INSERT INTO child VALUES('ALPHA');CREATE INDEX ci ON child(x COLLATE fold)");
        Assert.That(db.Query("SELECT x FROM parent WHERE x='ALPHA'")[0][0].GetText(),Is.EqualTo("Alpha"));
        Assert.That(db.Query("SELECT x='ALPHA',x COLLATE fold='ALPHA' FROM parent ORDER BY x").Select(r=>r.Select(v=>v.Integer).ToArray()),Is.EqualTo(new[]{new long[]{1,1},new long[]{0,0}}));
        Assert.That(db.Query("SELECT DISTINCT column1 COLLATE fold FROM (VALUES('a'),('A'),('b'))").Count,Is.EqualTo(2));
        Assert.That(db.Query("SELECT column1 COLLATE fold,count(*) FROM (VALUES('a'),('A'),('b')) GROUP BY 1 ORDER BY 1")[0][1].Integer,Is.EqualTo(2));
        Assert.Throws<EngineException>(()=>db.Execute("INSERT INTO parent VALUES('ALPHA')"));
        using var other=Database.Open(":memory:");Assert.That(other.Prepare("SELECT 'a' COLLATE fold").Code,Is.EqualTo(ResultCode.ErrorMissingCollation));
        db.Execute("REINDEX ci");
        db.SetCollationNeeded((database,name)=>database.RegisterCollation(name,(a,b)=>b.SequenceCompareTo(a)));
        Assert.That(db.Query("SELECT column1 FROM (VALUES('a'),('b')) ORDER BY column1 COLLATE lazy")[0][0].GetText(),Is.EqualTo("b"));
    }
    [Test]
    public void MetadataBindingEncodingExpandedSqlAndOwnedValues()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT, name TEXT NOT NULL COLLATE NOCASE)");
        Assert.That(db.GetTableColumnMetadata("t","id"),Is.EqualTo(new TableColumnMetadata("INTEGER","BINARY",false,true,true)));
        using var s=db.Prepare("SELECT id,name,?1 AS x FROM t WHERE name=?2;SELECT 2").Statement!;
        Assert.That(s.GetColumnMetadata(1),Is.EqualTo(new ColumnMetadata("name","TEXT","main","t","name")));
        Assert.That(s.GetDeclaredType(2),Is.Null);s.BindText(1,"a'b");s.BindBlob(2,[0,1]);
        Assert.That(s.ExpandedSql,Is.EqualTo("SELECT id,name,'a''b' AS x FROM t WHERE name=x'0001';"));
        using var v=db.Prepare("SELECT ?1,?2,?3").Statement!;byte[] borrowed=[1,2,3];
        v.BindBlob(1,borrowed);v.BindText(2,Encoding.Unicode.GetBytes("é🙂"),TextEncoding.Utf16LittleEndian);v.Bind(3,long.MaxValue);borrowed[0]=99;
        Assert.That(v.Step(),Is.EqualTo(ResultCode.Row));SqlValue owned=v.CopyValue(0);Assert.That(v.GetText(1),Is.EqualTo("é🙂"));Assert.That(v.GetByteCount(1,TextEncoding.Utf16BigEndian),Is.EqualTo(6));Assert.That(v.GetInt32(2),Is.EqualTo(-1));
        v.Reset();Assert.That(owned.Bytes.ToArray(),Is.EqualTo(new byte[]{1,2,3}));Assert.That(v.DataCount,Is.Zero);
        Assert.That(db.NextStatement(),Is.SameAs(v));Assert.That(db.GetStatements().Count,Is.EqualTo(2));
    }
    [Test]
    public void BuilderCopyTransferFinishAndStickyErrorsFollowNativeOwnership()
    {
        using var db=Database.Open(":memory:");var builder=new SqlTextBuilder(50);builder.AppendFormat("%Q",SqlValue.FromText("a'b"));
        using var f=db.RegisterScalar("builder",1,(ctx,args)=>ctx.SetString(builder,(StringResultMode)args[0].ToInteger()));
        Assert.That(db.Query("SELECT builder(0)")[0][0].GetText(),Is.EqualTo("'a''b'"));Assert.That(builder.Length,Is.EqualTo(6));
        SqlValue retained=db.Query("SELECT builder(1)")[0][0];Assert.That(builder.Length,Is.Zero);builder.Append("next");Assert.That(retained.GetText(),Is.EqualTo("'a''b'"));
        Assert.That(db.Query("SELECT builder(2)")[0][0].GetText(),Is.EqualTo("next"));Assert.Throws<ObjectDisposedException>(()=>builder.Append("x"));
        using var shortBuilder=new SqlTextBuilder(2);shortBuilder.Append("long");Assert.That(shortBuilder.ErrorCode,Is.EqualTo(ResultCode.TooBig));
        using var g=db.RegisterScalar("error_builder",0,(ctx,_)=>ctx.SetString(shortBuilder,StringResultMode.Transfer));
        using var error=db.Prepare("SELECT error_builder()").Statement!;Assert.That(error.Step(),Is.EqualTo(ResultCode.TooBig));Assert.That(shortBuilder.ErrorCode,Is.EqualTo(ResultCode.Ok));
    }
    [Test]
    public void CommitVetoRollbackAndWalErrorsRespectPublication()
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-m10-hooks-"+Guid.NewGuid()+".db");
        try
        {
            using var db=Database.Open(path,new(){Storage=new(){Durability=Durability.Normal,AutoCheckpointPages=0}});db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,x)");
            List<UpdateEvent> updates=[];int rollbacks=0,commits=0,wal=0;db.SetUpdateHook(updates.Add);db.SetRollbackHook(()=>rollbacks++);
            db.SetCommitHook(()=>{commits++;return true;});
            Assert.That(db.TryExecute("INSERT INTO t VALUES(1,1)"),Is.EqualTo(ResultCode.ConstraintCommitHook));Assert.That(db.Query("SELECT * FROM t"),Is.Empty);Assert.That(rollbacks,Is.EqualTo(1));
            db.SetCommitHook(()=>{commits++;return false;});db.SetWalHook((database,schema,frames)=>{wal++;Assert.That(frames,Is.GreaterThan(0));Assert.That(database.Checkpoint().Code,Is.EqualTo(ResultCode.Ok));return ResultCode.Error;});
            Assert.That(db.TryExecute("INSERT INTO t VALUES(2,2)"),Is.EqualTo(ResultCode.Error));Assert.That(db.Query("SELECT id FROM t")[0][0].Integer,Is.EqualTo(2));Assert.That(wal,Is.EqualTo(1));Assert.That(rollbacks,Is.EqualTo(1));
            db.SetAutoCheckpoint(1000);db.Execute("BEGIN;UPDATE t SET id=3;ROLLBACK");Assert.That(rollbacks,Is.EqualTo(2));
            Assert.That(updates.Select(e=>e.Operation),Is.EqualTo(new[]{UpdateOperation.Insert,UpdateOperation.Insert,UpdateOperation.Update}));Assert.That(updates[^1].RowId,Is.EqualTo(3));
            Assert.That(commits,Is.EqualTo(2));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    [Test]
    public void TraceProgressAuthorizerAndInterruptAcrossNestedFunctions()
    {
        using var db=Database.Open(":memory:");List<TraceEvents> events=[];
        db.SetTrace(TraceEvents.Statement|TraceEvents.Row|TraceEvents.Profile,entry=>{events.Add(entry.Kind);Assert.That(db.TryExecute("SELECT 2"),Is.EqualTo(ResultCode.Misuse));});
        db.Query("SELECT 1");Assert.That(events,Is.EqualTo(new[]{TraceEvents.Statement,TraceEvents.Row,TraceEvents.Profile}));db.SetTrace(TraceEvents.None,null);
        db.SetAuthorizer(request=>request.Action=="READ" && request.Object=="t"?AuthorizationResult.Ignore:AuthorizationResult.Allow);db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1)");Assert.That(db.Query("SELECT x FROM t")[0][0].Type,Is.EqualTo(StorageClass.Null));db.SetAuthorizer(null);
        db.SetProgressHandler(1,()=>true);Assert.That(db.TryExecute("SELECT 1"),Is.EqualTo(ResultCode.Interrupt));db.SetProgressHandler(0,null);
        using(var update=db.Prepare("UPDATE t SET x=x+1 WHERE rowid=1").Statement!)
        {db.SetProgressHandler(1,()=>true);Assert.That(update.Step(),Is.EqualTo(ResultCode.Interrupt));update.Reset();db.SetProgressHandler(0,null);}
        Assert.That(db.Query("SELECT x FROM t")[0][0].Integer,Is.EqualTo(1));
        using var nested=db.RegisterScalar("cancel_nested",0,(ctx,_)=>{db.Interrupt();Assert.That(db.TryExecute("SELECT 2"),Is.EqualTo(ResultCode.Interrupt));ctx.SetResult(3L);});
        Assert.That(db.TryExecute("SELECT cancel_nested()"),Is.EqualTo(ResultCode.Interrupt));
        Assert.That(db.Query("SELECT 9")[0][0].Integer,Is.EqualTo(9));
    }
    [Test]
    public void DeferredCloseRetainsCallbacksAndClientDataUntilLastChild()
    {
        var db=Database.Open(":memory:");int freed=0;db.SetClientData("state",new object(),_=>freed++);
        var f=db.RegisterScalar("f",0,(ctx,_)=>ctx.SetResult(1L),destroy:_=>freed++);var s=db.Prepare("SELECT f()").Statement!;
        Assert.That(db.TryClose(),Is.EqualTo(ResultCode.Busy));db.Dispose();Assert.That(freed,Is.Zero);Assert.That(db.Prepare("SELECT 2").Code,Is.EqualTo(ResultCode.Misuse));
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));s.Dispose();Assert.That(freed,Is.EqualTo(2));f.Dispose();db.Dispose();Assert.That(freed,Is.EqualTo(2));
    }
    [Test]
    public void TypedConfigurationStatusAndUtf8Convenience()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(x);CREATE TABLE log(x);CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO log VALUES(new.x);END;CREATE VIEW v AS SELECT x FROM t");
        db.Configure(DatabaseSetting.Triggers,false);db.Execute("INSERT INTO t VALUES(1)"u8);Assert.That(db.Query("SELECT * FROM log"),Is.Empty);
        db.Configure(DatabaseSetting.Views,false);Assert.That(db.Prepare("SELECT * FROM v").Code,Is.EqualTo(ResultCode.Error));db.Configure(DatabaseSetting.Views,true);
        db.Configure(DatabaseSetting.Comments,false);Assert.That(db.Prepare("SELECT 1 -- no").Code,Is.EqualTo(ResultCode.Error));db.Configure(DatabaseSetting.Comments,true);
        int rows=0;Assert.That(db.TryExecute("SELECT 1;SELECT 2;",(row,names)=>{rows++;Assert.That(names.Count,Is.EqualTo(1));return true;}),Is.EqualTo(ResultCode.Ok));Assert.That(rows,Is.EqualTo(2));
        Assert.That(db.TryExecute("SELECT 1;SELECT 2;",(_,_)=>false),Is.EqualTo(ResultCode.Abort));
        Assert.That(db.GetStatus(DatabaseStatus.PreparedStatements).Current,Is.Zero);Assert.That(db.GetStatus(DatabaseStatus.TotalChanges).Current,Is.EqualTo(db.TotalChanges));
        Assert.That(db.ControlFile((FileControl)999).Code,Is.EqualTo(ResultCode.NotFound));Assert.That(db.FlushCache(),Is.EqualTo(ResultCode.Ok));Assert.That(db.ReleaseMemory(),Is.GreaterThanOrEqualTo(0));
        Assert.That(EngineInfo.SqliteSourceId,Is.EqualTo(NativeDatabase.SourceId));Assert.That(EngineInfo.GetMemoryStatus().ProcessGcBytes,Is.GreaterThan(0));
        Assert.That(EngineInfo.Shutdown(),Is.EqualTo(ResultCode.Busy));Assert.That(EngineInfo.Configure(new()),Is.EqualTo(ResultCode.Misuse));
    }
}
