using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Storage;

string root=Directory.GetCurrentDirectory();while(!File.Exists(Path.Combine(root,"global.json"))) root=Directory.GetParent(root)?.FullName??throw new Exception("Run within the repository.");
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,(name,_,_)=>name switch
{
    "pumadb_parity_native"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/enabled/sqlite3.dll" : OperatingSystem.IsLinux() ? "artifacts/native/enabled/libsqlite3.so" : "artifacts/native/enabled/libsqlite3.dylib"))),
    "pumadb_m15_diagnostics"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/m15-diagnostics/pumadb_m15_diagnostics.dll" : OperatingSystem.IsLinux() ? "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.so" : "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.dylib"))),
    "pumadb_m16_diagnostics"=>NativeLibrary.Load(M16Native.LibraryPath(root)),
    "pumadb_extensions_bench"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/extensions/pumadb_extensions_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/extensions/libpumadb_extensions_bench.so" : "artifacts/native/extensions/libpumadb_extensions_bench.dylib"))),
    "pumadb_api_bench"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/api/pumadb_api_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/api/libpumadb_api_bench.so" : "artifacts/native/api/libpumadb_api_bench.dylib"))),
    "pumadb_sql_bench"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/sql/pumadb_sql_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/sql/libpumadb_sql_bench.so" : "artifacts/native/sql/libpumadb_sql_bench.dylib"))),
    "pumadb_query_bench"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/query/pumadb_query_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/query/libpumadb_query_bench.so" : "artifacts/native/query/libpumadb_query_bench.dylib"))),
    "pumadb_builtins_bench"=>NativeLibrary.Load(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/builtins/pumadb_builtins_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/builtins/libpumadb_builtins_bench.so" : "artifacts/native/builtins/libpumadb_builtins_bench.dylib"))),
    _=>0
});
if(args.Length>0 && args[0]=="--m17-source-diagnostics")
{M17SourceBench.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m16-diagnostics")
{M16Diagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m16-wal-diagnostics")
{M16WalDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m16-fts4-diagnostics")
{M16Fts4Diagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m15-query-diagnostics")
{M15QueryDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m17-maintenance-diagnostics")
{M15MaintenanceDiagnostics.Run(root,Path.GetFullPath(args[1]),richIndexes:true);return;}
if(args.Length>0 && args[0]=="--m15-maintenance-diagnostics")
{M15MaintenanceDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m15-extensions-diagnostics")
{M15ExtensionsDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m15-rtree-diagnostics")
{M15ExtensionsDiagnostics.RunRtree(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m19-rtree-diagnostics")
{M19RtreeDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m15-coverage-diagnostics")
{M15CoverageDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--m15-merge-diagnostics")
{M15MergeDiagnostics.Run(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--fts-merge")
{
    FtsMergeBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m11-fts-merge.json"));
    return;
}
if(args.Length>0 && args[0]=="--fts-lookup")
{
    FtsLookupBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m11-fts-lookup.json"));
    return;
}
if(args.Length>0 && args[0]=="--fts-maintenance")
{
    FtsMaintenanceBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m11-fts-maintenance.json"));
    return;
}
if(args.Length>0 && args[0]=="--fts-secure-maintenance")
{
    FtsMaintenanceBench.Run(root,Path.GetFullPath(args[1]),secureDelete:true);
    return;
}
if(args.Length>0 && args[0]=="--extensions")
{
    ExtensionsBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m11-extensions.json"));
    return;
}
if(args.Length>0 && args[0]=="--api")
{
    ApiBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m10-api.json"));
    return;
}
if(args.Length>0 && args[0]=="--m17-api-history")
{ApiBench.RunHistory(root,Path.GetFullPath(args[1]));return;}
if(args.Length>0 && args[0]=="--builtins")
{
    BuiltinsBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m9-builtins.json"));
    return;
}
if(args.Length>0 && args[0]=="--parity-functions")
{
    BuiltinsBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/parity-functions.json"),parityFeatures:true);
    return;
}
if(args.Length>0 && args[0]=="--parity-maintenance")
{
    ParityMaintenanceBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/parity-maintenance.json"));
    return;
}
if(args.Length>0 && args[0]=="--queries")
{
    QueryBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/m8-queries.json"));
    return;
}
if(args.Length>0 && args[0]=="--prepare")
{
    PrepareBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/prepare.json"));
    return;
}
if(args.Length>0 && args[0]=="--execution")
{
    ExecutionBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/execution.json"));
    return;
}
if(args.Length>0 && args[0] is "--dml" or "--dml-long")
{
    bool sustained = args[0] == "--dml-long";
    DmlBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,sustained ? "benchmarks/results/dml-long.json" : "benchmarks/results/dml.json"), sustained);
    return;
}
if(args.Length>0 && args[0]=="--maintenance")
{
    MaintenanceBench.Run(root,args.Length>1?Path.GetFullPath(args[1]):Path.Combine(root,"benchmarks/results/maintenance.json"));
    return;
}
string directory=Path.Combine(Path.GetTempPath(),"pumadb-sql-bench-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
string fullFixture=Path.Combine(directory,"seed.db"),emptyFixture=Path.Combine(directory,"empty.db");
var measurements=new List<object>();
try
{
    CheckNative(Native.Fixture(fullFixture,1000));CheckNative(Native.Fixture(emptyFixture,0));
    foreach(var test in new[]
    {
        new Workload("prepare_finalize",2500,Durability.Normal,0,false),
        new Workload("prepared_primary_key_lookup",10000,Durability.Normal,1000,false),
        new Workload("batched_insert",1000,Durability.Normal,0,true),
        new Workload("batched_insert",1000,Durability.Full,0,true),
        new Workload("single_insert_commits",100,Durability.Normal,0,false),
        new Workload("single_insert_commits",100,Durability.Full,0,false)
    })
    {
        var pairs=new List<object>();var nativeTimes=new List<double>();var managedTimes=new List<double>();var allocated=new List<long>();
        for(int run=-4;run<7;run++)
        {
            string np=Path.Combine(directory,$"n-{test.Name}-{test.Mode}-{run}.db"),mp=Path.Combine(directory,$"m-{test.Name}-{test.Mode}-{run}.db");
            File.Copy(test.Rows==0?emptyFixture:fullFixture,np);File.Copy(test.Rows==0?emptyFixture:fullFixture,mp);
            double nativeMs=0,managedMs=0;long allocation=0;int[] collections=[];
            if((run&1)==0) {NativeRun();ManagedRun();} else {ManagedRun();NativeRun();}
            if(run>=0)
            {
                nativeTimes.Add(nativeMs);managedTimes.Add(managedMs);allocated.Add(allocation);
                pairs.Add(new {run,nativeFirst=(run&1)==0,nativeMs,managedMs,slowdown=managedMs/nativeMs,managedAllocatedBytes=allocation,gcCollections=collections});
            }
            void NativeRun()
            {
                nint handle=Native.Open(np,(int)test.Mode);if(handle==0) throw new Exception("Native open failed.");
                try
                {
                    if(test.Name!="prepare_finalize") CheckNative(Native.PrepareWorkload(handle,test.Rows==0?0:1),handle);
                    if(test.Rows!=0) CheckNative(Native.Exec(handle,"BEGIN"),handle);
                    long checksum=0;var watch=Stopwatch.StartNew();
                    int result=test.Name=="prepare_finalize"?Native.Prepares(handle,test.Count):test.Rows!=0?Native.Lookup(handle,test.Count,test.Rows,out checksum):Native.Insert(handle,test.Count,test.Batched?1:0);
                    watch.Stop();CheckNative(result,handle);nativeMs=watch.Elapsed.TotalMilliseconds;
                    if(test.Rows!=0) {if(checksum!=ExpectedLookup(test.Count,test.Rows)) throw new Exception("Native lookup checksum mismatch.");CheckNative(Native.Exec(handle,"ROLLBACK"),handle);}
                    int expected=test.Rows!=0?test.Rows:test.Name=="prepare_finalize"?0:test.Count;
                    CheckNative(Native.Verify(handle,expected,3L*expected*(expected+1)/2),handle);
                }
                finally {CheckNative(Native.Close(handle));}
            }
            void ManagedRun()
            {
                using(var db=Database.Open(mp,new(){Storage=new(){Durability=test.Mode,AutoCheckpointPages=0,CheckpointOnClose=false,CachePages=128}}))
                {
                    using var statement=test.Name=="prepare_finalize"?null:Prepared(db,test.Rows==0?"INSERT INTO t(id,value) VALUES(?1,?2)":"SELECT value FROM t WHERE id=?1");
                    if(test.Rows!=0) db.Execute("BEGIN");
                    int[] beforeGc=GcCounts();long before=GC.GetAllocatedBytesForCurrentThread();var watch=Stopwatch.StartNew();long checksum=0;
                    if(test.Name=="prepare_finalize")
                    {
                        for(int i=0;i<test.Count;i++) {using var prepared=Prepared(db,"SELECT ?1+?2*3");if(prepared.ParameterCount!=2) throw new Exception("Managed parameter mismatch.");}
                    }
                    else if(test.Rows!=0)
                    {
                        for(int i=0;i<test.Count;i++) {Check(statement!.Bind(1,1L+(i*7919)%test.Rows));Check(statement.Step(),ResultCode.Row);checksum+=statement.GetInt64(0);Check(statement.Step(),ResultCode.Done);Check(statement.Reset());}
                    }
                    else
                    {
                        if(test.Batched) db.Execute("BEGIN");
                        for(int i=1;i<=test.Count;i++) {Check(statement!.Bind(1,i));Check(statement.Bind(2,i*3));Check(statement.Step(),ResultCode.Done);Check(statement.Reset());}
                        if(test.Batched) db.Execute("COMMIT");
                    }
                    watch.Stop();managedMs=watch.Elapsed.TotalMilliseconds;allocation=GC.GetAllocatedBytesForCurrentThread()-before;collections=GcCounts().Zip(beforeGc,(after,prior)=>after-prior).ToArray();
                    if(test.Rows!=0) {if(checksum!=ExpectedLookup(test.Count,test.Rows)) throw new Exception("Managed lookup checksum mismatch.");db.Execute("ROLLBACK");}
                }
                // Sequential engine handoff avoids unsupported mixed-process lock registries.
                nint verify=Native.Open(mp,(int)test.Mode);if(verify==0) throw new Exception("Native could not reopen managed result.");
                try {int expected=test.Rows!=0?test.Rows:test.Name=="prepare_finalize"?0:test.Count;CheckNative(Native.Verify(verify,expected,3L*expected*(expected+1)/2),verify);}
                finally {CheckNative(Native.Close(verify));}
            }
        }
        double nativeMedian=Median(nativeTimes),managedMedian=Median(managedTimes);
        Console.WriteLine($"{test.Name} {test.Mode}: {managedMedian/nativeMedian:F3}x; native {nativeMedian:F3} ms; managed {managedMedian:F3} ms; {Median(allocated.Select(x=>(double)x).ToList())/test.Count:F0} B/op");
        measurements.Add(new {workload=test.Name,durability=test.Mode.ToString().ToUpperInvariant(),operationsPerRepeat=test.Count,seedRows=test.Rows,explicitReadTransaction=test.Rows!=0,batchedTransaction=test.Batched,status="measured",native=new{elapsedMs=nativeMedian,samplesMs=nativeTimes},managed=new{elapsedMs=managedMedian,samplesMs=managedTimes,allocatedBytesPerRepeat=allocated},slowdown=managedMedian/nativeMedian,pairs});
    }
    const string tokenizeSql="SELECT id,value FROM t WHERE id=?1 AND value BETWEEN ?2 AND ?3 ORDER BY value DESC LIMIT 10";
    for(int i=0;i<1000;i++) _=SqlTokenizer.Tokenize(tokenizeSql);
    long tokenizeBefore=GC.GetAllocatedBytesForCurrentThread();var tokenizeWatch=Stopwatch.StartNew();for(int i=0;i<10000;i++) _=SqlTokenizer.Tokenize(tokenizeSql);tokenizeWatch.Stop();long tokenizeAllocation=GC.GetAllocatedBytesForCurrentThread()-tokenizeBefore;
    string output=args.Length==0?Path.Combine(root,"benchmarks/results/m6-sql.json"):Path.GetFullPath(args[0]);Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    var report=new
    {
        schemaVersion=1,kind="paired-managed-sql",measuredAtUtc=DateTimeOffset.UtcNow,sqliteVersion="3.54.0",managedRevision="working-tree",managedSourceSha256=SourceHash(root),
        managedAssemblySha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(Database).Assembly.Location))).ToLowerInvariant(),
        environment=new{os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,processors=Environment.ProcessorCount,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")??"default",serverGc=GCSettings.IsServerGC,cpu=OperatingSystem.IsWindows()?Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER"):OperatingSystem.IsLinux() ? File.ReadLines("/proc/cpuinfo").FirstOrDefault(line => line.StartsWith("model name")) : Command("/usr/sbin/sysctl","-n","machdep.cpu.brand_string"),nativeBuild=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"artifacts/native/sql/metadata.json"))).RootElement.Clone()},
        fixture=new{description="Native-created WAL database, table t(id INTEGER PRIMARY KEY,value INTEGER NOT NULL); identical copied inputs; value=id*3",pageSize=4096,cachePages=128,mmapBytes=0,autocheckpointPages=0,threads=1,seedRows=1000},
        method=new{slowdownFormula="managed.elapsedMs/native.elapsedMs",timing="four full warmups then seven alternating paired repetitions; medians; no concurrent timings; setup/open/close/checks excluded",nativeBoundary="one P/Invoke per batch into pinned original sqlite3_prepare/bind/step/reset/finalize SQL API; no host wrapper per operation",managedBoundary="public Database/Statement API; prepared statements created outside lookup/write timing; BEGIN/COMMIT included for batched inserts",verification="Checksums and native count/sum/integrity_check after each native or managed result; sequential engine handoff",durability="NORMAL/FULL use local host WAL; automatic and close checkpoints disabled; FULL padding and synchronization unchanged",limitations="Initial managed SQL path only; lookup uses INTEGER PRIMARY KEY seek; no planner-wide or full SQL-language performance claim; managed allocated bytes omit unmanaged allocation"},
        measurements,tokenizerDiagnostic=new{sql=tokenizeSql,operations=10000,managedElapsedMs=tokenizeWatch.Elapsed.TotalMilliseconds,managedAllocatedBytes=tokenizeAllocation,slowdown=(double?)null,reason="Native tokenizer has no exported equivalent; diagnostic is not a slowdown ratio"}
    };
    File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");Console.WriteLine(output);
}
finally {Directory.Delete(directory,true);}

static Statement Prepared(Database db,string sql){var prepared=db.Prepare(sql);if(prepared.Code!=ResultCode.Ok || prepared.Statement is null) throw new Exception($"Prepare {prepared.Code}: {db.LastError?.Message}");return prepared.Statement;}
static void Check(ResultCode actual,ResultCode expected=ResultCode.Ok){if(actual!=expected) throw new Exception($"Managed {actual}; expected {expected}");}
static void CheckNative(int result,nint handle=0){if(result!=0) throw new Exception($"Native {result}: {(handle==0?"":Marshal.PtrToStringUTF8(Native.Error(handle)))}");}
static long ExpectedLookup(int count,int rows){long sum=0;for(int i=0;i<count;i++) sum+=3L*(1+(i*7919)%rows);return sum;}
static int[] GcCounts()=>[GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];
static double Median(List<double> values)=>values.Order().ElementAt(values.Count/2);
static string SourceHash(string root){using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);foreach(string path in Directory.EnumerateFiles(Path.Combine(root,"src/PumaDB"),"*.cs",SearchOption.AllDirectories).Where(p=>!p.Replace('\\','/').Contains("/obj/")&&!p.Replace('\\','/').Contains("/bin/")).Order()){hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root,path).Replace('\\','/')));hash.AppendData(File.ReadAllBytes(path));}return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();}
static string Command(string executable,params string[] args){var info=new ProcessStartInfo(executable){RedirectStandardOutput=true};foreach(string arg in args)info.ArgumentList.Add(arg);using var process=Process.Start(info)!;string value=process.StandardOutput.ReadToEnd();process.WaitForExit();return value.Trim();}
internal sealed record Workload(string Name,int Count,Durability Mode,int Rows,bool Batched);
internal static partial class Native
{
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_open",StringMarshalling=StringMarshalling.Utf8)]internal static partial nint Open(string path,int mode);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_close")]internal static partial int Close(nint handle);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_error")]internal static partial nint Error(nint handle);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_exec",StringMarshalling=StringMarshalling.Utf8)]internal static partial int Exec(nint handle,string sql);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_prepare_workload")]internal static partial int PrepareWorkload(nint handle,int lookup);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_lookup")]internal static partial int Lookup(nint handle,int count,int rows,out long sum);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_insert")]internal static partial int Insert(nint handle,int count,int batched);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_prepares")]internal static partial int Prepares(nint handle,int count);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_verify")]internal static partial int Verify(nint handle,int count,long sum);
    [LibraryImport("pumadb_sql_bench",EntryPoint="pumadb_sql_fixture",StringMarshalling=StringMarshalling.Utf8)]internal static partial int Fixture(string path,int rows);
}
