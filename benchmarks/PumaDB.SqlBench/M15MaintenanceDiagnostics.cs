using System.Diagnostics;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

internal static class M15MaintenanceDiagnostics
{
    private sealed record Case(string Name,int SourceSize,int DestinationSize,bool Backup);
    private sealed record Sample(double ElapsedMs,double InitMs,double FirstStepMs,double LastStepMs,long AllocatedBytes,long[] Io,long DirectorySyncs,long WalLength,int SourcePages,int OutputPages,int OutputPageSize,long ContentHash);
    internal static void Run(string root,string output,bool richIndexes=false)
    {
        bool countIo=Environment.GetEnvironmentVariable("PUMADB_M17_MAINTENANCE_CLEAN")!="1";
        int Open(string path,out nint db)=>countIo?M15Native.Open(path,out db):M15Native.OpenPlain(path,out db);
        string directory=Path.Combine(Path.GetTempPath(),"pumadb-m15-maintenance-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        List<object> measurements=[];
        try
        {
            var cases=new[]{new Case("backup_same",4096,4096,true),new("rebuild_1024_to_4096",1024,4096,false),
                new("rebuild_4096_to_512",4096,512,false),new("rebuild_same",4096,4096,false)};
            if(richIndexes)cases=[..cases,new("backup_1024_to_4096",1024,4096,true),new("backup_4096_to_512",4096,512,true)];
            foreach(var test in cases)
            foreach(var (durability,fullSync) in new[]{(Durability.Normal,false),(Durability.Full,false),(Durability.Full,true)})
            {
                string seed=Path.Combine(directory,"seed.db");M15Native.Check(Open(seed,out var seedDb));
                M15Native.Exec(seedDb,$"PRAGMA page_size={test.SourceSize};PRAGMA journal_mode=WAL;PRAGMA synchronous=NORMAL;"+
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB,g AS(length(v)) STORED);CREATE INDEX ix ON t(g);"+
                    "WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<2000) INSERT INTO t(id,v) SELECT i,zeroblob(512+i%64) FROM c;"+
                    (richIndexes?"CREATE INDEX payload ON t(v,id DESC);CREATE TABLE w(k TEXT COLLATE NOCASE,id,b,PRIMARY KEY(k DESC,id)) WITHOUT ROWID;INSERT INTO w SELECT printf('%0300d',id%113)||'é🙂',id,zeroblob(CASE WHEN id%17=0 THEN 9000 ELSE 100 END) FROM t;CREATE INDEX wi ON w(id);":"")+
                    "PRAGMA wal_checkpoint(TRUNCATE)");
                M15Native.Check(M15Native.Close(seedDb));
                List<Sample> native=[],managed=[];
                for(int run=-3;run<7;run++)
                {
                    Sample? n=null,m=null;
                    if((run&1)==0){n=Native();m=Managed();}else{m=Managed();n=Native();}
                    int nativeSize=test.Backup && test.SourceSize!=test.DestinationSize?test.SourceSize:test.DestinationSize;
                    if(n.ContentHash!=m.ContentHash || n.OutputPageSize!=nativeSize || m.OutputPageSize!=test.DestinationSize)
                        throw new InvalidOperationException($"Maintenance endpoint mismatch: {test.Name}");
                    if(run>=0){native.Add(n);managed.Add(m);}
                }
                double nt=M15QueryDiagnostics.Median(native.Select(s=>s.ElapsedMs)),mt=M15QueryDiagnostics.Median(managed.Select(s=>s.ElapsedMs));
                measurements.Add(new{workload=test.Name,mode=durability.ToString().ToUpperInvariant(),fullFileSync=fullSync,
                    sourcePageSize=test.SourceSize,destinationPageSize=test.DestinationSize,rows=2000,
                    contract=test.Backup?(test.SourceSize==test.DestinationSize?"Both engines copy into an existing WAL destination of the same page size, in 16-page Steps, including initialization and finish/commit.":"Different contracts: native backup adopts source page size in a DELETE destination; managed backup retains requested destination size through a final WAL rebuild. Do not count this as equivalent page-size conversion."):"Both engines execute VACUUM INTO to an absent output at the requested page size; prepare excluded, Step includes the complete rebuild. Output journal policies are recorded through I/O/WAL totals.",
                    native=new{elapsedMs=nt,samples=native},managed=new{elapsedMs=mt,samples=managed},slowdown=mt/nt});
                Console.WriteLine($"{test.Name}/{durability}/fullfsync={fullSync}: {mt/nt:F3}x ({mt:F3}/{nt:F3} ms)");
                foreach(string file in Directory.GetFiles(directory))File.Delete(file);

                Sample Native()
                {
                    string path=Path.Combine(directory,"native.db"),dest=path+".out";File.Copy(seed,path,true);
                    M15Native.Check(Open(path,out var source));nint destination=0,statement=0;var counts=new long[8];if(!countIo)Array.Fill(counts,-1L);
                    try
                    {
                        M15Native.Exec(source,$"PRAGMA journal_mode=WAL;PRAGMA synchronous={durability};PRAGMA fullfsync={(fullSync?1:0)};PRAGMA wal_autocheckpoint=0;PRAGMA mmap_size=0;PRAGMA page_size={test.DestinationSize}");
                        if(test.Backup)
                        {
                            M15Native.Check(Open(dest,out destination));M15Native.Exec(destination,$"PRAGMA page_size={test.DestinationSize};"+(test.SourceSize==test.DestinationSize?"PRAGMA journal_mode=WAL;":"")+$"PRAGMA synchronous={durability};PRAGMA fullfsync={(fullSync?1:0)};PRAGMA wal_autocheckpoint=0;CREATE TABLE old(x);INSERT INTO old VALUES(99)");
                        }
                        else statement=M15Native.Prepare(source,"VACUUM INTO '"+dest+"'");
                        int sourcePages=(int)M15Native.Scalar(source,"PRAGMA page_count");
                        if(countIo)M15Native.Io(true);long start=Stopwatch.GetTimestamp();double init=0,first,last;
                        if(test.Backup)
                        {
                            nint backup=M15Native.Backup(destination,"main",source,"main");if(backup==0)throw new InvalidOperationException("Native backup init failed");
                            init=Stopwatch.GetElapsedTime(start).TotalMilliseconds;long stepStart=Stopwatch.GetTimestamp();int code=M15Native.BackupStep(backup,16);first=Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;
                            last=first;
                            try{while(code==0){stepStart=Stopwatch.GetTimestamp();code=M15Native.BackupStep(backup,16);last=Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;}if(code!=101)M15Native.Check(code,source);}finally{M15Native.Check(M15Native.BackupFinish(backup));}
                        }
                        else {long stepStart=Stopwatch.GetTimestamp();int code=M15Native.Step(statement);first=last=Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;if(code!=101)M15Native.Check(code,source);}
                        double elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;if(countIo)counts=M15Native.Io();long wal=WalBytes(directory);
                        if(destination==0)M15Native.Check(Open(dest,out destination));
                        long hash=M15Native.Scalar(destination,"SELECT sum(id*31+length(v)*17+g) FROM t");int page=(int)M15Native.Scalar(destination,"PRAGMA page_size");
                        if(richIndexes)hash+=M15Native.Scalar(destination,"SELECT sum(id*17+length(k)*11+length(b)) FROM w");
                        int outputPages=(int)M15Native.Scalar(destination,"PRAGMA page_count");
                        return new(elapsed,init,first,last,-1,counts,-1,wal,sourcePages,outputPages,page,hash);
                    }
                    finally{if(statement!=0)M15Native.Check(M15Native.Finalize(statement));if(destination!=0)M15Native.Check(M15Native.Close(destination));M15Native.Check(M15Native.Close(source));DeletePair(path,dest);}
                }
                Sample Managed()
                {
                    string path=Path.Combine(directory,"managed.db"),dest=path+".out";File.Copy(seed,path,true);
                    var counters=countIo?new M15CountingVfs(PlatformVfs.Default):null;IVfs vfs=counters is null?PlatformVfs.Default:counters;
                    DatabaseOptions Options(int page)=>new(){Vfs=vfs,Storage=new(){PageSize=page,Durability=durability,FullFileSync=fullSync,AutoCheckpointPages=0,CheckpointOnClose=false}};
                    using var source=Database.Open(path,Options(test.SourceSize));Database? destination=null;Statement? statement=null;
                    try
                    {
                        source.Execute($"PRAGMA page_size={test.DestinationSize}");
                        if(test.Backup){destination=Database.Open(dest,Options(test.DestinationSize));destination.Execute("CREATE TABLE old(x);INSERT INTO old VALUES(99)");}
                        else statement=source.Prepare("VACUUM INTO '"+dest+"'").Statement!;
                        int sourcePages=(int)source.Query("PRAGMA page_count")[0][0].Integer;
                        counters?.Reset();long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();double init=0,first,last;
                        if(test.Backup)
                        {
                            using var backup=source.BeginBackup(destination!);init=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                            long stepStart=Stopwatch.GetTimestamp();var code=backup.Step(16);first=Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;
                            last=first;
                            while(code==ResultCode.Ok){stepStart=Stopwatch.GetTimestamp();code=backup.Step(16);last=Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;}if(code!=ResultCode.Done)throw new InvalidOperationException(code.ToString());
                        }
                        else{long stepStart=Stopwatch.GetTimestamp();var code=statement!.Step();first=last=Stopwatch.GetElapsedTime(stepStart).TotalMilliseconds;if(code!=ResultCode.Done)throw new InvalidOperationException(source.LastError?.Message);}
                        double elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;long allocated=GC.GetAllocatedBytesForCurrentThread()-before;long[] io=counters is null?Enumerable.Repeat(-1L,8).ToArray():(long[])counters.Counts.Clone();long directories=counters?.DirectorySyncs??-1,wal=WalBytes(directory);
                        destination??=Database.Open(dest,Options(test.DestinationSize));
                        long hash=destination.Query("SELECT sum(id*31+length(v)*17+g) FROM t")[0][0].Integer;int page=(int)destination.Query("PRAGMA page_size")[0][0].Integer;
                        if(richIndexes)hash+=destination.Query("SELECT sum(id*17+length(k)*11+length(b)) FROM w")[0][0].Integer;
                        int outputPages=(int)destination.Query("PRAGMA page_count")[0][0].Integer;
                        return new(elapsed,init,first,last,allocated,io,directories,wal,sourcePages,outputPages,page,hash);
                    }
                    finally{statement?.Dispose();destination?.Dispose();source.Dispose();DeletePair(path,dest);}
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output,JsonSerializer.Serialize(new{kind=richIndexes?"m17-index-maintenance":"m15-equivalent-maintenance",ioInstrumented=countIo,sqliteSourceId=EngineInfo.SqliteSourceId,
                managedAssemblySha256=M15QueryDiagnostics.Hash(typeof(Database).Assembly.Location),harnessSha256=M15QueryDiagnostics.Hash(typeof(M15MaintenanceDiagnostics).Assembly.Location),
                nativeHelperSha256=M15QueryDiagnostics.Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/m15-diagnostics/pumadb_m15_diagnostics.dll" : OperatingSystem.IsLinux() ? "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.so" : "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.dylib"))),
                method="3 warmups/7 alternating pairs. Identical native-generated source images. "+
                    (countIo?"VFS counters enabled for both engines; attribution timings are separate from clean acceptance. ":"Clean timing: native default VFS and managed MacOsVfs, without either counting wrapper. ")+
                    "IO array: read calls, read bytes, write calls, write bytes, sync calls, full-sync flag calls, WAL write bytes, truncates. -1 means unavailable, not zero. WAL length sampled before close. Native output uses SQLite policy; managed output uses WAL. Output page sizes and logical checksums are verified; different-page backup contracts are explicitly labelled. FirstStep/LastStep for VACUUM are the entire single Step. Backup LastStep includes final page copies, any page-size conversion, schema publication and commit; it is not a pure conversion timer.",measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static long WalBytes(string directory)=>Directory.GetFiles(directory,"*-wal").Sum(path=>new FileInfo(path).Length);
    private static void DeletePair(params string[] paths){foreach(string path in paths)foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
}
