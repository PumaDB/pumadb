using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

internal static class M17SourceBench
{
    internal static void Run(string root,string output)
    {
        var rows=new List<object>();
        string? only=Environment.GetEnvironmentVariable("PUMADB_M17_SOURCE_ONLY");
        foreach(string scenario in new[]{"first-use","repeated","changing","alternating","uncached-large"})
        foreach(bool readSql in new[]{false,true})Measure(scenario,readSql);
        foreach(bool readSql in new[]{false,true})Measure("batch",readSql);
        File.WriteAllText(output,JsonSerializer.Serialize(new
        {
            kind="m17-source-ownership",managedAssemblySha256=Hash(typeof(Database).Assembly.Location),
            harnessSha256=Hash(typeof(M17SourceBench).Assembly.Location),sqliteSourceId=EngineInfo.SqliteSourceId,
            method="Supplemental population, separate from original 448. Two process pairs; each process alternates native/managed batches, 2 warmups and 7 timed samples. Connections and encoded inputs are created outside timing. Non-batch phase execute means prepare/finalize only; batch execute includes full statement execution. First-use uses a distinct open connection for each prepare; it is not cold-process JIT. Native preparation uses direct prepare/finalize P/Invokes per operation, unlike the original single C batch boundary. Both verify tails and success. Full-SQL controls consume every managed suffix; native retains its original first-statement SQL contract. Batch consumes all statements; managed full-SQL consumption uses a trace callback. Timed allocation and GC include ownership and deferred materialization. Retained-byte deltas force full collections outside timing and include connection state; negative/noisy deltas are preserved.",
            measurements=rows
        },new JsonSerializerOptions{WriteIndented=true})+"\n");
        void Measure(string scenario,bool readSql)
        {
            if(only is not null && only!=scenario)return;
            const string first="SELECT 1;";
            int count=scenario=="batch"?8:scenario=="uncached-large"?32:256;
            string[] text=Enumerable.Range(0,count).Select(i=>scenario=="batch"?string.Concat(Enumerable.Repeat(first,1000)):
                first+new string(' ',scenario=="uncached-large"?96000:10000)+(scenario=="changing"?i.ToString("D8"):scenario=="alternating"?(i%2).ToString("D8"):"00000000")).ToArray();
            byte[][] bytes=text.Select(Encoding.UTF8.GetBytes).ToArray();
            var native=new double[7];var managed=new double[7];var allocated=new long[7];var retained=new long[7];var collections=new int[7][];
            ulong expected=scenario=="batch"?readSql?(ulong)count*(ulong)(first.Length*1000L*1001/2):(ulong)count:
                (ulong)count*(uint)first.Length+(readSql?(ulong)text.Sum(t=>t.Length):0);
            for(int repeat=-2;repeat<7;repeat++)
            {
                if((repeat&1)==0){RunNative(repeat);RunManaged(repeat);}else{RunManaged(repeat);RunNative(repeat);}
            }
            rows.Add(new{workload=scenario,phase=readSql?"full-sql":"execute",status="measured",operationsPerRepeat=count,
                statementsPerOperation=scenario=="batch"?1000:1,inputUtf8Bytes=bytes[0].Length,checksum=expected,
                native=new{elapsedMs=Median(native),samplesMs=native},
                managed=new{elapsedMs=Median(managed),samplesMs=managed,allocatedBytesPerRepeat=allocated,collections,retainedBytesAfterFullGc=retained},
                slowdown=Median(managed)/Median(native)});
            void RunManaged(int repeat)
            {
                int connections=scenario=="first-use"?count:1;
                var dbs=Enumerable.Range(0,connections).Select(_=>Database.Open(":memory:")).ToArray();
                ulong checksum=0;
                if(scenario=="batch" && readSql)dbs[0].SetTrace(TraceEvents.Statement,e=>checksum+=(uint)e.Statement!.Sql.Length);
                try
                {
                    long beforeRetained=GC.GetTotalMemory(true),before=GC.GetAllocatedBytesForCurrentThread();
                    int[] gc=Enumerable.Range(0,3).Select(GC.CollectionCount).ToArray();long started=Stopwatch.GetTimestamp();
                    for(int i=0;i<count;i++)
                    {
                        var db=dbs[connections==1?0:i];
                        if(scenario=="batch"){db.Execute(text[i]);if(!readSql)checksum++;continue;}
                        var result=db.Prepare(bytes[i]);using var statement=result.Statement;
                        if(result.Code!=ResultCode.Ok || statement is null || result.ConsumedUtf8Bytes!=first.Length)throw new Exception("Managed source/tail mismatch");
                        checksum+=(uint)result.ConsumedUtf8Bytes;
                        if(readSql){string actual=statement.Sql;if(actual.Length!=text[i].Length || actual[^1]!=text[i][^1])throw new Exception("Full SQL mismatch");checksum+=(uint)actual.Length;}
                    }
                    double elapsed=Stopwatch.GetElapsedTime(started).TotalMilliseconds;long used=GC.GetAllocatedBytesForCurrentThread()-before;
                    int[] changes=Enumerable.Range(0,3).Select(i=>GC.CollectionCount(i)-gc[i]).ToArray();
                    long retainedBytes=GC.GetTotalMemory(true)-beforeRetained;
                    if(checksum!=expected)throw new Exception($"Managed checksum {checksum} != {expected}");
                    if(repeat>=0){managed[repeat]=elapsed;allocated[repeat]=used;collections[repeat]=changes;retained[repeat]=retainedBytes;}
                }
                finally{foreach(var db in dbs)db.Dispose();}
            }
            unsafe void RunNative(int repeat)
            {
                int connections=scenario=="first-use"?count:1;
                var dbs=Enumerable.Range(0,connections).Select(_=>{if(M17SourceNative.Open(":memory:",out nint db)!=0)throw new Exception("Native open failed");return db;}).ToArray();
                if(dbs.Any(d=>d==0))throw new Exception("Native open failed");
                try
                {
                    ulong checksum=0;long started=Stopwatch.GetTimestamp();
                    for(int i=0;i<count;i++)
                    {
                        nint db=dbs[connections==1?0:i];
                        if(scenario=="batch"){if(M17SourceNative.Exec(db,text[i],0,0,0)!=0)throw new Exception("Native batch failed");checksum+=readSql?(ulong)(first.Length*1000L*1001/2):1;continue;}
                        fixed(byte* source=bytes[i])
                        {
                            int code=M17SourceNative.Prepare(db,source,bytes[i].Length,out nint statement,out nint tail);
                            if(code!=0 || statement==0)throw new Exception("Native prepare failed");
                            int consumed=(int)(tail-(nint)source);if(M17SourceNative.Finalize(statement)!=0 || consumed!=first.Length)throw new Exception("Native tail mismatch");
                            checksum+=(uint)consumed;if(readSql)checksum+=(uint)text[i].Length;
                        }
                    }
                    double elapsed=Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    if(checksum!=expected)throw new Exception("Native checksum mismatch");if(repeat>=0)native[repeat]=elapsed;
                }
                finally{foreach(nint db in dbs)M17SourceNative.Close(db);}
            }
        }
    }
    private static double Median(double[] values)=>values.Order().ElementAt(values.Length/2);
    private static string Hash(string path)=>Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
internal static partial class M17SourceNative
{
    [LibraryImport("pumadb_sql_bench",EntryPoint="sqlite3_open",StringMarshalling=StringMarshalling.Utf8)]
    internal static partial int Open(string path,out nint db);
    [LibraryImport("pumadb_sql_bench",EntryPoint="sqlite3_close")]
    internal static partial int Close(nint db);
    [LibraryImport("pumadb_sql_bench",EntryPoint="sqlite3_exec",StringMarshalling=StringMarshalling.Utf8)]
    internal static partial int Exec(nint db,string sql,nint callback,nint context,nint error);
    [LibraryImport("pumadb_sql_bench",EntryPoint="sqlite3_prepare_v2")]
    internal static unsafe partial int Prepare(nint db,byte* sql,int length,out nint statement,out nint tail);
    [LibraryImport("pumadb_sql_bench",EntryPoint="sqlite3_finalize")]
    internal static partial int Finalize(nint statement);
}
