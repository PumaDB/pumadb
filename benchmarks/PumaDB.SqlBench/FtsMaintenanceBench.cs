using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static partial class FtsMaintenanceBench
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Metrics
    {
        internal double ElapsedMs, P50Ms, P95Ms, MaxMs;
        internal long Checksum, WalBytes, IndexBytes, Segments, TombstoneBytes;
    }
    [LibraryImport("pumadb_extensions_bench",EntryPoint="pumadb_fts_maintenance",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int NativeRun(string path,string setup,string sql,string verify,int count,int durability,int single,out Metrics result);
    private sealed record Case(string Name,string Sql,int Count=96,bool Single=true,int Durability=0,string Options="",bool DeleteMerge=false);
    internal static void Run(string root,string output,bool secureDelete=false)
    {
        const int rows=2000;
        const string update="UPDATE t SET body='replacement café database engine token'||?1 WHERE rowid=?1";
        const string verify="SELECT (SELECT coalesce(sum(rowid),0) FROM t)+(SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH 'replacement')*3+(SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH 'database')*5+(SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH 'trans*')*7";
        Case[] cases=[new("delete-batch","DELETE FROM t WHERE rowid=?1",500,false),new("update-batch",update,500,false),new("insert-commits","INSERT INTO t(rowid,body) VALUES(2000+?1,'replacement café database engine transaction')"),new("update-commits",update),new("delete-commits","DELETE FROM t WHERE rowid=?1"),
            new("delete-threshold","DELETE FROM t WHERE rowid=?1",500,false,DeleteMerge:true),new("detail-none",update,Options:",detail=none"),new("detail-column",update,Options:",detail=column"),
            new("wal-update-batch",update,250,false,1),new("wal-update-commits",update,30,true,1),new("wal-update-batch",update,250,false,2),new("wal-update-commits",update,30,true,2)];
        if(secureDelete)cases=[new("secure-delete-batch","DELETE FROM t WHERE rowid=?1",128,false),
            new("secure-update-batch",update,128,false),new("secure-delete-commits","DELETE FROM t WHERE rowid=?1",24),
            new("secure-update-commits",update,24),new("secure-wal-delete-batch","DELETE FROM t WHERE rowid=?1",64,false,1),
            new("secure-wal-update-commits",update,12,true,1),new("secure-wal-delete-batch","DELETE FROM t WHERE rowid=?1",64,false,2),
            new("secure-wal-update-commits",update,12,true,2)];
        int scale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_FTS_MAINTENANCE_SCALE"),out var requestedScale)?requestedScale:1;
        if(scale is <1 or >4)throw new ArgumentOutOfRangeException(nameof(scale));
        bool collectBeforeTiming=Environment.GetEnvironmentVariable("PUMADB_FTS_DIAGNOSTIC_GC")=="1";
        bool memoryInfo=Environment.GetEnvironmentVariable("PUMADB_FTS_MEMORY_INFO")=="1";
        string? only=Environment.GetEnvironmentVariable("PUMADB_FTS_MAINTENANCE_ONLY");List<object> measurements=[];
        string directory=Path.Combine(Path.GetTempPath(),"pumadb-fts-maintenance-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        try
        {
            foreach(var original in cases)
            {
                var test=scale==1?original:original with{Count=checked(original.Count*scale)};
                if(only is not null && !only.Split(',').Contains(test.Name))continue;
                var setup=new StringBuilder("PRAGMA cache_size=483;CREATE VIRTUAL TABLE t USING fts5(body,"+(secureDelete?"":"content='',contentless_delete=1,")+"prefix='2 3'"+test.Options+");INSERT INTO t(t,rank) VALUES('automerge',"+(test.DeleteMerge?"4":"0")+");INSERT INTO t(t,rank) VALUES('crisismerge',1000);INSERT INTO t(t,rank) VALUES('deletemerge',"+(test.DeleteMerge?"10":"0")+");"+(secureDelete?"INSERT INTO t(t,rank) VALUES('secure-delete',1);":"")+"BEGIN;");
                for(int i=1;i<=rows;i++)setup.Append($"INSERT INTO t(rowid,body) VALUES({i},'database engine transaction café group{i%47} token{i}');");setup.Append("COMMIT;");
                List<object> samples=[];List<Metrics> native=[],managed=[];List<long> allocations=[];List<double> pauses=[];List<int[]> collections=[];
                for(int run=-3;run<7;run++)
                {
                    Metrics n=default,m=default;long allocated=0;double pauseMs=0;int[] gc=[];
                    object? storageBefore=null,storageAfter=null;
                    void N()
                    {
                        string path=test.Durability==0?":memory:":Path.Combine(directory,"native.db");
                        try{int rc=NativeRun(path,setup.ToString(),test.Sql,verify,test.Count,test.Durability,test.Single?1:0,out n);if(rc!=0)throw new Exception("Native maintenance: "+rc);}finally{Delete(path);}
                    }
                    void M()
                    {
                        string path=test.Durability==0?":memory:":Path.Combine(directory,"managed.db");
                        try
                        {
                            using var db=Database.Open(path,new(){Storage=new(){CachePages=483,Durability=test.Durability==1?Durability.Normal:Durability.Full,AutoCheckpointPages=0,CheckpointOnClose=false}});db.Execute(setup.ToString());
                            if(test.Durability!=0 && db.TryCheckpoint(CheckpointMode.Truncate).Code!=ResultCode.Ok)throw new Exception("checkpoint");
                            if(!test.Single)db.Execute("BEGIN");using var statement=db.Prepare(test.Sql).Statement??throw new Exception(db.LastError?.Message);
                            double[] times=new double[test.Count];
                            if(memoryInfo)storageBefore=M15ExtensionsDiagnostics.PrivateStorageState(db);
                            if(collectBeforeTiming){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
                            int[] beforeGc=[GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];var beforePause=GC.GetTotalPauseDuration();
                            long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                            for(int i=0;i<test.Count;i++)
                            {
                                long op=Stopwatch.GetTimestamp();statement.Bind(1,i+1);if(statement.Step()!=ResultCode.Done)throw new Exception(db.LastError?.Message);statement.Reset();times[i]=Stopwatch.GetElapsedTime(op).TotalMilliseconds;
                            }
                            if(!test.Single)db.Execute("COMMIT");m.ElapsedMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;allocated=GC.GetAllocatedBytesForCurrentThread()-before;pauseMs=(GC.GetTotalPauseDuration()-beforePause).TotalMilliseconds;gc=[GC.CollectionCount(0)-beforeGc[0],GC.CollectionCount(1)-beforeGc[1],GC.CollectionCount(2)-beforeGc[2]];Array.Sort(times);m.P50Ms=times[times.Length/2];m.P95Ms=times[(times.Length*95-1)/100];m.MaxMs=times[^1];
                            if(memoryInfo)storageAfter=M15ExtensionsDiagnostics.PrivateStorageState(db);
                            m.WalBytes=test.Durability==0?0:new FileInfo(path+"-wal").Length;
                            m.Checksum=db.Query(verify).Single()[0].ToInteger();
                            m.IndexBytes=db.Query("SELECT coalesce(sum(length(block)),0) FROM t_data").Single()[0].ToInteger();
                            m.Segments=db.Query("SELECT count(DISTINCT segid) FROM t_idx").Single()[0].ToInteger();
                            m.TombstoneBytes=db.Query("SELECT coalesce(sum(length(block)),0) FROM t_data WHERE id>=9007199254740992").Single()[0].ToInteger();
                        }
                        finally{Delete(path);}
                    }
                    if((run&1)==0){N();M();}else{M();N();}
                    if(n.Checksum!=m.Checksum)throw new Exception($"Maintenance state mismatch {test.Name}: {n.Checksum}/{m.Checksum}");
                    if(run>=0){native.Add(n);managed.Add(m);allocations.Add(allocated);pauses.Add(pauseMs);collections.Add(gc);samples.Add(new{run,nativeFirst=(run&1)==0,native=Describe(n),managed=Describe(m),allocatedBytes=allocated,managedGcCollections=gc,managedGcPauseMs=pauseMs,storageBefore,storageAfter,slowdown=m.ElapsedMs/n.ElapsedMs});}
                }
                double nt=Median(native.Select(m=>m.ElapsedMs)),mt=Median(managed.Select(m=>m.ElapsedMs));string mode=test.Durability==0?"memory":test.Durability==1?"WAL/NORMAL":"WAL/FULL";
                Console.WriteLine($"{test.Name}/{mode}: {mt/nt:F3}x ({mt:F3}/{nt:F3} ms), {Median(allocations.Select(a=>(double)a))/test.Count:F0} B/op");
                object Summary(List<Metrics> values)=>new{elapsedMs=Median(values.Select(m=>m.ElapsedMs)),p50Ms=Median(values.Select(m=>m.P50Ms)),p95Ms=Median(values.Select(m=>m.P95Ms)),maxMs=Median(values.Select(m=>m.MaxMs)),walBytes=Median(values.Select(m=>(double)m.WalBytes)),indexBytes=Median(values.Select(m=>(double)m.IndexBytes)),segments=Median(values.Select(m=>(double)m.Segments)),tombstoneBytes=Median(values.Select(m=>(double)m.TombstoneBytes))};
                measurements.Add(new{workload=test.Name,durability=mode,operationsPerRepeat=test.Count,singleCommit=test.Single,tableOptions=test.Options,deleteMerge=test.DeleteMerge,sql=test.Sql,verificationSql=verify,native=Summary(native),managed=Summary(managed),slowdown=mt/nt,allocatedBytesPerOperation=Median(allocations.Select(a=>(double)a))/test.Count,managedGc=new{pauseMs=Median(pauses),collections=Enumerable.Range(0,3).Select(g=>Median(collections.Select(c=>(double)c[g]))).ToArray()},checksum=managed[0].Checksum,samples});
            }
            var report=new{schemaVersion=1,kind=secureDelete?"fts5-secure-maintenance":"fts5-contentless-maintenance",measuredAtUtc=DateTimeOffset.UtcNow,sqliteSourceId=EngineInfo.SqliteSourceId,managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(FtsMaintenanceBench).Assembly.Location),nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/extensions/pumadb_extensions_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/extensions/libpumadb_extensions_bench.so" : "artifacts/native/extensions/libpumadb_extensions_bench.dylib"))),environment=new{os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")},method=new{rows,scale,secureDelete,collectBeforeTiming,warmups=3,repeats=7,slowdownFormula="managed elapsed / native elapsed",details="Identical SQL and 483-page caches. Setup/open/prepare/checkpoint/verification excluded; bind/step/reset and COMMIT included. Timers per operation in both engines; latency excludes final COMMIT for batch cases. WAL truncated before timing; final WAL bytes include header/frames. Native runs inside C. Merges disabled except delete-threshold (automerge=4, deletemerge=10); crisismerge=1000. Final MATCH/rowid checksum verified."},measurements};
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static object Describe(Metrics m)=>new{elapsedMs=m.ElapsedMs,p50Ms=m.P50Ms,p95Ms=m.P95Ms,maxMs=m.MaxMs,checksum=m.Checksum,walBytes=m.WalBytes,indexBytes=m.IndexBytes,segments=m.Segments,tombstoneBytes=m.TombstoneBytes};
    private static double Median(IEnumerable<double> values)=>values.Order().ElementAt(values.Count()/2);
    private static void Delete(string path){if(path!=":memory:")foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
