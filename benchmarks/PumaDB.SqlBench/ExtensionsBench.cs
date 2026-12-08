using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

internal static partial class ExtensionsBench
{
    [LibraryImport("pumadb_extensions_bench",EntryPoint="pumadb_extensions_run2",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int NativeRun(string path,string setup,string sql,string verify,int count,int durability,int single,out double ms,out long sum,out long verified);
    private sealed record Case(string Name,string Sql,int Count,string Options="",int Durability=0,bool Single=false);
    internal static void Run(string root,string output)
    {
        string? only=Environment.GetEnvironmentVariable("PUMADB_EXTENSIONS_ONLY"),casesOnly=Environment.GetEnvironmentVariable("PUMADB_EXTENSION_CASES");List<object> measurements=[];
        bool collectBeforeSample=Environment.GetEnvironmentVariable("PUMADB_EXTENSIONS_FORCE_GC")=="1";
        string directory=Path.Combine(Path.GetTempPath(),"pumadb-extensions-bench-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        try
        {
        foreach(string module in new[]{"rtree","fts4","fts5"})
        {
            if(only is not null && !only.Split(',').Contains(module))continue;
            string changing=module=="rtree"?"UPDATE t SET x0=CASE WHEN ?1%2=0 THEN 20 ELSE 40 END,x1=CASE WHEN ?1%2=0 THEN 30 ELSE 50 END WHERE id=521":"UPDATE t SET body=CASE WHEN ?1%2=0 THEN 'changed database engine transaction wal' ELSE 'replacement search text query' END WHERE rowid=521";
            string verify=module=="rtree"?"SELECT sum(id)+sum(CAST(x0 AS INTEGER))+sum(CAST(x1 AS INTEGER))+(SELECT count(*) FROM t WHERE x0>=300 AND x1<800) FROM t":"SELECT sum(rowid)+sum(length(body))+(SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH 'changed OR wal') FROM t";
            List<Case> cases=module=="rtree"?[new("range","SELECT sum(id) FROM t WHERE x0<=350 AND x1>=300 AND y0<=750 AND y1>=250",1000),new("point","SELECT id FROM t WHERE id=521",10000),new("update","UPDATE t SET x0=20,x1=30 WHERE id=521",250)]:
                [new("term","SELECT sum(rowid) FROM t WHERE t MATCH 'wal'",500),new("phrase","SELECT sum(rowid) FROM t WHERE t MATCH '\"database engine\"'",500),new("prefix","SELECT sum(rowid) FROM t WHERE t MATCH 'trans*'",500),new("update","UPDATE t SET body='database engine transaction wal commit' WHERE rowid=521",250),new("prefix-indexed","SELECT sum(rowid) FROM t WHERE t MATCH 'trans*'",500,",prefix='5'")];
            cases.Add(new("update-changing",changing,250));
            cases.Add(new("insert",module=="rtree"?"INSERT INTO t VALUES(1000+?1,?1,?1+10,?1,?1+10)":"INSERT INTO t(rowid,body) VALUES(1000+?1,'changed database engine wal transaction')",250));
            cases.Add(new("delete","DELETE FROM t WHERE rowid=?1",250));
            if(module!="rtree")cases.Add(new("rowid-point","SELECT rowid FROM t WHERE rowid=521",10000));
            if(module=="fts5")cases.Add(new("rank-top10","SELECT rowid FROM t WHERE t MATCH 'database OR transaction' ORDER BY rank,rowid LIMIT 10",50));
            if(module!="rtree")cases.Add(new("snippet",module=="fts4"?"SELECT length(snippet(t,'[',']','...',0,12)) FROM t WHERE t MATCH 'database'":"SELECT length(snippet(t,0,'[',']','...',12)) FROM t WHERE t MATCH 'database'",25));
            for(int mode=1;mode<=2;mode++){cases.Add(new("wal-update-batch",changing,250,Durability:mode));cases.Add(new("wal-update-commits",changing,30,Durability:mode,Single:true));}
            foreach(var test in cases)
            {
                if(casesOnly is not null && !casesOnly.Split(',').Contains(test.Name))continue;
                string setup=Fixture(module,test.Options);List<object> pairs=[];List<double> native=[],managed=[],allocation=[];long checksum=0,verified=0;
                for(int run=-3;run<7;run++)
                {
                    double nm=0,mm=0;long ns=0,ms=0,nv=0,mv=0,alloc=0;int[] collections=new int[3];
                    void N(){string path=test.Durability==0?":memory:":Path.Combine(directory,"native.db");try{int rc=NativeRun(path,setup,test.Sql,verify,test.Count,test.Durability,test.Single?1:0,out nm,out ns,out nv);if(rc!=0)throw new Exception("Native extension benchmark: "+rc);}finally{Delete(path);}}
                    void M()
                    {
                        string path=test.Durability==0?":memory:":Path.Combine(directory,"managed.db");
                        try
                        {
                            using var db=Database.Open(path,new(){Storage=new(){CachePages=483,Durability=test.Durability==1?Durability.Normal:Durability.Full,AutoCheckpointPages=0,CheckpointOnClose=false}});db.Execute(setup);if(!test.Single)db.Execute("BEGIN");using var s=db.Prepare(test.Sql).Statement??throw new Exception(db.LastError?.Message);
                            if(collectBeforeSample){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
                            int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2);
                            long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                            for(int i=0;i<test.Count;i++){if(s.ParameterCount>0)s.Bind(1,i+1);ResultCode rc;while((rc=s.Step())==ResultCode.Row)ms+=s.GetInt64(0);if(rc!=ResultCode.Done)throw new Exception(db.LastError?.Message);s.Reset();}if(!test.Single)db.Execute("COMMIT");mm=Stopwatch.GetElapsedTime(start).TotalMilliseconds;alloc=GC.GetAllocatedBytesForCurrentThread()-before;
                            collections=[GC.CollectionCount(0)-gen0,GC.CollectionCount(1)-gen1,GC.CollectionCount(2)-gen2];
                            foreach(var row in db.Query(verify))mv+=row[0].ToInteger();
                        }
                        finally{Delete(path);}
                    }
                    if((run&1)==0){N();M();}else{M();N();}if(ns!=ms || nv!=mv)throw new Exception($"Extension mismatch {module}/{test.Name}: query {ns}/{ms}, state {nv}/{mv}");checksum=ms;verified=mv;
                    if(run>=0){native.Add(nm);managed.Add(mm);allocation.Add(alloc);pairs.Add(new{run,nativeFirst=(run&1)==0,nativeMs=nm,managedMs=mm,slowdown=mm/nm,allocatedBytes=alloc,gcCollections=collections,checksum,stateChecksum=mv});}
                }
                double n=Median(native),m=Median(managed);string mode=test.Durability==0?"memory":test.Durability==1?"WAL/NORMAL":"WAL/FULL";
                Console.WriteLine($"{module}/{test.Name}/{mode}: {m/n:F3}x ({m:F3}/{n:F3} ms), {Median(allocation)/test.Count:F1} B/op");
                measurements.Add(new{module,workload=test.Name,durability=mode,sql=test.Sql,tableOptions=test.Options,verificationSql=verify,operationsPerRepeat=test.Count,transactionProfile=test.Single?"one commit per operation":"one batch transaction",native=new{elapsedMs=n,samplesMs=native},managed=new{elapsedMs=m,samplesMs=managed,allocatedBytesPerOperation=Median(allocation)/test.Count},slowdown=m/n,checksum,stateChecksum=verified,samples=pairs});
            }
        }
        var report=new{schemaVersion=2,kind="paired-extensions",measuredAtUtc=DateTimeOffset.UtcNow,sqliteVersion=EngineInfo.SqliteVersion,sqliteSourceId=EngineInfo.SqliteSourceId,managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(ExtensionsBench).Assembly.Location),nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/extensions/pumadb_extensions_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/extensions/libpumadb_extensions_bench.so" : "artifacts/native/extensions/libpumadb_extensions_bench.dylib"))),environment=new{os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")},method=new{warmups=3,repeats=7,collectBeforeSample,slowdownFormula="managed.elapsedMs/native.elapsedMs",fixture="1000 deterministic rows, 5 fixed text documents/modular spatial coordinates; identical SQL; cache=483 pages; setup/open/prepare/verification excluded; bindings and COMMIT/index flush included; query and final-state checksums verified; alternating order; native timing stays inside C."},measurements};Directory.CreateDirectory(Path.GetDirectoryName(output)!);File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static string Fixture(string module,string options)
    {
        var b=new StringBuilder("PRAGMA cache_size=483;"+(module=="rtree"?"CREATE VIRTUAL TABLE t USING rtree(id,x0,x1,y0,y1);BEGIN;":"CREATE VIRTUAL TABLE t USING "+module+"(body"+options+");BEGIN;"));
        string[] corpus=["database engine transaction wal commit","search text unicode phrase query","database engine index page cache","spatial tree coordinates range query","transaction rollback wal durability"];
        for(int i=1;i<=1000;i++){int x=i*73%1000,y=i*137%1000;b.Append(module=="rtree"?$"INSERT INTO t VALUES({i},{x},{x+10},{y},{y+10});":$"INSERT INTO t(rowid,body) VALUES({i},'{corpus[i%corpus.Length]}');");}return b.Append("COMMIT;").ToString();
    }
    private static void Delete(string path){if(path!=":memory:")foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    private static double Median(List<double> values)=>values.Order().ElementAt(values.Count/2);
    private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
