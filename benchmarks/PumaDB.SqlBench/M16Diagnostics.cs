using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.BenchmarkFixtures;

internal static partial class M16Diagnostics
{
    internal static void Run(string root, string output)
    {
        bool executionSuite=Environment.GetEnvironmentVariable("PUMADB_M16_SUITE")=="execution";
        bool tailSuite=Environment.GetEnvironmentVariable("PUMADB_M16_SUITE")=="tail";
        string? only=Environment.GetEnvironmentVariable("PUMADB_M16_ONLY");
        var sizes=(Environment.GetEnvironmentVariable("PUMADB_M16_ROWS")??"1000").Split(',').Select(int.Parse);
        int width=int.Parse(Environment.GetEnvironmentVariable("PUMADB_M16_WIDTH")??"0");
        int cache=int.Parse(Environment.GetEnvironmentVariable("PUMADB_M16_CACHE")??"-2048");
        string encoding=Environment.GetEnvironmentVariable("PUMADB_M16_ENCODING")??"UTF-8";
        int textWidth=int.Parse(Environment.GetEnvironmentVariable("PUMADB_M16_TEXT_WIDTH")??"0");
        if(encoding is not ("UTF-8" or "UTF-16le" or "UTF-16be") || textWidth<0)throw new ArgumentException("Invalid text fixture");
        long budget=long.Parse(Environment.GetEnvironmentVariable("PUMADB_M16_BUDGET")??"16777216");
        int warmups=int.Parse(Environment.GetEnvironmentVariable("PUMADB_M16_WARMUPS")??"3");
        int prepareWarmups=int.Parse(Environment.GetEnvironmentVariable("PUMADB_M16_PREPARE_WARMUPS")??"0");
        bool jitInfo=Environment.GetEnvironmentVariable("PUMADB_M16_JIT_INFO")=="1";
        bool explain=Environment.GetEnvironmentVariable("PUMADB_M16_PLANS")=="1";
        List<object> measurements=[];
        foreach(int rows in sizes)
        {
            M16Native.Check(M16Native.Open(":memory:",out var native));
            try
            {
                M16Native.Exec(native,"PRAGMA encoding='"+encoding+"';"+(tailSuite?M16TailFixtures.Setup(rows):executionSuite?M16ExecutionFixtures.Setup(rows,width):M16Fixtures.Setup(rows,width)));
                if(textWidth>0)M16Native.Exec(native,"UPDATE t SET p='"+string.Concat(Enumerable.Repeat("aé𐀀",textWidth))+"'");
                M16Native.Exec(native,"PRAGMA cache_size="+cache);
                byte[] image=M16Native.Image(native);
                // The limit also bounds each private VFS file, including WAL.
                // Preserve the API's 64 MiB allowance for mutation histories;
                // wider images need at least their complete serialized length.
                int imageLimit=Math.Max(image.Length,64*1024*1024);
                using var db=Database.Deserialize(image,new(){QueryMemoryBytes=budget,Storage=new(){CachePages=512}},maximumBytes:imageLimit);
                // Historical controls predate Deserialize option transfer.
                // Preserve explicit live-cache normalization on both engines
                // instead of silently changing the accepted cache budgets.
                db.Execute("PRAGMA cache_size="+cache);
                if(db.Query("PRAGMA cache_size")[0][0].Integer!=cache)throw new Exception("Managed cache configuration");
                var cases=tailSuite?M16TailFixtures.Reads:executionSuite?M16ExecutionFixtures.Reads:M16Fixtures.Reads.Concat(new[]{("check-unaffected","UPDATE chk SET b=b+1 WHERE id=1"),
                    ("check-affected","UPDATE chk SET a=a+1 WHERE id=1"), ("update-control","UPDATE t SET v=v+1 WHERE id=1")}).ToArray();
                foreach(var (name,sql) in cases.Where(c=>only is null || only.Split(',').Contains(c.Item1)))
                {
                    using var statement=db.Prepare(sql).Statement??throw new Exception(db.LastError?.Message);
                    nint ns=M16Native.Prepare(native,sql);
                    try
                    {
                        int operations=rows>=100000?3:rows>=10000?10:50;
                        List<object> samples=[];List<double> mt=[],nt=[],mp=[],np=[],mf=[],nf=[];List<long> allocations=[],prepareAllocations=[];
                        M15Native.QueryMetrics coldNative=default,coldManaged=default;
                        M16Native.Check(M16Native.Query(ns,out coldNative),native);coldManaged=M15QueryDiagnostics.ManagedRun(statement);
                        if(coldNative.Hash!=coldManaged.Hash || coldNative.Rows!=coldManaged.Rows)throw new Exception("Cold parity: "+name);
                        for(int run=-warmups;run<7;run++)
                        {
                            double ntime=0,mtime=0,nfirst=0,mfirst=0;long bytes=0;ulong hash=0;long resultRows=0;
                            object? jit=null;
                            void Native(){M16Native.Check(M16Native.QueryBatch(ns,operations,out var m),native);ntime=m.Total;nfirst=m.First;hash=m.Hash;resultRows=m.Rows;}
                            void Managed()
                            {
                                long methods=0,il=0;TimeSpan compile=default,threadCompile=default;
                                if(jitInfo){methods=System.Runtime.JitInfo.GetCompiledMethodCount();il=System.Runtime.JitInfo.GetCompiledILBytes();compile=System.Runtime.JitInfo.GetCompilationTime();threadCompile=System.Runtime.JitInfo.GetCompilationTime(true);}
                                long before=GC.GetAllocatedBytesForCurrentThread();long started=Stopwatch.GetTimestamp();
                                for(int i=0;i<operations;i++){var m=M15QueryDiagnostics.ManagedRun(statement);mtime+=m.Total;mfirst+=m.First;if(m.Hash!=coldNative.Hash || m.Rows!=coldNative.Rows)throw new Exception("Parity: "+name);}
                                mtime=Stopwatch.GetElapsedTime(started).TotalMilliseconds;bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                                if(jitInfo)jit=new{methodsBefore=methods,compiledMethods=System.Runtime.JitInfo.GetCompiledMethodCount()-methods,compiledIlBytes=System.Runtime.JitInfo.GetCompiledILBytes()-il,processCompileMs=(System.Runtime.JitInfo.GetCompilationTime()-compile).TotalMilliseconds,currentThreadCompileMs=(System.Runtime.JitInfo.GetCompilationTime(true)-threadCompile).TotalMilliseconds};
                            }
                            if((run&1)==0){Native();Managed();}else{Managed();Native();}
                            if(hash!=coldNative.Hash || resultRows!=coldNative.Rows)throw new Exception("Native parity: "+name);
                            if(run>=0){mt.Add(mtime/operations);nt.Add(ntime/operations);mf.Add(mfirst/operations);nf.Add(nfirst/operations);allocations.Add(bytes/operations);samples.Add(new{run,nativeFirst=(run&1)==0,operations,nativeMs=ntime,managedMs=mtime,allocatedBytes=bytes,managedJit=jit});}
                        }
                        // Prepare/finalize is measured separately; both sides construct fresh statements.
                        for(int i=0;i<prepareWarmups;i++)
                        {
                            M16Native.Check(M16Native.Finalize(M16Native.Prepare(native,sql)));
                            using var s=db.Prepare(sql).Statement??throw new Exception(db.LastError?.Message);
                        }
                        for(int run=0;run<5;run++)
                        {
                            long nstart=Stopwatch.GetTimestamp();for(int i=0;i<100;i++)M16Native.Check(M16Native.Finalize(M16Native.Prepare(native,sql)));np.Add(Stopwatch.GetElapsedTime(nstart).TotalMilliseconds/100);
                            long before=GC.GetAllocatedBytesForCurrentThread();long mstart=Stopwatch.GetTimestamp();for(int i=0;i<100;i++){using var s=db.Prepare(sql).Statement??throw new Exception(db.LastError?.Message);}mp.Add(Stopwatch.GetElapsedTime(mstart).TotalMilliseconds/100);prepareAllocations.Add((GC.GetAllocatedBytesForCurrentThread()-before)/100);
                        }
                        // Untimed early-disposal/reset control; full-consumption timing remains above.
                        if(coldNative.Rows!=0){if(M16Native.Step(ns)!=100 || statement.Step()!=ResultCode.Row)throw new Exception("Early row: "+name);M16Native.Check(M16Native.Reset(ns));if(statement.Reset()!=ResultCode.Ok)throw new Exception("Early reset");}
                        long scans=statement.GetStatus(StatementStatus.FullScanSteps,true);
                        double managed=M15QueryDiagnostics.Median(mt),original=M15QueryDiagnostics.Median(nt);
                        measurements.Add(new{workload=name,sql,rows,width,encoding,textWidth,pageSize=4096,cacheKiB=cache<0?-cache:0,cacheSetting=cache,queryMemoryBytes=budget,managedImageFileLimit=imageLimit,
                            cold=new{nativeMs=coldNative.Total,managedMs=coldManaged.Total,nativeVmSteps=coldNative.Steps,nativeMemoryHighWaterBytes=coldNative.Peak},
                            native=new{elapsedMs=original,samplesMs=nt,firstRowMs=M15QueryDiagnostics.Median(nf),prepareMs=M15QueryDiagnostics.Median(np)},
                            managed=new{elapsedMs=managed,samplesMs=mt,firstRowMs=M15QueryDiagnostics.Median(mf),prepareMs=M15QueryDiagnostics.Median(mp),allocatedBytesPerOperation=allocations,prepareAllocatedBytes=prepareAllocations},
                            slowdown=managed/original,prepareSlowdown=M15QueryDiagnostics.Median(mp)/M15QueryDiagnostics.Median(np),
                            resultHash=coldNative.Hash,resultRows=coldNative.Rows,fullScanStepsIncludingWarmup=scans,
                            plans=explain?new{native=M16Native.Explain(native,sql),managed=statement.GetQueryPlan().Select(p=>p.Detail).ToArray()}:null,
                            workIncludingWarmup=new{sorts=statement.GetStatus(StatementStatus.Sorts),automaticIndexRows=statement.GetStatus(StatementStatus.AutomaticIndexRows),
                                spillBytes=statement.GetStatus(StatementStatus.SpillBytes),driverSteps=statement.GetStatus(StatementStatus.VmSteps)},samples});
                        Console.WriteLine($"{name}/{rows}/w{width}/b{budget}: {managed/original:F3}x, prepare {M15QueryDiagnostics.Median(mp)/M15QueryDiagnostics.Median(np):F3}x, {M15QueryDiagnostics.Median(allocations.Select(x=>(double)x)):F0} B/op");
                    }
                    finally{M16Native.Check(M16Native.Finalize(ns));}
                }
            }
            finally{M16Native.Check(M16Native.Close(native));}
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind="m16-read-work-diagnostics",sqliteSourceId=EngineInfo.SqliteSourceId,
            managedAssemblySha256=M15QueryDiagnostics.Hash(typeof(Database).Assembly.Location),harnessSha256=M15QueryDiagnostics.Hash(typeof(M16Diagnostics).Assembly.Location),
            nativeHelperSha256=M15QueryDiagnostics.Hash(M16Native.LibraryPath(root)),
            runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")??"default",
            warmups,prepareWarmups,jitInfo,explain,executionSuite,tailSuite,
            method=$"Identical native-generated in-memory images. Cold first execution reported separately; {warmups} warmups and 7 alternating batches; v2 integer raw-nanosecond batch timer, native C row loop and matching managed hashing; both batch totals include reset. Original v1 single-call millisecond samples remain separate. Prepared complete execution and fresh prepare/finalize reported separately, with {prepareWarmups} additional untimed prepares. Early reset checked outside timing. FullScanSteps includes warmups, cold and early reset; not native VM steps. Optional managedJit counters surround the query batch, outside its timing; process compilation includes background threads and does not measure time executing Tier0 code. In-memory writes exclude WAL durability; retained DML controls measure NORMAL/FULL separately. Longer warmups and instrumented JIT profiles are diagnostics, not replacements for the original three-warmup controls. New scenarios do not change the 448 denominator.",measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
}
