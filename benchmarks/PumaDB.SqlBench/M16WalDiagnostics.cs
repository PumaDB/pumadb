using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static class M16WalDiagnostics
{
    internal static void Run(string root,string output)
    {
        string directory=Path.Combine(Path.GetTempPath(),"pumadb-m16-wal-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        List<object> measurements=[];
        bool tail=Environment.GetEnvironmentVariable("PUMADB_M16_SUITE")=="tail";
        try
        {
            foreach(var mode in new[]{Durability.Normal,Durability.Full})foreach(bool prepared in new[]{false,true})
            foreach(var (name,sql) in tail?M16TailFixtures.Writes:new[]{("unaffected","UPDATE chk SET b=b+1 WHERE id=1"),("affected","UPDATE chk SET a=a+1 WHERE id=1"),("control","UPDATE plain SET a=a+1 WHERE id=1")})
            {
                string stem=mode+"-"+prepared+"-"+name,path=Path.Combine(directory,stem);
                M16Native.Check(M16Native.Open(path+"-native.db",out var native));
                try
                {
                    using var db=Database.Open(path+"-managed.db",new(){Storage=new(){Durability=mode,AutoCheckpointPages=0,CheckpointOnClose=false,CachePages=512}});
                    string configuration=$"PRAGMA journal_mode=WAL;PRAGMA synchronous={mode};PRAGMA fullfsync=0;PRAGMA wal_autocheckpoint=0;PRAGMA cache_size=-2048;";
                    string setup="CREATE TABLE chk(id INTEGER PRIMARY KEY,a INTEGER,b INTEGER,"+string.Join(',',Enumerable.Range(0,16).Select(i=>$"CHECK(a+{i}>0)"))+");INSERT INTO chk VALUES(1,1,0);CREATE TABLE plain(id INTEGER PRIMARY KEY,a INTEGER);INSERT INTO plain VALUES(1,1);";
                    if(tail)setup+=M16TailFixtures.WriteSetup;
                    M16Native.Exec(native,configuration+setup);db.Execute(configuration+setup);
                    nint ns=prepared?M16Native.Prepare(native,sql):0;using var statement=prepared?db.Prepare(sql).Statement:null;
                    try
                    {
                        const int operations=64;List<double> nt=[],mt=[];List<long> allocation=[];
                        for(int run=-2;run<7;run++)
                        {
                            M16Native.Exec(native,"PRAGMA wal_checkpoint(TRUNCATE)");db.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
                            double n=0,m=0;long bytes=0;
                            void Native(){if(prepared){M16Native.Check(M16Native.QueryBatch(ns,operations,out var metrics),native);n=metrics.Total;}else M16Native.Check(M16Native.ExecuteBatch(native,sql,operations,out n),native);}
                            void Managed(){long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();for(int i=0;i<operations;i++){if(prepared){if(statement!.Step()!=ResultCode.Done || statement.Reset()!=ResultCode.Ok)throw new Exception(db.LastError?.Message);}else db.Execute(sql);}m=Stopwatch.GetElapsedTime(start).TotalMilliseconds;bytes=GC.GetAllocatedBytesForCurrentThread()-before;}
                            if((run&1)==0){Native();Managed();}else{Managed();Native();}
                            if(run>=0){nt.Add(n/operations);mt.Add(m/operations);allocation.Add(bytes/operations);}
                        }
                        string verify=tail?M16TailFixtures.Verify:"SELECT a,b FROM chk UNION ALL SELECT a,0 FROM plain";
                        nint check=M16Native.Prepare(native,verify);try{M16Native.Check(M16Native.Query(check,out var expected),native);using var s=db.Prepare(verify).Statement!;var actual=M15QueryDiagnostics.ManagedRun(s);if(expected.Hash!=actual.Hash || expected.Rows!=actual.Rows)throw new Exception("WAL endpoint parity");}finally{M16Native.Check(M16Native.Finalize(check));}
                        double managed=M15QueryDiagnostics.Median(mt),original=M15QueryDiagnostics.Median(nt);
                        measurements.Add(new{workload=name,sql,mode=mode.ToString(),prepared,checks=tail?(name is "generated-expression-partial" or "partial-membership"?1:0):16,operations,pageSize=4096,cacheKiB=2048,autoCheckpoint=0,fullFileSync=false,
                            native=new{elapsedMs=original,samplesMs=nt},managed=new{elapsedMs=managed,samplesMs=mt,allocatedBytesPerOperation=allocation},slowdown=managed/original});
                    }
                    finally{if(ns!=0)M16Native.Check(M16Native.Finalize(ns));}
                }
                finally{M16Native.Check(M16Native.Close(native));}
            }
        }
        finally{Directory.Delete(directory,true);}
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind=tail?"m16-tail-wal-diagnostics":"m16-check-wal-diagnostics",tail,sqliteSourceId=EngineInfo.SqliteSourceId,
            managedAssemblySha256=M15QueryDiagnostics.Hash(typeof(Database).Assembly.Location),harnessSha256=M15QueryDiagnostics.Hash(typeof(M16WalDiagnostics).Assembly.Location),nativeHelperSha256=M15QueryDiagnostics.Hash(M16Native.LibraryPath(root)),
            runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")??"default",
            method="64 individual WAL commits per batch; checks records the constraints on the mutated table. Two warmups, seven alternating samples; native C loop; NORMAL/FULL, prepared/ordinary separately. Checkpoint TRUNCATE before each batch is outside timing. Final table hashes match. No fullfsync; inherited fullfsync controls remain separate.",measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
}
