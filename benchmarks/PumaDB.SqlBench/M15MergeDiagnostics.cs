using System.Diagnostics;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;

internal static class M15MergeDiagnostics
{
    private sealed record Case(string Name,int Work,bool Complete=false,bool Optimize=false,bool NativeResume=false,bool ProbeSteps=true);
    private sealed record Step(double Ms,long RequestedPages,long? OutputLeafDelta,long? OutputBytesDelta,long[] Io,long? Allocated,double GcPause);
    private sealed record Sample(double Ms,double WithProbes,List<Step> Steps,long? Allocated,long Checksum,long OutputLeaves,long OutputBytes);
    internal static void Run(string root,string output)
    {
        string directory=Path.Combine(Path.GetTempPath(),"puma-m15-merge-"+Guid.NewGuid());Directory.CreateDirectory(directory);List<object> measurements=[];
        try
        {
            string fixture=Path.Combine(directory,"seed.db");M15Native.Check(M15Native.Open(fixture,out var db));
            try
            {
                M15Native.Exec(db,"PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts5(a,prefix='3');INSERT INTO f(f,rank) VALUES('automerge',0);INSERT INTO f(f,rank) VALUES('crisismerge',1000);INSERT INTO f(f,rank) VALUES('pgsz',512)");
                for(int batch=0;batch<8;batch++)M15Native.Exec(db,$"WITH RECURSIVE s(x) AS(VALUES({batch*750+1}) UNION ALL SELECT x+1 FROM s WHERE x<{(batch+1)*750}) INSERT INTO f(rowid,a) SELECT x,'common alpha token'||x||' group'||(x%47) FROM s");
                M15Native.Exec(db,"DELETE FROM f WHERE rowid%19=0;UPDATE f SET a='replacement common token'||rowid WHERE rowid%29=0");
            }
            finally{M15Native.Check(M15Native.Close(db));}
            foreach(var test in new[]{new Case("request1",1),new Case("request16",16),new Case("complete16",16,true),new Case("complete16_no_geometry_probes",16,true,ProbeSteps:false),new Case("optimize",0,Optimize:true),new Case("native_resume",16,true,NativeResume:true)})
            {
                List<object> samples=[];List<double> nt=[],mt=[],nsteps=[],msteps=[];List<long> alloc=[];
                for(int run=-2;run<7;run++)
                {
                    string np=Path.Combine(directory,"n.db"),mp=Path.Combine(directory,"m.db");File.Copy(fixture,np,true);
                    if(test.NativeResume)
                    {
                        M15Native.Check(M15Native.Open(np,out db));
                        try
                        {
                            long maximum=M15Native.Scalar(db,"SELECT max(segid) FROM f_idx");
                            M15Native.Exec(db,"INSERT INTO f(f,rank) VALUES('merge',-1)");
                            if(M15Native.Scalar(db,"SELECT max(segid) FROM f_idx")<=maximum)
                                throw new Exception("Native resume fixture must allocate the highest segment id");
                        }
                        finally{M15Native.Check(M15Native.Close(db));}
                    }
                    File.Copy(np,mp,true);Sample n,m;
                    if((run&1)==0){n=Measure(np,test,false);m=Measure(mp,test,true);}else{m=Measure(mp,test,true);n=Measure(np,test,false);}
                    if(n.Checksum!=m.Checksum)throw new Exception("Merge state parity: "+test.Name);
                    if(run>=0){nt.Add(n.Ms);mt.Add(m.Ms);nsteps.AddRange(n.Steps.Select(s=>s.Ms));msteps.AddRange(m.Steps.Select(s=>s.Ms));alloc.Add(m.Allocated!.Value);samples.Add(new{run,native=n,managed=m});}
                    foreach(string path in new[]{np,mp})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);
                }
                double ntime=M15ExtensionsDiagnostics.Median(nt),mtime=M15ExtensionsDiagnostics.Median(mt);
                measurements.Add(new{workload=test.Name,requestedPages=test.Work,completion=test.Complete || test.Optimize,geometryProbesBetweenSteps=test.ProbeSteps,durability="WAL/NORMAL",native=new{elapsedMs=ntime,samplesMs=nt,p50StepMs=Q(nsteps,.5),p95StepMs=Q(nsteps,.95),p99StepMs=Q(nsteps,.99)},managed=new{elapsedMs=mtime,samplesMs=mt,allocatedBytes=alloc.Order().ElementAt(3),p50StepMs=Q(msteps,.5),p95StepMs=Q(msteps,.95),p99StepMs=Q(msteps,.99)},slowdown=mtime/ntime,samples});
                Console.WriteLine($"{test.Name}: {mtime/ntime:F3}x ({mtime:F4}/{ntime:F4} ms)");
            }
            M15ExtensionsDiagnostics.Write(root,output,"m15-merge-work-diagnostics",measurements,"2 warmups/7 alternating pairs. Identical native 6000-row/eight-batch fixtures; pgsz=512, prefix=3, updates/deletions. Native query command loop in C, both engines' step/reset command timing retained separately from untimed progress probes. elapsedMs sums timed merge commands; WithProbes includes SQL geometry/count probes and instrumentation. The no_geometry_probes control omits between-step output scans to expose cache/GC perturbation; only its final output totals are measured, with per-step output deltas null. Native allocation is unmeasured (null; early C10 reports used zero as a sentinel). Native-started resume pre-applies one native -1 request. Per-step output leaf/encoded-byte deltas count newly introduced output segment IDs; native-resume output growth uses the fixture's newly allocated highest segment id, including its initial high-water. VFS counts are calls/requested bytes, not physical disk work; indices: read calls, read bytes, write calls, write bytes, sync calls, full-sync calls, WAL bytes, truncates. Whole-term overshoot is explicit, completion/optimize endpoints separate. GC collected before managed timing; these diagnostics do not replace original uninstrumented conditions. p50/p95/p99 use all individual step samples, with raw arrays retained. Integrity and final MATCH checksum checked outside timing.");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static Sample Measure(string path,Case test,bool managed)
    {
        var vfs=managed?new M15CountingVfs(PlatformVfs.Default):null;Database? db=null;nint native=0;Statement? statement=null;nint ns=0;
        List<Step> steps=[];long allocated=0,previousLeaves=0,previousBytes=0;
        try
        {
            if(managed)db=Database.Open(path,new(){Vfs=vfs,Storage=new(){Durability=PumaDB.Storage.Durability.Normal,CachePages=483,AutoCheckpointPages=0,CheckpointOnClose=false}});
            else{M15Native.Check(M15Native.Open(path,out native));M15Native.Exec(native,"PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0;PRAGMA cache_size=483");}
            long Scalar(string sql)=>managed?db!.Query(sql)[0][0].ToInteger():M15Native.Scalar(native,sql);
            string Ids()=>managed?db!.Query("SELECT group_concat(DISTINCT segid) FROM f_idx")[0][0].GetText():M15Native.ScalarText(native,"SELECT group_concat(DISTINCT segid) FROM f_idx");
            string original=Ids();
            // A native-started output already has an id. Restrict its lower
            // leaves to the initial high-water so subsequent growth is visible.
            string selection=test.NativeResume?"id>10 AND (id>>37)="+Scalar("SELECT max(segid) FROM f_idx"):"id>10 AND (id>>37) NOT IN ("+original+")";
            string leafSql="SELECT count(*) FROM f_data WHERE "+selection+" AND (id&68719476736)=0",byteSql="SELECT coalesce(sum(length(block)),0) FROM f_data WHERE "+selection;
            if(test.NativeResume){previousLeaves=Scalar(leafSql);previousBytes=Scalar(byteSql);}
            string sql=test.Optimize?"INSERT INTO f(f) VALUES('optimize')":"INSERT INTO f(f,rank) VALUES('merge',?1)";
            if(managed)statement=db!.Prepare(sql).Statement!;else ns=M15Native.Prepare(native,sql);
            if(managed){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
            long totalStart=Stopwatch.GetTimestamp();
            for(int i=0;i<(test.Complete?4096:1);i++)
            {
                int work=i==0 && !test.NativeResume?-test.Work:test.Work;
                if(!test.Optimize){if(managed)statement!.Bind(1,work);else M15Native.Check(BindInt(ns,1,work));}
                vfs?.Reset();if(!managed)M15Native.Io(true);
                long before=GC.GetAllocatedBytesForCurrentThread();TimeSpan pause=GC.GetTotalPauseDuration();M15Native.QueryMetrics metric;
                if(managed)metric=M15QueryDiagnostics.ManagedRun(statement!);else{M15Native.Check(M15Native.Query(ns,out metric),native);}
                long bytes=managed?GC.GetAllocatedBytesForCurrentThread()-before:0;allocated+=bytes;double gc=managed?(GC.GetTotalPauseDuration()-pause).TotalMilliseconds:0;
                long[] io=managed?(long[])vfs!.Counts.Clone():M15Native.Io();
                long leaves=test.ProbeSteps?Scalar(leafSql):previousLeaves,encoded=test.ProbeSteps?Scalar(byteSql):previousBytes;
                steps.Add(new(metric.Total,test.Optimize?0:Math.Abs(work),test.ProbeSteps?leaves-previousLeaves:null,test.ProbeSteps?encoded-previousBytes:null,io,managed?bytes:null,gc));previousLeaves=leaves;previousBytes=encoded;
                if(!test.Complete || Scalar("SELECT count(DISTINCT segid) FROM f_idx")<=1)break;
            }
            double total=Stopwatch.GetElapsedTime(totalStart).TotalMilliseconds;
            if(!test.ProbeSteps){previousLeaves=Scalar(leafSql);previousBytes=Scalar(byteSql);}
            if(test.Complete && Scalar("SELECT count(DISTINCT segid) FROM f_idx")!=1)throw new Exception("Merge did not complete");
            long checksum=Scalar("SELECT coalesce(sum(rowid),0) FROM f WHERE f MATCH 'common'");
            if(managed)db!.Execute("INSERT INTO f(f) VALUES('integrity-check')");else M15Native.Exec(native,"INSERT INTO f(f) VALUES('integrity-check')");
            return new(steps.Sum(s=>s.Ms),total,steps,managed?allocated:null,checksum,previousLeaves,previousBytes);
        }
        finally{statement?.Dispose();db?.Dispose();if(ns!=0)M15Native.Check(M15Native.Finalize(ns));if(native!=0)M15Native.Check(M15Native.Close(native));}
    }
    [System.Runtime.InteropServices.DllImport("pumadb_m15_diagnostics",EntryPoint="sqlite3_bind_int64")]
    private static extern int BindInt(nint statement,int index,long value);
    private static double Q(IEnumerable<double> values,double q){var a=values.Order().ToArray();return a[(int)Math.Ceiling(a.Length*q)-1];}
}
