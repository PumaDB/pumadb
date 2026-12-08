using System.Diagnostics;
using PumaDB.Api;
using PumaDB.Storage;

internal static class M16Fts4Diagnostics
{
    internal static void Run(string root,string output)
    {
        string directory=Path.Combine(Path.GetTempPath(),"puma-m16-fts4-"+Guid.NewGuid());Directory.CreateDirectory(directory);List<object> measurements=[];
        try
        {
            string fixture=Path.Combine(directory,"seed.db");M15Native.Check(M15Native.Open(fixture,out var seed));
            try
            {
                M15Native.Exec(seed,"PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE f USING fts4(a,prefix='2,3');INSERT INTO f(f) VALUES('automerge=0')");
                for(int batch=0;batch<12;batch++)M15Native.Exec(seed,$"WITH RECURSIVE s(x) AS(VALUES({batch*256+1}) UNION ALL SELECT x+1 FROM s WHERE x<{(batch+1)*256}) INSERT INTO f(rowid,a) SELECT x,'common alpha token'||x||' group'||(x%47) FROM s");
                M15Native.Exec(seed,"DELETE FROM f WHERE rowid%19=0;UPDATE f SET a='replacement common token'||rowid WHERE rowid%29=0");
            }
            finally{M15Native.Check(M15Native.Close(seed));}
            foreach(string name in new[]{"request1","request16","complete16","optimize"})
            {
                List<object> samples=[];List<double> nt=[],mt=[];List<long> allocations=[];
                for(int repeat=-2;repeat<7;repeat++)
                {
                    string np=Path.Combine(directory,"n.db"),mp=Path.Combine(directory,"m.db");File.Copy(fixture,np,true);File.Copy(fixture,mp,true);
                    Sample n,m;if((repeat&1)==0){n=Measure(np,name,false);m=Measure(mp,name,true);}else{m=Measure(mp,name,true);n=Measure(np,name,false);}
                    if(n.Checksum!=m.Checksum)throw new Exception("FTS4 merge endpoint mismatch");
                    if(repeat>=0){nt.Add(n.Ms);mt.Add(m.Ms);allocations.Add(m.Allocated);samples.Add(new{repeat,native=n,managed=m});}
                    foreach(string path in new[]{np,mp})foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);
                }
                double ntime=M15ExtensionsDiagnostics.Median(nt),mtime=M15ExtensionsDiagnostics.Median(mt);
                measurements.Add(new{workload="fts4_"+name,mode="NORMAL",completion=name is "complete16" or "optimize",native=new{elapsedMs=ntime,samplesMs=nt},managed=new{elapsedMs=mtime,samplesMs=mt,allocatedBytes=allocations.Order().ElementAt(3)},slowdown=mtime/ntime,samples});
                Console.WriteLine($"FTS4 {name}: {mtime/ntime:F3}x");
            }
            M15ExtensionsDiagnostics.Write(root,output,"m16-fts4-merge-diagnostics",measurements,"Identical native 3072-row/12-batch FTS4 prefix=2,3 fixture with updates/deletes. NORMAL/cache=483/autocheckpoint=0. Two warmups, seven reversed managed/native samples; no forced GC. Timed commands include prepare/execute/dispose on both APIs. request1/16 are step latency only; complete16 repeatedly merges while segment count falls, then optimizes to a fully compacted endpoint, including the final optimize cost. Raw steps contain remaining segments and bytes after every command (untimed SQL probes). Partial progress may remain within a native segment even when count is unchanged; the completion fallback handles it. Encoded-input estimate is not a strict page/term limit. MATCH checksum and native integrity-check after each engine closes are outside timing. Separate from the original 448 population.");
        }
        finally{Directory.Delete(directory,true);}
    }
    private sealed record Step(double Ms,long Segments,long Bytes);
    private sealed record Sample(double Ms,long Allocated,long Checksum,List<Step> Steps);
    private static Sample Measure(string path,string name,bool managed)
    {
        Database? db=null;nint native=0;List<Step> steps=[];long allocated=0,checksum;
        try
        {
            if(managed)db=Database.Open(path,new(){Storage=new(){Durability=Durability.Normal,CachePages=483,AutoCheckpointPages=0,CheckpointOnClose=false}});
            else{M15Native.Check(M15Native.Open(path,out native));M15Native.Exec(native,"PRAGMA synchronous=NORMAL;PRAGMA wal_autocheckpoint=0;PRAGMA cache_size=483");}
            long Scalar(string sql)=>managed?db!.Query(sql)[0][0].ToInteger():M15Native.Scalar(native,sql);
            const string countSql="SELECT count(*) FROM f_segdir";
            const string bytesSql="SELECT coalesce((SELECT sum(length(block)) FROM f_segments),0)+coalesce((SELECT sum(length(root)) FROM f_segdir),0)";
            void Execute(string command)
            {
                string sql="INSERT INTO f(f) VALUES('"+command+"')";
                long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                if(managed)db!.Execute(sql);else M15Native.Exec(native,sql);
                double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;if(managed)allocated+=GC.GetAllocatedBytesForCurrentThread()-before;
                steps.Add(new(ms,Scalar(countSql),Scalar(bytesSql)));
            }
            if(name=="optimize")Execute("optimize");
            else
            {
                long previous=Scalar(countSql);
                for(int i=0;i<(name=="complete16"?256:1);i++)
                {Execute(name=="request1"?"merge=1,2":"merge=16,2");if(steps[^1].Segments>=previous)break;previous=steps[^1].Segments;}
                if(name=="complete16")Execute("optimize");
            }
            if(name is "complete16" or "optimize" && Scalar("SELECT max(n) FROM (SELECT count(*) n FROM f_segdir GROUP BY level/1024)")!=1)throw new Exception("FTS4 incomplete endpoint");
            checksum=Scalar("SELECT coalesce(sum(rowid),0) FROM f WHERE f MATCH 'common'");
        }
        finally{db?.Dispose();if(native!=0)M15Native.Check(M15Native.Close(native));}
        M15Native.Check(M15Native.Open(path,out native));try{M15Native.Exec(native,"INSERT INTO f(f) VALUES('integrity-check')");}finally{M15Native.Check(M15Native.Close(native));}
        return new(steps.Sum(s=>s.Ms),allocated,checksum,steps);
    }
}
