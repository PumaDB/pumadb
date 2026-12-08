using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

internal static class M15QueryDiagnostics
{
    private sealed record Case(string Name,string Sql,int Rows,int Width,long Budget=16*1024*1024);
    internal static void Run(string root,string output)
    {
        List<Case> cases=[];
        foreach(int rows in new[]{2000,20000})foreach(int width in new[]{0,1024})
        {
            string tail=width==0?"":",b";
            cases.Add(new($"median32_{rows}_width{width}",$"SELECT id,median(v) OVER(ORDER BY id ROWS 31 PRECEDING){tail} FROM t",rows,width));
            cases.Add(new($"percentile128_{rows}_width{width}",$"SELECT id,percentile_cont(v,0.25) OVER(ORDER BY id ROWS 127 PRECEDING){tail} FROM t",rows,width));
        }
        foreach(long budget in new[]{1024L,16*1024*1024})foreach(var (name,sql) in new[]{
            ("group","SELECT k,sum(v),avg(v) FROM t GROUP BY k ORDER BY k"),
            ("distinct","SELECT DISTINCT v FROM t ORDER BY v"),
            ("sort","SELECT id,v FROM t ORDER BY v,id"),
            ("topn","SELECT id,v FROM t ORDER BY v,id LIMIT 32"),
            ("compound","SELECT v FROM t WHERE k=0 UNION SELECT v FROM t WHERE k=1 ORDER BY 1"),
            ("recursive","WITH RECURSIVE c(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM c WHERE n<2000) SELECT sum(n) FROM c")})
            cases.Add(new($"{name}_budget{budget}",sql,2000,0,budget));
        foreach(var (name,sql) in new[]{
            ("filtered_dense","SELECT median(v) FILTER(WHERE k%3=0) FROM t"),
            ("filtered_sparse","SELECT median(v) FILTER(WHERE id%997=0) FROM t"),
            ("filtered_empty","SELECT median(v) FILTER(WHERE id<0) FROM t"),
            ("range","SELECT median(v),sum(v),count(*) FROM t WHERE k>=2 AND k<4"),
            ("correlated","SELECT id,(SELECT sum(y.v) FROM t y WHERE y.k=t.k) FROM t WHERE id<=32 ORDER BY id"),
            ("aux_constant","SELECT m15_aux(v,'constant') FROM t"),
            ("json_sparse","SELECT e.value FROM json_each(?1) e WHERE e.key='k999'"),
            ("json_fullkey","SELECT e.value FROM json_tree(?1) e WHERE e.fullkey='$.k999'"),
            ("json_broad","SELECT e.key,e.value FROM json_each(?1) e")})
            cases.Add(new(name,sql.Replace("?1","'"+"{"+string.Join(',',Enumerable.Range(0,1000).Select(i=>$"\"k{i}\":{i}"))+"}'"),2000,0));
        // Additional escaped-text controls keep the original 29 diagnostics
        // intact. Both engines receive identical text and hash owned results.
        string escaped="["+string.Join(',',Enumerable.Repeat("\"line\\n\\u0000\\ud83d\\ude00\"",1000))+"]";
        cases.Add(new("json_escaped_values","SELECT value,atom FROM json_each('"+escaped+"')",2000,0));
        string labels="{"+string.Join(',',Enumerable.Range(0,1000).Select(i=>$"\"\\u006b{i}\":{i}"))+"}";
        cases.Add(new("json_escaped_labels","SELECT value FROM json_each('"+labels+"') WHERE key='k999'",2000,0));
        string largeEscaped="["+string.Join(',',Enumerable.Repeat("\""+string.Concat(Enumerable.Repeat("\\u0061",2048))+"\"",32))+"]";
        cases.Add(new("json_escaped_large","SELECT value,atom FROM json_each('"+largeEscaped+"')",2000,0));
        List<object> measurements=[];string? only=Environment.GetEnvironmentVariable("PUMADB_M15_DIAGNOSTIC_ONLY");
        // Opt-in M19 diagnostics do not change the established 32 identities.
        // The paired runner supplies this same harness to both frozen engines.
        if(only is not null && only.Split(',').Any(name=>name.StartsWith("m19_",StringComparison.Ordinal)))
        {
            cases.Add(new("m19_correlated_autoindex","SELECT p.id,(SELECT d.v FROM(SELECT DISTINCT k,v FROM t) d WHERE d.k=p.k ORDER BY d.v) FROM t p WHERE p.id<=64 ORDER BY p.id",2000,0));
            cases.Add(new("m19_correlated_autoindex_spill","SELECT p.id,(SELECT d.v FROM(SELECT DISTINCT k,v FROM t) d WHERE d.k=p.k ORDER BY d.v) FROM t p WHERE p.id<=64 ORDER BY p.id",2000,0,1024));
            cases.Add(new("m19_having_index","SELECT k,sum(v) FROM t GROUP BY k HAVING k=7 AND sum(v)>0",20000,0));
            cases.Add(new("m19_having_expression","SELECT k+1,sum(v) FROM t GROUP BY k+1 HAVING k+1=8",20000,0));
            cases.Add(new("m19_having_derived","SELECT k,s FROM(SELECT k,sum(v) s FROM t GROUP BY k) WHERE k=7",20000,0));
            cases.Add(new("m19_having_nocase_control","SELECT k,sum(v) FROM t GROUP BY k COLLATE nocase HAVING k=7",20000,0));
            cases.Add(new("m19_tuple_list","SELECT id FROM t WHERE (k,v) IN((0,100),(1,200),(2,300),(3,400))",20000,0));
            cases.Add(new("m19_tuple_subquery","SELECT id FROM t WHERE (k,v) IN(SELECT k,v FROM t WHERE id<=8)",20000,0));
            cases.Add(new("m19_exists","SELECT count(*) FROM t a,t b WHERE a.id<=256 AND b.id<=64 AND EXISTS(SELECT 1 FROM t p WHERE p.id IN(2,4,8) AND p.id=b.id)",2000,0));
            cases.Add(new("m19_exists_shadow","SELECT count(*) FROM t a,t b WHERE a.id<=256 AND b.id<=64 AND EXISTS(SELECT 1 FROM t a WHERE a.id IN(2,4,8) AND a.id=b.id)",2000,0));
            cases.Add(new("m19_tuple_range","SELECT id FROM t WHERE (k,v) BETWEEN (7,1005) AND (7,1008)",20000,0));
            cases.Add(new("m19_tuple_range_reverse","SELECT id FROM t WHERE (k,v) BETWEEN (7,1005) AND (7,1008) ORDER BY k DESC,v DESC",20000,0));
            cases.Add(new("m19_window_index_order","SELECT id,sum(v) OVER(PARTITION BY k ORDER BY v,id ROWS 4 PRECEDING) FROM t",2000,0));
            cases.Add(new("m19_window_shared_order","SELECT sum(v) OVER(ORDER BY v+1 ROWS 4 PRECEDING),sum(v) OVER(ORDER BY v+1 RANGE 4 PRECEDING),sum(v) OVER(ORDER BY v+1 GROUPS 4 PRECEDING) FROM t",2000,0));
            cases.Add(new("m19_window_range","SELECT id,sum(v) OVER(ORDER BY v RANGE 30 PRECEDING) FROM t",2000,0));
            cases.Add(new("m19_window_virtual_order","SELECT sum(value) OVER(ORDER BY rowid) FROM json_each('[2,1,4,3,5,8,7,6,9,10]')",2000,0));
            cases.Add(new("m19_window_partition_filter","SELECT id,s,n FROM(SELECT id,k,sum(v) OVER(PARTITION BY k) s,row_number() OVER(PARTITION BY k ORDER BY id) n FROM t)q WHERE k=7",2000,0));
            // Native empty executions can fall below the helper clock's
            // resolution. Correlate 32 probes and hash every (n,NULL) result;
            // both engines execute the identical full query, without floors
            // or substitutions for an unmeasurable native duration.
            static string Probes(string sql)=>"WITH RECURSIVE probes(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM probes WHERE n<32) SELECT n,("+sql+" AND probes.n>0) FROM probes";
            cases.Add(new("m19_null_impossible_probes32",Probes("SELECT id FROM t NOT INDEXED WHERE id IS NULL"),1000,0));
            cases.Add(new("m19_null_derived_probes32",Probes("SELECT id FROM(SELECT * FROM t NOT INDEXED) WHERE id IS NULL"),1000,0));
            cases.Add(new("m19_null_outer_join_probes32",Probes("SELECT a.id FROM t a NOT INDEXED LEFT JOIN t b NOT INDEXED WHERE a.k=b.k AND b.id IS NULL"),1000,0));
            cases.Add(new("m19_null_outer_nullable_probes32",Probes("SELECT a.id FROM t a NOT INDEXED LEFT JOIN t b NOT INDEXED WHERE a.k=b.k AND b.k IS NULL"),1000,0));
            cases.Add(new("m19_null_correlated_probes32",Probes("SELECT a.id FROM t a NOT INDEXED WHERE EXISTS(SELECT 1 FROM t b NOT INDEXED WHERE b.v=450 AND a.k IS NULL)"),1000,0));
        }
        foreach(var test in cases.Where(c=>only is null || only.Split(',').Contains(c.Name)))
        {
            M15Native.Check(M15Native.Open(":memory:",out var native));
            try
            {
                string setup="CREATE TABLE t(id INTEGER PRIMARY KEY,k,v,b);CREATE INDEX ti ON t(k,v);"+
                    $"WITH RECURSIVE c(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM c WHERE i<{test.Rows}) INSERT INTO t SELECT i,i%8,(i*71)%1009,zeroblob({test.Width}) FROM c;";
                M15Native.Exec(native,setup);
                // Use the identical native image. Large fixture construction
                // must not exhaust the private write-undo file before timing.
                using var db=Database.Deserialize(M15Native.Image(native),new(){QueryMemoryBytes=test.Budget});
                using var callback=db.RegisterScalar("m15_aux",2,(c,a)=>{if(c.GetAuxData<object>(1) is null)c.SetAuxData(1,new object());c.SetResult(a[0]);});
                using var statement=db.Prepare(test.Sql).Statement!;nint ns=M15Native.Prepare(native,test.Sql);
                try
                {
                    List<double> nt=[],mt=[],nf=[],mf=[];List<long> allocated=[],nativePeaks=[];ulong hash=0;long count=0;
                    for(int run=-3;run<7;run++)
                    {
                        M15Native.QueryMetrics n=default,m=default;long bytes=0;
                        void Native(){M15Native.Check(M15Native.Query(ns,out n),native);}
                        void Managed(){long before=GC.GetAllocatedBytesForCurrentThread();m=ManagedRun(statement);bytes=GC.GetAllocatedBytesForCurrentThread()-before;}
                        if((run&1)==0){Native();Managed();}else{Managed();Native();}
                        if(n.Rows!=m.Rows || n.Hash!=m.Hash)throw new InvalidOperationException($"Diagnostic parity failed: {test.Name}: {n.Rows}/{m.Rows} {n.Hash}/{m.Hash}");
                        hash=n.Hash;count=n.Rows;
                        if(run>=0){nt.Add(n.Total);mt.Add(m.Total);nf.Add(n.First);mf.Add(m.First);allocated.Add(bytes);nativePeaks.Add(n.Peak);}
                    }
                    long sampled=Retained(statement);
                    double ntime=Median(nt),mtime=Median(mt);
                    measurements.Add(new{workload=test.Name,rows=test.Rows,width=test.Width,queryMemoryBytes=test.Budget,sql=test.Sql,expectedHash=hash,expectedRows=count,
                        native=new{elapsedMs=ntime,samplesMs=nt,firstRowMs=Median(nf),firstRowSamplesMs=nf,allocatorHighWaterBytes=nativePeaks},
                        managed=new{elapsedMs=mtime,samplesMs=mt,firstRowMs=Median(mf),firstRowSamplesMs=mf,allocatedBytesPerRepeat=allocated,sampledRetainedHeapIncreaseBytes=sampled},slowdown=mtime/ntime});
                    Console.WriteLine($"{test.Name}: {mtime/ntime:F3}x; first row {Median(mf):F4}/{Median(nf):F4} ms; retained sample {sampled}");
                }
                finally{M15Native.Check(M15Native.Finalize(ns));}
            }
            finally{M15Native.Check(M15Native.Close(native));}
        }
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output,JsonSerializer.Serialize(new{kind="m15-query-diagnostics",sqliteSourceId=EngineInfo.SqliteSourceId,
            managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(M15QueryDiagnostics).Assembly.Location),
            nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/m15-diagnostics/pumadb_m15_diagnostics.dll" : OperatingSystem.IsLinux() ? "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.so" : "artifacts/native/m15-diagnostics/libpumadb_m15_diagnostics.dylib"))),
            method="3 warmups/7 alternating paired samples. Identical native-generated images, deserialized outside timing. Preparation excluded. Native row loop/hashing in C. First row and completion timed separately. Managed allocation is thread allocation. Retained heap is an untimed forced-GC sample at first row and each 1024 rows (lower bound on peak); native allocator high-water includes connection state. These memory metrics are not equivalent allocator measurements. Query memory controls apply only to PumaDB; native uses its default sorter policy. Original qualification controls are retained separately.",measurements},new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
    internal static M15Native.QueryMetrics ManagedRun(Statement statement)
    {
        M15Native.QueryMetrics result=default;long start=Stopwatch.GetTimestamp();ResultCode code;
        while((code=statement.Step())==ResultCode.Row)
        {
            if(result.Rows++==0)result.First=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            ulong hash=Hash64(14695981039346656037UL,(uint)statement.ColumnCount);
            for(int c=0;c<statement.ColumnCount;c++)
            {
                var type=statement.GetColumnType(c);hash=HashByte(hash,(byte)type);
                if(type==ColumnType.Integer)hash=Hash64(hash,unchecked((ulong)statement.GetInt64(c)));
                else if(type==ColumnType.Real)hash=Hash64(hash,BitConverter.DoubleToUInt64Bits(statement.GetDouble(c)));
                else if(type is ColumnType.Text or ColumnType.Blob)
                {var bytes=type==ColumnType.Text?statement.GetTextUtf8(c):statement.GetBlob(c);hash=Hash64(hash,(uint)bytes.Length);foreach(byte b in bytes)hash=HashByte(hash,b);}
            }
            result.Hash=unchecked(result.Hash+hash);
        }
        result.Total=Stopwatch.GetElapsedTime(start).TotalMilliseconds;if(result.Rows==0)result.First=result.Total;
        if(code!=ResultCode.Done || statement.Reset()!=ResultCode.Ok)throw new InvalidOperationException(code.ToString());return result;
    }
    private static long Retained(Statement statement)
    {
        long start=GC.GetTotalMemory(true),peak=start;int rows=0;ResultCode code;
        while((code=statement.Step())==ResultCode.Row)if(rows++%1024==0)peak=Math.Max(peak,GC.GetTotalMemory(true));
        if(code!=ResultCode.Done || statement.Reset()!=ResultCode.Ok)throw new InvalidOperationException(code.ToString());return Math.Max(0,peak-start);
    }
    internal static double Median(IEnumerable<double> values)=>values.Order().ElementAt(values.Count()/2);
    internal static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static ulong HashByte(ulong hash,byte b)=>unchecked((hash^b)*1099511628211UL);
    private static ulong Hash64(ulong hash,ulong value){for(int i=0;i<8;i++){hash=HashByte(hash,(byte)value);value>>=8;}return hash;}
}
