// The original schedule IDs and role/cut matrix are retained in specialist-selection.json.
extern alias Native;
using System.Data.Common;
using System.Diagnostics;
using System.Text.Json;
using PumaDB.SqliteParity;
using ReferenceConnection=Native::Microsoft.Data.Sqlite.SqliteConnection;
namespace PumaDB.SqliteParityTests;
internal sealed record SpecialistCase(string Id,string Kind,string Writer,string Reader,string Option);
[TestFixture,NonParallelizable,Category("SqliteParity"),Category("SqliteMac")]
internal sealed class MacSpecialistPorts
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var source=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/Upstream/specialist-selection.json")));
        foreach(var c in source.RootElement.GetProperty("cases").EnumerateArray())
        {var port=JsonSerializer.Deserialize<SpecialistCase>(c.GetRawText())!;yield return AdmissionLanes.Case(new TestCaseData(port),"SQLiteMac["+port.Id+"]");}
    }
    private string _folder=null!;private readonly List<SqlActor> _actors=[];
    private string PathFor(string name="main")=>Path.Combine(_folder,name+".db");
    [SetUp] public void Start(){Assert.That(OperatingSystem.IsMacOS() || OperatingSystem.IsWindows() || OperatingSystem.IsLinux(),Is.True,"Supported disk VFS qualification");_folder=Path.Combine(Path.GetTempPath(),"puma-parity-storage-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(_folder);}
    [TearDown] public void Stop(){foreach(var a in _actors)a.Dispose();_actors.Clear();try{Assert.That(Directory.EnumerateFiles(_folder).Sum(f=>new FileInfo(f).Length),Is.LessThanOrEqualTo(64L*1024*1024));}finally{Directory.Delete(_folder,true);}}
    private SqlActor Child(string engine,string name="main"){var a=new SqlActor(PathFor(name),engine);_actors.Add(a);return a;}
    private static DbConnection Open(string path,string engine)
    {
        DbConnection c=engine=="native"?new ReferenceConnection($"Data Source={path};Pooling=False;Default Timeout=0"):new ManagedConnection($"Data Source={path}");
        try{c.Open();Execute(c,"PRAGMA journal_mode=WAL;PRAGMA busy_timeout=0");return c;}catch{c.Dispose();throw;}
    }
    private static void Execute(DbConnection c,string sql){var r=Actor.Execute(c,sql);Assert.That(r.ErrorCode,Is.Zero,r.Error);}
    private static Cell[][] Rows(DbConnection c,string sql){var r=Actor.Execute(c,sql);Assert.That(r.ErrorCode,Is.Zero,r.Error);return r.Rows;}
    private static void Check(Cell[][] actual,params object?[][] expected)=>Compare.Rows(expected.Select(r=>r.Select(Cell.From).ToArray()).ToArray(),actual,"ordered");
    private static void Backup(DbConnection source,DbConnection destination)
    {if(source is ManagedConnection p)p.BackupDatabase((ManagedConnection)destination);else ((ReferenceConnection)source).BackupDatabase((ReferenceConnection)destination);}
    [TestCaseSource(nameof(Cases))]
    public void PreservesRequiredFailureTransitions(SpecialistCase port)
    {
        var clock=Stopwatch.StartNew();
        switch(port.Kind){case "checkpoint":Checkpoint(port);break;case "backup":LiveBackup(port);break;case "backup-in-use":BackupInUse(port);break;case "wal-crash":WalCrash(port);break;default:Assert.Fail("Excluded schedule must be explicitly registered in SkippedTests.json");break;}
        Assert.That(clock.Elapsed,Is.LessThan(TimeSpan.FromSeconds(20)));
    }
    private void Checkpoint(SpecialistCase port)
    {
        var a=Child(port.Writer);a.Success("PRAGMA wal_autocheckpoint=0;CREATE TABLE t1(a,b);INSERT INTO t1 VALUES(1,2)");var b=Child(port.Reader);
        Check(b.Success("BEGIN;SELECT * FROM t1"),[1L,2L]);a.Success("INSERT INTO t1 VALUES(3,4)");
        foreach(string mode in new[]{"PASSIVE","FULL"})
        {var row=a.Success("PRAGMA wal_checkpoint("+mode+")")[0];Assert.That(row[0],Is.EqualTo(Cell.From(mode=="FULL"?1L:0L)));long log=(long)row[1].ToValue(),done=(long)row[2].ToValue();Assert.That(done,Is.GreaterThanOrEqualTo(0).And.LessThan(log));Check(b.Success("SELECT * FROM t1"),[1L,2L]);}
        b.Success("COMMIT");var complete=a.Success("PRAGMA wal_checkpoint(FULL)")[0];Assert.That(complete[0],Is.EqualTo(Cell.From(0L)));Assert.That(complete[1],Is.EqualTo(complete[2]));
        Check(b.Success("SELECT * FROM t1 ORDER BY a"),[1L,2L],[3L,4L]);Check(a.Success("PRAGMA integrity_check"),["ok"]);
    }
    private void LiveBackup(SpecialistCase port)
    {
        Assert.That(port.Option,Is.EqualTo("wal/wal/wal"));
        using var source=Open(PathFor("source"),port.Writer);using var destination=Open(PathFor(),port.Writer);
        Execute(source,"CREATE TABLE t1(a,b);INSERT INTO t1 VALUES('I','II'),('III','IV')");Execute(destination,"CREATE TABLE t2(x,y);INSERT INTO t2 VALUES('1','2'),('3','4')");
        var observer=Child(port.Reader);Check(observer.Success("SELECT * FROM t2"),["1","2"],["3","4"]);
        Backup(source,destination);Check(Rows(destination,"SELECT * FROM t1"),["I","II"],["III","IV"]);Check(observer.Success("SELECT * FROM t1"),["I","II"],["III","IV"]);
        Check(observer.Success("PRAGMA journal_mode"),["wal"]);Check(observer.Success("PRAGMA integrity_check"),["ok"]);
        Execute(destination,"PRAGMA wal_checkpoint(TRUNCATE)");destination.Close();Check(observer.Success("SELECT * FROM t1"),["I","II"],["III","IV"]);
        observer.CloseGracefully();Assert.That(File.Exists(PathFor()+"-wal"),Is.False);
        using var reopened=Open(PathFor(),port.Writer);Check(Rows(reopened,"PRAGMA journal_mode"),["wal"]);
    }
    private void BackupInUse(SpecialistCase port)
    {
        using var source=Open(PathFor("source"),port.Writer);using var destination=Open(PathFor(),port.Writer);
        const string setup="CREATE TABLE t1(a,b);CREATE TABLE t2(a,b);INSERT INTO t2 VALUES(1,1),(2,2),(3,3)";Execute(source,setup);Execute(destination,setup);
        Execute(source,"DROP TABLE t2;INSERT INTO t1 VALUES(zeroblob(1000),zeroblob(1000));INSERT INTO t1 VALUES(CAST(replace(hex(zeroblob(500)),'0','x') AS BLOB),CAST(replace(hex(zeroblob(500)),'0','y') AS BLOB))");
        using var command=destination.CreateCommand();command.CommandText="SELECT * FROM t2";command.Prepare();
        using(var reader=command.ExecuteReader()){Assert.That(reader.Read(),Is.True);var failure=Assert.Catch<DbException>(()=>Backup(source,destination));Assert.That(Executor.Error(failure!,"execute").Primary,Is.EqualTo(port.Writer=="puma"?5:1));Assert.That(failure!.Message.ToLowerInvariant(),Does.Contain("destination database is in use"));Assert.That(reader.GetInt64(0),Is.EqualTo(1));}
        Backup(source,destination);var missing=Assert.Catch(()=>{using var r=command.ExecuteReader();r.Read();});Assert.That(missing!.Message,Does.Contain("no such table: t2"));
        Compare.Rows(Rows(source,"SELECT * FROM t1"),Rows(destination,"SELECT * FROM t1"),"ordered");Check(Rows(destination,"PRAGMA integrity_check"),["ok"]);
    }
    private void WalCrash(SpecialistCase port)
    {
        string[] parts=port.Option.Split('/');bool indexed=parts[0]=="indexed",committed=parts[1]=="AfterWalCommit";var writer=Child("puma");
        writer.Success("PRAGMA page_size=512;PRAGMA wal_autocheckpoint=0;CREATE TABLE t1(a"+(indexed?" PRIMARY KEY":"")+",b);"+(indexed?"INSERT INTO t1 VALUES(1,2),(3,4),(5,9)":"INSERT INTO t1 VALUES(1,1),(2,3),(3,6)"));
        long next=indexed?6:4;writer.KillAt($"INSERT INTO t1 VALUES({next},(SELECT sum(a) FROM t1)+{next})",committed?"commit-published":"frame-header-written");
        Assert.That(new FileInfo(PathFor()+"-wal").Length,Is.GreaterThan(32));foreach(string suffix in new[]{"","-wal"})File.Copy(PathFor()+suffix,PathFor("native")+suffix);
        using var actual=Open(PathFor(),"puma");using var native=Open(PathFor("native"),"native");
        foreach(var c in new[]{actual,native}){Check(Rows(c,"SELECT sum(a)==max(b) FROM t1"),[1L]);Check(Rows(c,"PRAGMA integrity_check"),["ok"]);Check(Rows(c,"PRAGMA journal_mode"),["wal"]);Check(Rows(c,"SELECT count(*) FROM t1"),[committed?4L:3L]);Execute(c,$"INSERT INTO t1 VALUES({next+1},(SELECT sum(a) FROM t1)+{next+1})");}
        Compare.Rows(Rows(native,"SELECT * FROM t1 ORDER BY a"),Rows(actual,"SELECT * FROM t1 ORDER BY a"),"ordered");
    }
}
internal sealed class SqlActor : IDisposable
{
    private readonly Process _process;private readonly Task<string> _errors;private bool _disposed;
    internal SqlActor(string path,string engine,int? pageSize=null)
    {
        string config=typeof(SqlActor).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyConfigurationAttribute),false)
            .Cast<System.Reflection.AssemblyConfigurationAttribute>().Single().Configuration;
        string worker=Path.Combine(TestContext.CurrentContext.TestDirectory,"worker/PumaDB.SqliteParityWorker.dll");
        if(!File.Exists(worker))worker=Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/Worker/bin",config,"net10.0/PumaDB.SqliteParityWorker.dll");
        var start=new ProcessStartInfo("dotnet"){RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,UseShellExecute=false};
        start.ArgumentList.Add(worker);start.ArgumentList.Add("actor");start.ArgumentList.Add(path);start.ArgumentList.Add(engine);start.Environment["DOTNET_GCHeapHardLimit"]="10000000";
        if (pageSize.HasValue) start.ArgumentList.Add(pageSize.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        _process=Process.Start(start)!;_errors=_process.StandardError.ReadToEndAsync();Assert.That(ReadLine(),Is.EqualTo("ready"));
    }
    private string ReadLine()
    {
        var task=_process.StandardOutput.ReadLineAsync();var clock=Stopwatch.StartNew();
        while(!task.Wait(10)){_process.Refresh();if(_process.WorkingSet64>512L*1024*1024||clock.Elapsed>TimeSpan.FromSeconds(15)){Dispose();throw new TimeoutException("Actor resource/deadline budget");}}
        return task.Result??throw new IOException("Actor exited: "+_errors.GetAwaiter().GetResult());
    }
    internal Cell[][] Success(string sql)=>Success(sql,false);
    internal Cell[][] Success(string sql,bool flushCache){_process.StandardInput.WriteLine(JsonSerializer.Serialize(new ActorRequest(sql,FlushCache:flushCache)));var reply=JsonSerializer.Deserialize<ActorReply>(ReadLine())!;Assert.That(reply.ErrorCode,Is.Zero,reply.Error);return reply.Rows;}
    internal void KillAt(string sql,string cut){_process.StandardInput.WriteLine(JsonSerializer.Serialize(new ActorRequest(sql,cut)));Assert.That(ReadLine(),Is.EqualTo("paused"),"Acknowledged WAL write boundary");_process.Kill(true);Assert.That(_process.WaitForExit(5000),Is.True);}
    internal void CloseGracefully(){if(_disposed||_process.HasExited)return;_process.StandardInput.Close();Assert.That(_process.WaitForExit(5000),Is.True);Assert.That(_process.ExitCode,Is.Zero,_errors.GetAwaiter().GetResult());}
    public void Dispose(){if(_disposed)return;_disposed=true;try{if(!_process.HasExited){_process.Kill(true);_process.WaitForExit(5000);}}finally{_process.Dispose();}}
}
