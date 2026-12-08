using System.Diagnostics;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static class M15CoverageDiagnostics
{
    internal static void Run(string root,string output)
    {
        List<M15ExtensionsDiagnostics.Case> cases=[];
        foreach(long budget in new[]{1024L,16*1024*1024})
        {
            cases.Add(new("large_sort_budget"+budget,"relational","SELECT id,v,b FROM t ORDER BY v,id",Budget:budget));
            cases.Add(new("large_window_budget"+budget,"relational","SELECT id,median(v) OVER(ORDER BY id ROWS 127 PRECEDING),b FROM t",Budget:budget));
            cases.Add(new("large_join_budget"+budget,"relational","SELECT x.k,count(*),sum(y.v) FROM t x JOIN t y ON y.k=x.k WHERE x.id<=400 GROUP BY x.k ORDER BY x.k",Budget:budget));
        }
        foreach(string mode in new[]{"NORMAL","FULL"})
        {
            cases.Add(new("fk_trigger_cascade_"+mode,"cascade","DELETE FROM p WHERE id<=100",Verify:"SELECT (SELECT count(*) FROM c),(SELECT count(*) FROM audit)",Mode:mode,Mutation:true));
            cases.Add(new("checkpoint_sql_"+mode,"relational","UPDATE t SET v=v+1 WHERE id<=1000",Verify:"SELECT sum(v) FROM t",Mode:mode,Mutation:true,AutoCheckpoint:1));
        }
        string sqlOutput=output+".sql.json";
        M15ExtensionsDiagnostics.RunCases(root,sqlOutput,"m15-coverage-sql",cases,Fixture);
        var sqlReport=JsonDocument.Parse(File.ReadAllText(sqlOutput));List<object> measurements=[];
        foreach(var row in sqlReport.RootElement.GetProperty("measurements").EnumerateArray())measurements.Add(row.Clone());
        string dir=Path.Combine(Path.GetTempPath(),"puma-m15-coverage-"+Guid.NewGuid());Directory.CreateDirectory(dir);
        try
        {
            string seed=Path.Combine(dir,"seed.db");M15Native.Check(M15Native.Open(seed,out var native));
            try
            {
                M15Native.Exec(native,"PRAGMA journal_mode=WAL;CREATE TABLE blobs(id INTEGER PRIMARY KEY,b);INSERT INTO blobs VALUES(1,zeroblob(4194304));CREATE TABLE counter(v);INSERT INTO counter VALUES(0)");
                for(int i=0;i<100;i++)M15Native.Exec(native,$"CREATE TABLE t{i}(id INTEGER PRIMARY KEY,v);INSERT INTO t{i} VALUES(1,{i})");
            }
            finally{M15Native.Check(M15Native.Close(native));}
            foreach(string name in new[]{"cold_open_schema_close","blob_read_64k","blob_write_64k_NORMAL","blob_write_64k_FULL","eight_readers_one_writer_NORMAL","eight_readers_one_writer_FULL"})
            {
                string? only=Environment.GetEnvironmentVariable("PUMADB_M15_DIAGNOSTIC_ONLY");if(only is not null && !only.Split(',').Contains(name))continue;
                List<object> samples=[];List<double> ns=[],ms=[];List<long> allocations=[];List<double> nativeOps=[],managedOps=[];
                for(int run=-2;run<7;run++)
                {
                    string np=Path.Combine(dir,"n.db"),mp=Path.Combine(dir,"m.db");File.Copy(seed,np,true);File.Copy(seed,mp,true);
                    Sample n=default,m=default;
                    if((run&1)==0){n=Measure(np,name,false);m=Measure(mp,name,true);}else{m=Measure(mp,name,true);n=Measure(np,name,false);}
                    if(n.Checksum!=m.Checksum)throw new Exception(name+" checksum mismatch");
                    if(run>=0){ns.Add(n.Elapsed);ms.Add(m.Elapsed);allocations.Add(m.Allocated);nativeOps.AddRange(n.Latencies);managedOps.AddRange(m.Latencies);samples.Add(new{run,nativeMs=n.Elapsed,managedMs=m.Elapsed,nativeOperationMs=n.Latencies,managedOperationMs=m.Latencies,managedAllocatedBytes=m.Allocated,managedGcPauseMs=m.GcPause,checksum=m.Checksum,nativeCheckpoint=n.Checkpoint,managedCheckpoint=m.Checkpoint,nativeIo=n.Io,managedIo=m.Io});}
                    foreach(string p in new[]{np,mp})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(p+suffix);
                }
                double ntime=M15ExtensionsDiagnostics.Median(ns),mtime=M15ExtensionsDiagnostics.Median(ms);
                measurements.Add(new{workload=name,native=new{elapsedMs=ntime,samplesMs=ns,p50Ms=Quantile(nativeOps,.5),p95Ms=Quantile(nativeOps,.95),p99Ms=Quantile(nativeOps,.99)},managed=new{elapsedMs=mtime,samplesMs=ms,allocatedBytes=allocations.Order().ElementAt(3),p50Ms=Quantile(managedOps,.5),p95Ms=Quantile(managedOps,.95),p99Ms=Quantile(managedOps,.99)},slowdown=mtime/ntime,samples});
                Console.WriteLine($"{name}: {mtime/ntime:F3}x ({mtime:F3}/{ntime:F3} ms)");
            }
            M15ExtensionsDiagnostics.Write(root,output,"m15-coverage-diagnostics",measurements,"SQL cases follow the companion .sql.json contract; queryMemoryBytes applies only to managed spill policy. Additional API cases use the same C# orchestration around native SQLite P/Invoke and managed API, unlike the frozen C-loop baseline. 2 warmups/7 alternating pairs. Open/schema includes query and close. BLOB cases transfer 4 MiB in 64 KiB chunks, include handle open/close and write commit; data checked after timing. Contention is a deterministic 8-reader/1-writer thread workload: held WAL snapshots, 64 reads per reader and 64 writer commits, a barrier each round; elapsed includes scheduling and barriers. Reader values and final writer state verified. Checkpoint is measured separately after releasing readers. Allocation uses all managed threads (includes harness/task/native interop); p50/p95/p99 from raw operation samples. Optional PUMADB_M15_COVERAGE_IO=1 adds managed timed VFS calls and native byte/call counts for BLOB operations only, excluding setup/verification. Native file-call time is unmeasured (null). Instrumented runs supplement the original controls; elapsed minus file-call time is not a CPU profile. Peak retained/pool memory not measured by these cases, not zero. Default tiered/AOT qualification remains separate.");
        }
        finally{Directory.Delete(dir,true);}
    }
    private static void Fixture(string key,string path)
    {
        M15Native.Check(M15Native.Open(path,out var db));
        try
        {
            M15Native.Exec(db,"PRAGMA journal_mode=WAL;PRAGMA foreign_keys=ON");
            if(key=="cascade")M15Native.Exec(db,"CREATE TABLE p(id INTEGER PRIMARY KEY);CREATE TABLE c(id INTEGER PRIMARY KEY,pid REFERENCES p ON DELETE CASCADE);CREATE INDEX ci ON c(pid);CREATE TABLE audit(id);CREATE TRIGGER cd AFTER DELETE ON c BEGIN INSERT INTO audit VALUES(old.id);END;WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<200) INSERT INTO p SELECT x FROM s;WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<20000) INSERT INTO c SELECT x,1+x%200 FROM s");
            else M15Native.Exec(db,"CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,b);CREATE INDEX ti ON t(k);WITH RECURSIVE s(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM s WHERE x<20000) INSERT INTO t SELECT x,x%400,(x*71)%1009,zeroblob(256) FROM s");
        }
        finally{M15Native.Check(M15Native.Close(db));}
    }
    private readonly record struct Sample(double Elapsed,long Allocated,double GcPause,long Checksum,double[] Latencies,object? Checkpoint=null,object? Io=null);
    private static Sample Measure(string path,string name,bool managed)
    {
        if(name.StartsWith("eight_",StringComparison.Ordinal))return Contention(path,name.EndsWith("FULL",StringComparison.Ordinal),managed);
        long checksum=0,before=GC.GetTotalAllocatedBytes(true);TimeSpan pause=GC.GetTotalPauseDuration();List<double> times=[];bool full=name.EndsWith("FULL",StringComparison.Ordinal);object? io=null;bool trackIo=Environment.GetEnvironmentVariable("PUMADB_M15_COVERAGE_IO")=="1";
        if(name=="cold_open_schema_close")
        {
            for(int i=0;i<20;i++)
            {
                long start=Stopwatch.GetTimestamp();
                if(managed){using var db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});checksum+=db.Query("SELECT v FROM t99")[0][0].Integer;}
                else{M15Native.Check(M15Native.Open(path,out var db));try{checksum+=M15Native.Scalar(db,"SELECT v FROM t99");}finally{M15Native.Check(M15Native.Close(db));}}
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
        }
        else
        {
            bool write=name.StartsWith("blob_write",StringComparison.Ordinal);byte[] buffer=new byte[65536];for(int i=0;i<buffer.Length;i++)buffer[i]=(byte)(i*31+7);
            if(managed)
            {
                var counter=trackIo?new M15CountingVfs(PumaDB.Platform.PlatformVfs.Default,timeIo:true):null;
                using var db=Database.Open(path,new(){Vfs=counter,Storage=new(){CheckpointOnClose=false,AutoCheckpointPages=0,Durability=full?Durability.Full:Durability.Normal}});
                counter?.Reset();long start=Stopwatch.GetTimestamp();using(var blob=db.OpenBlob("blobs","b",1,write))for(int offset=0;offset<4194304;offset+=buffer.Length){if(write)blob.Write(offset,buffer);else blob.Read(offset,buffer);checksum+=buffer[0]+buffer[^1];}
                times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                if(counter is not null)io=new{counts=(long[])counter.Counts.Clone(),counter.DirectorySyncs,ioMs=1000.0*counter.IoTicks/Stopwatch.Frequency};
                using var verify=db.OpenBlob("blobs","b",1);VerifyBlob(verify.ReadAll(),write);
            }
            else
            {
                M15Native.Check(M15Native.Open(path,out var db));
                try
                {
                    M15Native.Exec(db,$"PRAGMA synchronous={(full?"FULL":"NORMAL")};PRAGMA wal_autocheckpoint=0");
                    if(trackIo)M15Native.Io(true);long start=Stopwatch.GetTimestamp();M15Native.Check(M15Native.BlobOpen(db,"main","blobs","b",1,write?1:0,out var blob));
                    try{unsafe{fixed(byte* p=buffer)for(int offset=0;offset<4194304;offset+=buffer.Length){M15Native.Check(write?M15Native.BlobWrite(blob,p,buffer.Length,offset):M15Native.BlobRead(blob,p,buffer.Length,offset));checksum+=buffer[0]+buffer[^1];}}}finally{M15Native.Check(M15Native.BlobClose(blob));}
                    times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    if(trackIo)io=new{counts=M15Native.Io(),ioMs=(double?)null};
                    M15Native.Check(M15Native.BlobOpen(db,"main","blobs","b",1,0,out blob));byte[] all=new byte[4194304];try{unsafe{fixed(byte* p=all)M15Native.Check(M15Native.BlobRead(blob,p,all.Length,0));}}finally{M15Native.Check(M15Native.BlobClose(blob));}VerifyBlob(all,write);
                }
                finally{M15Native.Check(M15Native.Close(db));}
            }
        }
        return new(times.Sum(),GC.GetTotalAllocatedBytes(true)-before,(GC.GetTotalPauseDuration()-pause).TotalMilliseconds,checksum,times.ToArray(),Io:io);
    }
    private static void VerifyBlob(byte[] bytes,bool written)
    {for(int i=0;i<bytes.Length;i++)if(bytes[i]!=(written?(byte)(i*31+7):(byte)0))throw new Exception("BLOB data mismatch");}
    private static Sample Contention(string path,bool full,bool managed)
    {
        const int readers=8,operations=64;using var start=new Barrier(readers+1);double[] latency=new double[operations];Task[] tasks=new Task[readers];
        Database? writer=null;nint nw=0;long before=GC.GetTotalAllocatedBytes(true);TimeSpan pause=GC.GetTotalPauseDuration();
        try
        {
            if(managed)writer=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false,AutoCheckpointPages=0,Durability=full?Durability.Full:Durability.Normal}});
            else{M15Native.Check(M15Native.Open(path,out nw));M15Native.Exec(nw,$"PRAGMA synchronous={(full?"FULL":"NORMAL")};PRAGMA wal_autocheckpoint=0");}
            for(int r=0;r<readers;r++)tasks[r]=Task.Factory.StartNew(()=>
            {
                Database? db=null;nint native=0;
                try
                {
                    if(managed){db=Database.Open(path,new(){Storage=new(){CheckpointOnClose=false}});db.Execute("BEGIN");if(db.Query("SELECT v FROM counter")[0][0].Integer!=0)throw new Exception("Reader initial state");}
                    else{M15Native.Check(M15Native.Open(path,out native));M15Native.Exec(native,"BEGIN");if(M15Native.Scalar(native,"SELECT v FROM counter")!=0)throw new Exception("Reader initial state");}
                    if(!start.SignalAndWait(TimeSpan.FromSeconds(30)))throw new TimeoutException("Contention barrier");
                    for(int i=0;i<operations;i++){long value=managed?db!.Query("SELECT v FROM counter")[0][0].Integer:M15Native.Scalar(native,"SELECT v FROM counter");if(value!=0)throw new Exception("Reader snapshot changed");if(!start.SignalAndWait(TimeSpan.FromSeconds(30)))throw new TimeoutException("Contention barrier");}
                }
                finally{db?.Dispose();if(native!=0)M15Native.Check(M15Native.Close(native));}
            },TaskCreationOptions.LongRunning);
            if(!start.SignalAndWait(TimeSpan.FromSeconds(30)))throw new TimeoutException("Contention barrier");long timer=Stopwatch.GetTimestamp();
            for(int i=0;i<operations;i++){long op=Stopwatch.GetTimestamp();if(managed)writer!.Execute("UPDATE counter SET v=v+1");else M15Native.Exec(nw,"UPDATE counter SET v=v+1");latency[i]=Stopwatch.GetElapsedTime(op).TotalMilliseconds;if(!start.SignalAndWait(TimeSpan.FromSeconds(30)))throw new TimeoutException("Contention barrier");}
            double elapsed=Stopwatch.GetElapsedTime(timer).TotalMilliseconds;Task.WaitAll(tasks);long count=managed?writer!.Query("SELECT v FROM counter")[0][0].Integer:M15Native.Scalar(nw,"SELECT v FROM counter");if(count!=operations)throw new Exception("Lost writer changes");
            long check=Stopwatch.GetTimestamp();if(managed){var result=writer!.Checkpoint(CheckpointMode.Truncate);if(result.Code!=ResultCode.Ok)throw new Exception(result.Code.ToString());}else M15Native.Exec(nw,"PRAGMA wal_checkpoint(TRUNCATE)");
            return new(elapsed,GC.GetTotalAllocatedBytes(true)-before,(GC.GetTotalPauseDuration()-pause).TotalMilliseconds,count,latency,new{elapsedMs=Stopwatch.GetElapsedTime(check).TotalMilliseconds,readers,operations});
        }
        finally{writer?.Dispose();if(nw!=0)M15Native.Check(M15Native.Close(nw));}
    }
    private static double Quantile(IEnumerable<double> values,double q){var a=values.Order().ToArray();return a[(int)Math.Ceiling(a.Length*q)-1];}
}
