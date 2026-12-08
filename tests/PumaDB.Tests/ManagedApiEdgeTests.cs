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
    public async Task SerializedConnectionsAndLockFreeInterrupt()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(x)");
        await Task.WhenAll(Enumerable.Range(0,4).Select(n=>Task.Run(()=>{for(int i=0;i<50;i++)db.Execute($"INSERT INTO t VALUES({n*50+i})");})));
        Assert.That(db.Query("SELECT count(*),sum(x) FROM t")[0].Select(v=>v.Integer),Is.EqualTo(new long[]{200,19900}));
        using var entered=new ManualResetEventSlim();using var release=new ManualResetEventSlim();
        using var registration=db.RegisterScalar("wait_here",0,(ctx,_)=>{entered.Set();if(!release.Wait(TimeSpan.FromSeconds(5)))throw new TimeoutException();ctx.SetResult(1L);});
        using var statement=db.Prepare("SELECT wait_here() FROM t").Statement!;
        Task<ResultCode> executing=Task.Run(()=>{ResultCode code;while((code=statement.Step())==ResultCode.Row){}return code;});
        try{Assert.That(entered.Wait(TimeSpan.FromSeconds(5)),Is.True);db.Interrupt();Assert.That(db.IsInterrupted,Is.True);}
        finally{release.Set();}
        Assert.That(await executing.WaitAsync(TimeSpan.FromSeconds(5)),Is.EqualTo(ResultCode.Interrupt));
        statement.Reset();Assert.That(db.Query("SELECT 7")[0][0].Integer,Is.EqualTo(7));
    }
    [Test]
    public void FunctionFlagsOperatorOverridesAndConstantFolding()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(x TEXT);INSERT INTO t VALUES('a'),('b'),('c');CREATE INDEX ti ON t(x)");
        int calls=0;using var deterministic=db.RegisterScalar("constant",1,(ctx,a)=>{calls++;ctx.SetResult(a[0]);},FunctionFlags.Deterministic);
        Assert.That(db.Query("SELECT constant(5) FROM t").Count,Is.EqualTo(3));Assert.That(calls,Is.EqualTo(1));
        using var like=db.RegisterScalar("like",2,(ctx,_)=>ctx.SetResult(1L));Assert.That(db.Query("SELECT x FROM t WHERE x LIKE 'z%'").Count,Is.EqualTo(3));
        Assert.That(db.Query("SELECT 'x' NOT LIKE 'z'")[0][0].Integer,Is.Zero);
        using var direct=db.RegisterScalar("direct",0,(ctx,_)=>ctx.SetResult(3L),FunctionFlags.DirectOnly|FunctionFlags.Deterministic);
        Assert.That(db.Prepare("SELECT direct()",new(FromDdl:true)).Code,Is.EqualTo(ResultCode.Error));
        db.Execute("CREATE VIEW v AS SELECT direct()");Assert.That(db.Prepare("SELECT * FROM v").Code,Is.EqualTo(ResultCode.Error));
        Assert.That(db.TryExecute("CREATE TABLE unsafe(x CHECK(direct()>0))"),Is.EqualTo(ResultCode.Error));
        using var safe=db.RegisterScalar("safe",0,(ctx,_)=>ctx.SetResult(4L),FunctionFlags.Innocuous|FunctionFlags.Deterministic);
        db.TrustedSchema=false;db.Execute("CREATE VIEW s AS SELECT safe()");Assert.That(db.Query("SELECT * FROM s")[0][0].Integer,Is.EqualTo(4));
        using var cancel=db.RegisterScalar("cancel",0,(_,_)=>throw new OperationCanceledException());Assert.That(db.TryExecute("SELECT cancel()"),Is.EqualTo(ResultCode.Interrupt));
    }
    [Test]
    public void FunctionResultsUseConnectionEncodingAndPreserveSubtype()
    {
        using var db=Database.Open(":memory:");db.Execute("PRAGMA encoding='UTF-16be'");
        using var text=db.RegisterScalar("text_result",0,(ctx,_)=>{ctx.SetText("é🙂");ctx.SetSubtype(42);},FunctionFlags.ResultSubtype);
        using var inspect=db.RegisterScalar("inspect",1,(ctx,a)=>{Assert.That(a[0].Encoding,Is.EqualTo(TextEncoding.Utf16BigEndian));Assert.That(a[0].Subtype,Is.EqualTo(42));ctx.SetResult(a[0]);},FunctionFlags.Subtype);
        Assert.That(db.Query("SELECT inspect(text_result())")[0][0].GetText(),Is.EqualTo("é🙂"));
    }
    [Test]
    public void PrepareFlagsExplainAndMetadataSurviveRecompilation()
    {
        int logs=0;using var db=Database.Open(":memory:",new(){Log=(_,_)=>logs++});
        Assert.That(db.Prepare("SELEC").Code,Is.EqualTo(ResultCode.Error));Assert.That(logs,Is.EqualTo(1));
        Assert.That(db.Prepare("SELEC",new(DontLog:true)).Code,Is.EqualTo(ResultCode.Error));Assert.That(logs,Is.EqualTo(1));
        Assert.That(db.Prepare("SELECT * FROM json_each('[1]')",new(NoVirtualTables:true)).Code,Is.EqualTo(ResultCode.Error));
        db.Execute("CREATE TABLE t(a TEXT)");using var s=db.Prepare("SELECT * FROM t WHERE a=?1").Statement!;
        Assert.That(s.GetDeclaredType(0),Is.EqualTo("TEXT"));Assert.That(s.SetExplainMode(2),Is.EqualTo(ResultCode.Ok));
        db.Execute("CREATE INDEX ti ON t(a)");s.BindText(1,"a");Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.ExplainMode,Is.EqualTo(2));s.Reset();
        Assert.That(s.SetExplainMode(0),Is.EqualTo(ResultCode.Ok));db.Execute("DROP TABLE t;CREATE TABLE t(a INTEGER);INSERT INTO t VALUES(2)");s.Bind(1,2);
        Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));Assert.That(s.GetDeclaredType(0),Is.EqualTo("INTEGER"));
    }
    [Test]
    public void TraceErrorsAreTranslatedAndDoNotEscapeResultApis()
    {
        using var db=Database.Open(":memory:");db.SetTrace(TraceEvents.Statement|TraceEvents.Profile,_=>throw new InvalidOperationException("trace"));
        using var s=db.Prepare("SELECT 1").Statement!;Assert.That(s.Step(),Is.EqualTo(ResultCode.Error));Assert.That(db.LastError!.Value.Message,Does.Contain("trace"));
        db.SetTrace(TraceEvents.None,null);s.Reset();Assert.That(s.Step(),Is.EqualTo(ResultCode.Row));
    }
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void BusyAutoVacuumAndFileControls(Durability durability)
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-m10-api-"+Guid.NewGuid()+".db");
        try
        {
            using var db=Database.Open(path,new(){Storage=new(){Durability=durability,AutoCheckpointPages=0}});
            db.Execute("PRAGMA auto_vacuum=FULL;CREATE TABLE t(x);INSERT INTO t VALUES(zeroblob(20000))");
            using var other=Database.Open(path,new(){Storage=new(){BusyHandler=_=>throw new InvalidOperationException("configured busy")}});
            db.Execute("BEGIN IMMEDIATE");Assert.That(other.TryExecute("INSERT INTO t VALUES(1)"),Is.EqualTo(ResultCode.Error));
            int busy=0;other.SetBusyHandler(n=>{busy++;return n<1;});
            Assert.That(other.TryExecute("INSERT INTO t VALUES(1)"),Is.EqualTo(ResultCode.Busy));Assert.That(busy,Is.GreaterThan(0));
            other.SetBusyHandler(_=>throw new InvalidOperationException("busy"));Assert.That(other.TryExecute("INSERT INTO t VALUES(1)"),Is.EqualTo(ResultCode.Error));db.Execute("ROLLBACK");
            int freed=0,calls=0;var vacuum=db.SetAutoVacuumHandler(request=>{calls++;Assert.That(request.Schema,Is.EqualTo("main"));return 0;},()=>freed++);
            db.Execute("DELETE FROM t");Assert.That(calls,Is.GreaterThan(0));vacuum.Dispose();vacuum.Dispose();Assert.That(freed,Is.EqualTo(1));
            Assert.That(db.ControlFile(FileControl.DataVersion).Code,Is.EqualTo(ResultCode.Ok));Assert.That(db.ControlFile(FileControl.HasMoved).Value,Is.Zero);
            Assert.That(db.ControlFile(FileControl.MmapBytes,4096).Code,Is.EqualTo(ResultCode.Ok));Assert.That(db.ControlFile(FileControl.MmapBytes).Value,Is.EqualTo(4096));
            Assert.That(db.ControlFile(FileControl.PersistentWal,1).Value,Is.Zero);Assert.That(db.ControlFile(FileControl.PersistentWal).Value,Is.EqualTo(1));
            Assert.That(db.ControlFile(FileControl.VfsName).Text,Is.EqualTo(PumaDB.Platform.PlatformVfs.Default.GetType().Name));Assert.That(db.TryCheckpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));
            db.Execute("ATTACH ':memory:' AS aux");Assert.That(db.Checkpoint().Code,Is.EqualTo(ResultCode.Ok));Assert.That(db.DatabaseReadOnly("missing"),Is.EqualTo(-1));
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }
    [Test]
    public void MaintenanceResultsAndOwnedImages()
    {
        using var db=Database.Open(":memory:");db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(zeroblob(8))");
        Assert.That(db.TryOpenBlob("t","missing",1).Code,Is.EqualTo(ResultCode.Error));
        var opened=db.TryOpenBlob("t","x",1,true);Assert.That(opened.Code,Is.EqualTo(ResultCode.Ok));using var blob=opened.Blob!;
        Assert.That(blob.TryWrite(2,"abcd"u8),Is.EqualTo(ResultCode.Ok));byte[] bytes=new byte[8];Assert.That(blob.TryRead(0,bytes),Is.EqualTo(ResultCode.Ok));Assert.That(bytes[2..6],Is.EqualTo("abcd"u8.ToArray()));
        Assert.That(blob.TryRead(long.MaxValue,bytes),Is.EqualTo(ResultCode.Error));Assert.That(blob.Close(),Is.EqualTo(ResultCode.Ok));Assert.That(blob.TryRead(0,bytes),Is.EqualTo(ResultCode.Misuse));
        using var destination=Database.Open(":memory:");var started=db.TryBeginBackup(destination);Assert.That(started.Code,Is.EqualTo(ResultCode.Ok));using var backup=started.Backup!;
        Assert.That(backup.TryStep(),Is.EqualTo(ResultCode.Done));Assert.That(backup.Finish(),Is.EqualTo(ResultCode.Ok));Assert.That(backup.TryStep(),Is.EqualTo(ResultCode.Misuse));
        byte[] image=destination.Serialize();using var copy=Database.Deserialize(image);Array.Clear(image);Assert.That(copy.Query("SELECT length(x) FROM t")[0][0].Integer,Is.EqualTo(8));
        Assert.That(db.TryCheckpoint(schema:"missing").Code,Is.EqualTo(ResultCode.Error));
    }
    [Test]
    public void UtilitiesAndPrimaryDiagnosticsMatchPinnedHeader()
    {
        Assert.That(SqliteUtilities.Keywords.Order(),Is.EqualTo(NativeDatabase.Keywords().Order()));
        foreach(string keyword in SqliteUtilities.Keywords)Assert.That(SqliteUtilities.IsKeyword(Encoding.UTF8.GetBytes(keyword.ToLowerInvariant())),Is.True);
        foreach(int code in Enumerable.Range(0,29).Concat([100,101]))Assert.That(EngineInfo.ErrorString((ResultCode)code),Is.EqualTo(NativeDatabase.ErrorString(code)));
        foreach(string sql in new[]{"SELECT 1;","SELECT 'é","CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT 1; END;","/* open"})
        {Assert.That(SqliteUtilities.Complete(Encoding.UTF8.GetBytes(sql)),Is.EqualTo(NativeDatabase.Complete(sql)));Assert.That(SqliteUtilities.Incomplete(sql),Is.EqualTo(NativeDatabase.Incomplete(sql)));}
        Assert.That(SqliteUtilities.Like("a%"u8,"Abc"u8),Is.True);Assert.That(SqliteUtilities.Glob("[a-z]*"u8,"abc"u8),Is.True);
        Assert.That(SqliteUtilities.CompareIgnoreCase("abc"u8,"ABC"u8),Is.Zero);
        byte[] output=new byte[5];Assert.That(SqliteUtilities.Format(output,"%s",SqlValue.FromText("abcdef")),Is.EqualTo(4));Assert.That(output,Is.EqualTo(new byte[]{97,98,99,100,0}));
        SqliteUtilities.Randomness(output);Assert.That(output,Is.Not.All.Zero);Assert.That(SqliteUtilities.Sleep(0),Is.Zero);
        var filename=new SqliteFilename("file:/tmp/a%20b?mode=ro&mode=rw&yes=on&n=42#ignored");Assert.That(filename.Database,Is.EqualTo("/tmp/a b"));Assert.That(filename.Parameter("mode"),Is.EqualTo("ro"));Assert.That(filename.Boolean("yes"),Is.True);Assert.That(filename.Int64("n"),Is.EqualTo(42));
        using var db=Database.Open(":memory:");db.SetLastInsertRowId(long.MaxValue);Assert.That(db.LastInsertRowId,Is.EqualTo(long.MaxValue));db.SetError(ResultCode.ConstraintUnique,"unique");Assert.That(db.ErrorCode,Is.EqualTo(ResultCode.Constraint));Assert.That(db.ExtendedErrorCode,Is.EqualTo(ResultCode.ConstraintUnique));
        var failure=Database.TryOpen("/not-a-pumadb-directory/absent.db");Assert.That(failure.Code,Is.EqualTo(ResultCode.CannotOpen));Assert.That(failure.Error!.Value.NativeError,Is.GreaterThan(0));
    }
    [Test]
    public void DisablingTriggersAndViewsKeepsTempSchemaBehavior()
    {
        using var db=Database.Open(":memory:");
        const string setup="CREATE TABLE t(x);CREATE TABLE log(x);CREATE TRIGGER tr AFTER INSERT ON t BEGIN INSERT INTO log VALUES(1);END;CREATE TEMP TRIGGER tt AFTER INSERT ON t BEGIN INSERT INTO log VALUES(2);END;CREATE TEMP VIEW tv AS SELECT * FROM log";
        db.Execute(setup);db.Configure(DatabaseSetting.Triggers,false);db.Configure(DatabaseSetting.Views,false);
        // trigger.c/sqlite3TriggersExist and select.c retain TEMP objects when these flags are off.
        db.Execute("INSERT INTO t VALUES(1)");Assert.That(db.Query("SELECT * FROM tv").Select(r=>r[0].Integer),Is.EqualTo(new long[]{2}));
    }
}
