using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static partial class FtsMergeBench
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Metrics{internal double ElapsedMs,FirstMs,P95Ms,MaxMs;internal long Checksum,WalBytes,IndexBytes,Steps,Segments;}
    [LibraryImport("pumadb_extensions_bench",EntryPoint="pumadb_fts_lookup_fixture",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int Fixture(string path,string sql);
    [LibraryImport("pumadb_extensions_bench",EntryPoint="pumadb_fts_merge",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int NativeRun(string path,string sql,int mode,int work,int count,int durability,out Metrics result);
    private sealed record Case(string Name,int Work=-1,int Mode=0,int Count=1,string Options="",bool Resume=false,int Durability=1,bool Automatic=false,bool Crisis=false,bool Optimize=false);
    internal static void Run(string root,string output)
    {
        const string contentless=",content='',contentless_delete=1";
        Case[] cases=[new("step-1"),new("step-16",-16),new("complete-16",-16,1),new("optimize",Optimize:true),new("step-none",Options:",detail=none"),new("step-column",Options:",detail=column"),
            new("step-tombstones",Options:contentless),new("resume-native",1,Resume:true),
            new("default-inserts-normal",Mode:2,Count:128,Options:contentless,Automatic:true),new("default-inserts-full",Mode:2,Count:128,Options:contentless,Automatic:true,Durability:2),
            new("crisis-inserts",Mode:2,Count:32,Options:contentless,Crisis:true)];
        string? only=Environment.GetEnvironmentVariable("PUMADB_FTS_MERGE_ONLY");List<object> measurements=[];
        bool diagnosticGc=Environment.GetEnvironmentVariable("PUMADB_FTS_MERGE_DIAGNOSTIC_GC")=="1";
        bool diagnosticIo=Environment.GetEnvironmentVariable("PUMADB_FTS_MERGE_DIAGNOSTIC_IO")=="1";
        int scale=int.TryParse(Environment.GetEnvironmentVariable("PUMADB_FTS_MERGE_SCALE"),out int requested)?Math.Clamp(requested,1,4):1;
        string directory=Path.Combine(Path.GetTempPath(),"puma-fts-merge-bench-"+Guid.NewGuid());Directory.CreateDirectory(directory);
        try
        {
            foreach(var selected in cases)
            {
                var test=selected.Mode==2?selected with{Count=selected.Count*scale}:selected;
                if(only is not null && !only.Split(',').Contains(test.Name))continue;
                string fixture=Path.Combine(directory,"fixture.db");Delete(fixture);
                var setup=new StringBuilder("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE t USING fts5(body,prefix='3'"+test.Options+");INSERT INTO t(t,rank) VALUES('automerge',0);INSERT INTO t(t,rank) VALUES('crisismerge',1000);INSERT INTO t(t,rank) VALUES('deletemerge',0);INSERT INTO t(t,rank) VALUES('pgsz',512);");
                for(int batch=0;batch<8;batch++)
                {setup.Append("BEGIN;");for(int i=1;i<=750;i++){int id=batch*750+i;setup.Append($"INSERT INTO t(rowid,body) VALUES({id},'common token{id} café group{id%47}');");}setup.Append("COMMIT;");}
                setup.Append("DELETE FROM t WHERE rowid%19=0;UPDATE t SET body='replacement common token'||rowid WHERE rowid%29=0;");
                if(test.Resume)setup.Append("INSERT INTO t(t,rank) VALUES('merge',-1);");
                if(test.Automatic)setup.Append("INSERT INTO t(t,rank) VALUES('automerge',4);INSERT INTO t(t,rank) VALUES('crisismerge',16);INSERT INTO t(t,rank) VALUES('deletemerge',10);");
                if(test.Crisis)setup.Append("INSERT INTO t(t,rank) VALUES('crisismerge',4);");
                if(Fixture(fixture,setup.ToString())!=0)throw new Exception("Merge fixture failed");
                string sql=test.Mode==2?"INSERT INTO t(rowid,body) VALUES(6000+?1,'common extra'||?1)":test.Optimize?"INSERT INTO t(t) VALUES('optimize')":"INSERT INTO t(t,rank) VALUES('merge',?1)";
                List<Metrics> native=[],managed=[];List<double> allocations=[],pauses=[];List<int[]> collections=[];List<object> samples=[];
                for(int run=-3;run<7;run++)
                {
                    Metrics n=default,m=default;long allocated=0;double pause=0;int[] gc=new int[3];object? ioSample=null;
                    void N(){string path=Path.Combine(directory,"native.db");File.Copy(fixture,path,true);try{int rc=NativeRun(path,sql,test.Mode,test.Work,test.Count,test.Durability,out n);if(rc!=0)throw new Exception("Native merge: "+rc);}finally{Delete(path);}}
                    void M()
                    {
                        string path=Path.Combine(directory,"managed.db");File.Copy(fixture,path,true);
                        try
                        {
                            var counter=diagnosticIo?new M15CountingVfs(PumaDB.Platform.PlatformVfs.Default,timeIo:true):null;
                            using var db=Database.Open(path,new(){Vfs=counter,Storage=new(){CachePages=483,Durability=test.Durability==1?Durability.Normal:Durability.Full,AutoCheckpointPages=0,CheckpointOnClose=false}});
                            if(db.TryCheckpoint(CheckpointMode.Truncate).Code!=ResultCode.Ok)throw new Exception("checkpoint");
                            using var statement=db.Prepare(sql).Statement??throw new Exception(db.LastError?.Message);
                            double[] times=new double[4096];
                            if(diagnosticGc){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
                            for(int g=0;g<gc.Length;g++)gc[g]=GC.CollectionCount(g);var beforePause=GC.GetTotalPauseDuration();
                            counter?.Reset();
                            long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                            for(int i=0;i<times.Length;i++)
                            {
                                long op=Stopwatch.GetTimestamp();if(statement.ParameterCount>0)statement.Bind(1,test.Mode==2?i+1:i==0?test.Work:Math.Abs(test.Work));
                                if(statement.Step()!=ResultCode.Done)throw new Exception(db.LastError?.Message);statement.Reset();times[i]=Stopwatch.GetElapsedTime(op).TotalMilliseconds;m.Steps=i+1;
                                if(test.Mode==1){m.Segments=db.Query("SELECT count(DISTINCT segid) FROM t_idx").Single()[0].Integer;if(m.Segments<=1)break;}
                                else if(i+1>=test.Count)break;
                            }
                            m.ElapsedMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;allocated=GC.GetAllocatedBytesForCurrentThread()-before;
                            pause=(GC.GetTotalPauseDuration()-beforePause).TotalMilliseconds;for(int g=0;g<gc.Length;g++)gc[g]=GC.CollectionCount(g)-gc[g];
                            if(counter is not null)ioSample=new{counts=(long[])counter.Counts.Clone(),directorySyncs=counter.DirectorySyncs,ioMs=1000.0*counter.IoTicks/Stopwatch.Frequency};
                            if(test.Mode==1 && m.Segments>1)throw new Exception("merge did not complete");
                            m.FirstMs=times[0];Array.Sort(times,0,(int)m.Steps);m.P95Ms=times[(m.Steps*95-1)/100];m.MaxMs=times[m.Steps-1];
                            m.WalBytes=File.Exists(path+"-wal")?new FileInfo(path+"-wal").Length:0;
                            m.Checksum=db.Query("SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH 'common OR replacement'").Single()[0].Integer;
                            m.IndexBytes=db.Query("SELECT coalesce(sum(length(block)),0) FROM t_data").Single()[0].Integer;
                            m.Segments=db.Query("SELECT count(DISTINCT segid) FROM t_idx").Single()[0].Integer;db.Execute("INSERT INTO t(t) VALUES('integrity-check')");
                        }
                        finally{Delete(path);}
                    }
                    if((run&1)==0){N();M();}else{M();N();}if(n.Checksum!=m.Checksum)throw new Exception("Merge checksum "+test.Name);
                    if(run>=0){native.Add(n);managed.Add(m);allocations.Add(allocated);pauses.Add(pause);collections.Add(gc);samples.Add(new{run,nativeFirst=(run&1)==0,native=Describe(n),managed=Describe(m),allocatedBytes=allocated,managedGc=new{collections=gc,pauseMs=pause},managedIo=ioSample});}
                }
                double nt=Median(native.Select(x=>x.ElapsedMs)),mt=Median(managed.Select(x=>x.ElapsedMs));
                Console.WriteLine($"fts5/{test.Name}: {mt/nt:F3}x ({mt:F3}/{nt:F3} ms), {Median(allocations):F0} B, steps {Median(managed.Select(x=>(double)x.Steps))}/{Median(native.Select(x=>(double)x.Steps))}");
                object Summary(List<Metrics> list)=>new{elapsedMs=Median(list.Select(x=>x.ElapsedMs)),firstMs=Median(list.Select(x=>x.FirstMs)),p95Ms=Median(list.Select(x=>x.P95Ms)),maxMs=Median(list.Select(x=>x.MaxMs)),walBytes=Median(list.Select(x=>(double)x.WalBytes)),indexBytes=Median(list.Select(x=>(double)x.IndexBytes)),steps=Median(list.Select(x=>(double)x.Steps)),segments=Median(list.Select(x=>(double)x.Segments))};
                measurements.Add(new{workload=test.Name,durability=test.Durability==1?"WAL/NORMAL":"WAL/FULL",sql,work=test.Work,mode=test.Mode,operations=test.Count,tableOptions=test.Options,native=Summary(native),managed=Summary(managed),allocatedBytes=Median(allocations),managedGc=new{collections=Enumerable.Range(0,3).Select(g=>Median(collections.Select(c=>(double)c[g]))).ToArray(),pauseMs=Median(pauses)},slowdown=mt/nt,checksum=managed[0].Checksum,samples});
            }
            var report=new{schemaVersion=1,kind="paired-fts5-merge",measuredAtUtc=DateTimeOffset.UtcNow,sqliteSourceId=EngineInfo.SqliteSourceId,managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(FtsMergeBench).Assembly.Location),nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/extensions/pumadb_extensions_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/extensions/libpumadb_extensions_bench.so" : "artifacts/native/extensions/libpumadb_extensions_bench.dylib"))),environment=new{os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")},method=new{warmups=3,repeats=7,diagnosticGcBeforeTiming=diagnosticGc,diagnosticIo,ioContract="Optional managed VFS counters and elapsed Read/Write/Sync/Truncate/DirectorySync time; not OS syscall or CPU profiling. Original uninstrumented controls remain separate.",operationScale=scale,fixture="Identical copies of native-generated 6000-row, eight-transaction WAL database; prefix=3, pgsz=512, updates/deletions, cache=483. Setup/copy/open/prepare/checkpoint/integrity excluded; bind/step/reset/commit included. Completion case includes segment-count checks. Native C timing; result checksum and each engine integrity verified. Step requests compare response latency: the old managed engine ignored page budgets and did more work. Page counts/layouts and completion steps may differ."},measurements};
            File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static object Describe(Metrics m)=>new{elapsedMs=m.ElapsedMs,firstMs=m.FirstMs,p95Ms=m.P95Ms,maxMs=m.MaxMs,checksum=m.Checksum,walBytes=m.WalBytes,indexBytes=m.IndexBytes,steps=m.Steps,segments=m.Segments};
    private static double Median(IEnumerable<double> values)=>values.Order().ElementAt(values.Count()/2);
    private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static void Delete(string path){foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
}
