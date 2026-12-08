using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

internal static partial class FtsLookupBench
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Metrics { internal double ElapsedMs,FirstMs,P95Ms; internal long Checksum; }
    [LibraryImport("pumadb_extensions_bench",EntryPoint="pumadb_fts_lookup_fixture",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int Fixture(string path,string sql);
    [LibraryImport("pumadb_extensions_bench",EntryPoint="pumadb_fts_lookup",StringMarshalling=StringMarshalling.Utf8)]
    private static partial int NativeRun(string path,string sql,int count,int rows,int rotating,out Metrics result);
    private sealed record Case(string Name,string Sql,int Count=1,int Rows=20000,bool Rotating=false,string Options="",int Batches=1,int PageSize=0,bool WithoutDoclistIndex=false);
    internal static void Run(string root,string output)
    {
        const string rare="SELECT coalesce(sum(rowid),0) FROM t WHERE t MATCH ('token'||?1)";
        const string common="SELECT sum(rowid) FROM t WHERE t MATCH 'database'";
        // The rotating parameter starts at 1. Complete the first scan so the
        // managed decoded cache is populated, then measure 999 limited queries.
        // Both engines execute the identical SQL and binding sequence, including
        // the initial scan in elapsed time, allocation and result checksums.
        const string cachedLimit=" LIMIT CASE WHEN ?1=1 THEN -1 ELSE 1 END";
        Case[] cases=[new("rare-small",rare,Rows:2000),new("rare-cold",rare),new("absent-cold","SELECT count(*) FROM t WHERE t MATCH 'unrepresented'"),
            new("rare-warm",rare,1000),new("rotating-terms",rare,1000,Rotating:true),new("common-cold",common),new("common-warm",common,50),
            new("phrase-cold","SELECT sum(rowid) FROM t WHERE t MATCH ('\"token'||?1||' database\"')"),
            new("phrase-warm","SELECT sum(rowid) FROM t WHERE t MATCH ('\"token'||?1||' database\"')",1000),
            new("common-large-cold",common,Rows:60000),new("common-large-warm",common,50,Rows:60000),
            new("common-limit","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1",Rows:60000),
            new("boolean-cold","SELECT sum(rowid) FROM t WHERE t MATCH ('token'||?1||' OR token19')"),
            new("prefix-cold","SELECT sum(rowid) FROM t WHERE t MATCH 'token197*'"),
            new("prefix-indexed","SELECT sum(rowid) FROM t WHERE t MATCH 'café*'"),
            new("rank-cold","SELECT rowid FROM t WHERE t MATCH ('token'||?1||' OR token19') ORDER BY rank,rowid LIMIT 10"),
            new("detail-none",rare,Options:",detail=none"),new("detail-column",rare,Options:",detail=column"),
            new("contentless-deleted",rare,Options:",content='',contentless_delete=1"),
            new("common-limit-warm","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1",1000,Rows:60000),
            new("common-limit-none","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1",Rows:60000,Options:",detail=none"),
            new("common-limit-column","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1",Rows:60000,Options:",detail=column"),
            new("common-limit-deleted","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1",Rows:60000,Options:",content='',contentless_delete=1"),
            new("common-limit-segments","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1",Rows:60000,Batches:8),
            new("common-limit-offset","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid LIMIT 1 OFFSET 59990",Rows:60000),
            new("common-limit-rowid","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid>=59990 ORDER BY rowid LIMIT 1",Rows:60000),
            new("common-limit-desc","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000),
            new("common-desc-warm","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",1000,Rows:60000),
            new("common-desc-none","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000,Options:",detail=none"),
            new("common-desc-column","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000,Options:",detail=column"),
            new("common-desc-deleted","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000,Options:",content='',contentless_delete=1"),
            new("common-desc-segments","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000,Batches:8),
            new("common-desc-scan","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC",Rows:60000),
            new("common-desc-rowid","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid<=10 ORDER BY rowid DESC LIMIT 1",Rows:60000),
            new("common-rowid-segments","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid>=59990 ORDER BY rowid LIMIT 1",Rows:60000,Batches:8),
            new("common-rowid-multilevel","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid>=59990 ORDER BY rowid LIMIT 1",Rows:60000,PageSize:64),
            new("common-desc-multilevel","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000,PageSize:64),
            new("common-rowid-no-index","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid>=59990 ORDER BY rowid LIMIT 1",Rows:60000,WithoutDoclistIndex:true),
            new("common-desc-no-index","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC LIMIT 1",Rows:60000,WithoutDoclistIndex:true),
            new("cached-desc","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC"+cachedLimit,1000,60000,true),
            new("cached-asc","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid"+cachedLimit,1000,60000,true),
            new("cached-rowid","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid>=?1 ORDER BY rowid"+cachedLimit,1000,60000,true),
            new("cached-desc-rowid","SELECT rowid FROM t WHERE t MATCH 'database' AND rowid<=60001-?1 ORDER BY rowid DESC"+cachedLimit,1000,60000,true),
            new("cached-column","SELECT rowid FROM t WHERE t MATCH 'body:database' ORDER BY rowid DESC"+cachedLimit,1000,60000,true),
            new("cached-prefix","SELECT rowid FROM t WHERE t MATCH 'café*' ORDER BY rowid DESC"+cachedLimit,1000,60000,true),
            new("cached-none","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC"+cachedLimit,1000,60000,true,",detail=none"),
            new("cached-column-detail","SELECT rowid FROM t WHERE t MATCH 'body:database' ORDER BY rowid DESC"+cachedLimit,1000,60000,true,",detail=column"),
            new("cached-deleted","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC"+cachedLimit,1000,60000,true,",content='',contentless_delete=1"),
            new("cached-desc-scan","SELECT rowid FROM t WHERE t MATCH 'database' ORDER BY rowid DESC",50,60000)];
        string? only=Environment.GetEnvironmentVariable("PUMADB_FTS_LOOKUP_ONLY");List<object> measurements=[];
        string directory=Path.Combine(Path.GetTempPath(),"pumadb-fts-lookup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
        Dictionary<(int,string,int,int,bool),string> fixtures=[];
        try
        {
            foreach(var test in cases)
            {
                if(only is not null && !only.Split(',').Contains(test.Name))continue;
                if(!fixtures.TryGetValue((test.Rows,test.Options,test.Batches,test.PageSize,test.WithoutDoclistIndex),out string? path))
                {
                    path=Path.Combine(directory,"fixture"+fixtures.Count+".db");
                    var setup=new StringBuilder("PRAGMA journal_mode=WAL;CREATE VIRTUAL TABLE t USING fts5(body,title,prefix='4'"+test.Options+");");
                    if(test.PageSize>0)setup.Append("INSERT INTO t(t,rank) VALUES('pgsz',"+test.PageSize+");");
                    if(test.Batches>1)setup.Append("INSERT INTO t(t,rank) VALUES('automerge',0);INSERT INTO t(t,rank) VALUES('crisismerge',1000);");setup.Append("BEGIN;");
                    for(int i=1;i<=test.Rows;i++){setup.Append($"INSERT INTO t(rowid,body,title) VALUES({i},'token{i} database engine café group{i%47}','title{i%101}');");if(i<test.Rows && i%(test.Rows/test.Batches)==0)setup.Append("COMMIT;BEGIN;");}
                    setup.Append("COMMIT;");
                    if(test.Options.Contains("contentless_delete",StringComparison.Ordinal))setup.Append("INSERT INTO t(t,rank) VALUES('deletemerge',0);DELETE FROM t WHERE rowid%7=0;");
                    // Optional accelerators are absent from managed-written
                    // segments. Keep that fallback visible on identical leaves.
                    if(test.WithoutDoclistIndex)setup.Append("UPDATE t_idx SET pgno=pgno&-2;DELETE FROM t_data WHERE (id&68719476736)!=0;INSERT INTO t(t) VALUES('integrity-check');");
                    if(Fixture(path,setup.ToString())!=0)throw new Exception("Native lookup fixture failed.");fixtures[(test.Rows,test.Options,test.Batches,test.PageSize,test.WithoutDoclistIndex)]=path;
                }
                List<object> samples=[];List<double> nTimes=[],mTimes=[],allocated=[],retained=[],first=[],p95=[];long checksum=0;
                for(int run=-3;run<7;run++)
                {
                    Metrics n=default,m=default;long bytes=0,live=0;
                    void N(){if(NativeRun(path,test.Sql,test.Count,test.Rows,test.Rotating?1:0,out n)!=0)throw new Exception("Native lookup failed.");}
                    void M()
                    {
                        using var db=Database.Open(path,new(){Storage=new(){CachePages=483,CheckpointOnClose=false}});db.Execute("BEGIN");
                        using var s=db.Prepare(test.Sql).Statement??throw new Exception(db.LastError?.Message);
                        double[] times=new double[test.Count];long beforeLive=GC.GetTotalMemory(true),before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
                        for(int i=0;i<test.Count;i++)
                        {
                            long op=Stopwatch.GetTimestamp();if(s.ParameterCount>0)s.Bind(1,test.Rotating?1+(i*7919%test.Rows):test.Rows/2);
                            ResultCode rc;while((rc=s.Step())==ResultCode.Row)m.Checksum+=s.GetInt64(0);if(rc!=ResultCode.Done)throw new Exception(db.LastError?.Message);s.Reset();times[i]=Stopwatch.GetElapsedTime(op).TotalMilliseconds;
                        }
                        m.ElapsedMs=Stopwatch.GetElapsedTime(start).TotalMilliseconds;bytes=GC.GetAllocatedBytesForCurrentThread()-before;
                        live=GC.GetTotalMemory(true)-beforeLive;m.FirstMs=times[0];Array.Sort(times);m.P95Ms=times[(times.Length*95-1)/100];GC.KeepAlive(db);
                    }
                    if((run&1)==0){N();M();}else{M();N();}if(n.Checksum!=m.Checksum)throw new Exception($"Lookup mismatch {test.Name}: {n.Checksum}/{m.Checksum}");checksum=m.Checksum;
                    if(run>=0){nTimes.Add(n.ElapsedMs);mTimes.Add(m.ElapsedMs);allocated.Add(bytes);retained.Add(live);first.Add(m.FirstMs);p95.Add(m.P95Ms);samples.Add(new{run,nativeFirst=(run&1)==0,nativeMs=n.ElapsedMs,managedMs=m.ElapsedMs,nativeFirstMs=n.FirstMs,managedFirstMs=m.FirstMs,nativeP95Ms=n.P95Ms,managedP95Ms=m.P95Ms,allocatedBytes=bytes,retainedBytes=live,checksum});}
                }
                double nMedian=Median(nTimes),mMedian=Median(mTimes);
                Console.WriteLine($"fts5/{test.Name}: {mMedian/nMedian:F3}x ({mMedian:F3}/{nMedian:F3} ms), {Median(allocated):F0} B total, {Median(retained):F0} B retained");
                measurements.Add(new{workload=test.Name,rows=test.Rows,batches=test.Batches,ftsPageSize=test.PageSize,withoutDoclistIndex=test.WithoutDoclistIndex,sql=test.Sql,tableOptions=test.Options,operationsPerRepeat=test.Count,rotating=test.Rotating,native=new{elapsedMs=nMedian,samplesMs=nTimes},managed=new{elapsedMs=mMedian,samplesMs=mTimes,allocatedBytes=Median(allocated),retainedBytes=Median(retained),firstMs=Median(first),p95Ms=Median(p95)},slowdown=mMedian/nMedian,checksum,samples});
            }
            var report=new{schemaVersion=1,kind="paired-fts5-lookup",measuredAtUtc=DateTimeOffset.UtcNow,sqliteVersion=EngineInfo.SqliteVersion,sqliteSourceId=EngineInfo.SqliteSourceId,managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(FtsLookupBench).Assembly.Location),nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/extensions/pumadb_extensions_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/extensions/libpumadb_extensions_bench.so" : "artifacts/native/extensions/libpumadb_extensions_bench.dylib"))),environment=new{os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")},method=new{warmups=3,repeats=7,slowdownFormula="managed.elapsedMs/native.elapsedMs",fixture="Same native-generated WAL database; 2 indexed columns, prefix=4, default merge settings except deletion case deletemerge=0 and the eight-batch case disables automerge/crisismerge. Reopen each sample, cache=483, OS cache warm. Open/prepare/BEGIN excluded; all bind/step/reset included. Warm cases include the first cold query. GC before/after timing measures approximate managed retained heap delta; no GC within timing. Native loop stays in C; checksums agree."},measurements};
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
        }
        finally{Directory.Delete(directory,true);}
    }
    private static double Median(List<double> values)=>values.Order().ElementAt(values.Count/2);
    private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
