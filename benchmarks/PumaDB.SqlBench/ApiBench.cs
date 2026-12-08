using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

internal static partial class ApiBench
{
    [LibraryImport("pumadb_api_bench",EntryPoint="pumadb_api_run")]
    private static partial int NativeRun(int kind,int count,out double ms,out long sum,out long hooks);
    private sealed class Sum:WindowFunction
    {
        private long value;
        public override void Step(FunctionContext c,ReadOnlySpan<SqlValue> a)=>value+=a[0].ToInteger();
        public override void Inverse(FunctionContext c,ReadOnlySpan<SqlValue> a)=>value-=a[0].ToInteger();
        public override void Value(FunctionContext c)=>c.SetResult(value);
        public override void Finish(FunctionContext c)=>c.SetResult(value);
    }
    private static readonly string[] Queries=["SELECT m10_twice(?1)","SELECT m10_sum(v) FROM t","SELECT m10_sum(v) OVER(ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) FROM t","SELECT v FROM t ORDER BY label COLLATE m10_reverse LIMIT 16","SELECT ?1,?2,?3","SELECT v,label FROM t","SELECT v FROM t","SELECT v FROM t","","",
        "SELECT count(DISTINCT label COLLATE m10_reverse) FROM t","SELECT m10_twice(v) FROM t",
        "SELECT m10_sum(v) OVER(ORDER BY id ROWS 2 PRECEDING)+m10_sum(v) OVER(ORDER BY id ROWS 4 PRECEDING) FROM t",
        "SELECT row_number() OVER(PARTITION BY label COLLATE m10_reverse ORDER BY id) FROM t"];
    internal static void Run(string root,string output)
    {
        List<object> measurements=[];
        string[] names=["scalar_callback","aggregate_callback","window_callback","custom_collation_sort","bind_and_columns","column_metadata","trace_scan","progress_scan","client_data","format_helper","custom_collation_distinct","scalar_callback_scan","multiple_window_callbacks","custom_collation_partitions"];
        int[] counts=[10000,100,20,50,10000,20000,25,25,20000,10000,10,100,20,10];
        string? only=Environment.GetEnvironmentVariable("PUMADB_API_ONLY");
        for(int kind=0;kind<names.Length;kind++)
        {
            if(only is not null && !only.Split(',').Contains(names[kind],StringComparer.Ordinal))continue;
            List<object> samples=[];List<double> native=[],managed=[],alloc=[];long expected=0;
            for(int run=-3;run<7;run++)
            {
                double nm=0,mm=0;long ns=0,ms=0,nh=0,mh=0,allocated=0;
                void N(){int code=NativeRun(kind,counts[kind],out nm,out ns,out nh);if(code!=0)throw new Exception("Native API benchmark failed: "+code);}
                void M(){(mm,ms,mh,allocated)=ManagedRun(kind,counts[kind]);}
                if((run&1)==0){N();M();}else{M();N();}
                if(ns!=ms || kind==6 && nh!=mh || kind==7 && (nh==0 || mh==0))throw new Exception($"API result mismatch {names[kind]}: {ns}/{ms}, hooks {nh}/{mh}");
                expected=ns;
                if(run>=0){native.Add(nm);managed.Add(mm);alloc.Add(allocated);samples.Add(new{run,nativeFirst=(run&1)==0,nativeMs=nm,managedMs=mm,allocatedBytes=allocated,nativeHooks=nh,managedHooks=mh,checksum=ms});}
            }
            double n=Median(native),m=Median(managed);Console.WriteLine($"API {names[kind]}: {m/n:F3}x; {Median(alloc)/counts[kind]:F1} B/op");
            measurements.Add(new{workload=names[kind],status="measured",operationsPerRepeat=counts[kind],native=new{elapsedMs=n,samplesMs=native},managed=new{elapsedMs=m,samplesMs=managed,allocatedBytesPerOperation=Median(alloc)/counts[kind]},slowdown=m/n,checksum=expected,samples});
        }
        var report=new{schemaVersion=1,kind="paired-managed-api",measuredAtUtc=DateTimeOffset.UtcNow,sqliteVersion=EngineInfo.SqliteVersion,sqliteSourceId=EngineInfo.SqliteSourceId,
            managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(ApiBench).Assembly.Location),nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/api/pumadb_api_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/api/libpumadb_api_bench.so" : "artifacts/native/api/libpumadb_api_bench.dylib"))),
            environment=new{os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")},
            method=new{warmups=3,repeats=7,slowdownFormula="managed.elapsedMs/native.elapsedMs",fixture="Identical private in-memory tables: 1000 rows, id=v=0..999, label=4-digit decimal. Setup/open/close excluded; prepare excluded. Native callbacks execute in C; no per-operation interop.",notes="Progress callbacks count different VM instructions. Metadata returns owned CLR strings versus native borrowed pointers. Format uses common SQL/C printf subset. Allocation is managed thread allocation; not native malloc usage. WAL NORMAL/FULL covered by separate SQL controls."},measurements};
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
    private static (double,long,long,long) ManagedRun(int kind,int count)
    {
        using var db=Database.Open(":memory:");
        using var scalar=db.RegisterScalar("m10_twice",1,(c,a)=>c.SetResult(2*a[0].ToInteger()));
        using var sum=db.RegisterWindow("m10_sum",1,()=>new Sum());using var collation=db.RegisterCollation("m10_reverse",(a,b)=>b.SequenceCompareTo(a));
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v INTEGER,label TEXT);BEGIN");
        using(var insert=Prepare(db,"INSERT INTO t VALUES(?1,?2,?3)"))for(int i=0;i<1000;i++){Check(insert.Bind(1,i));Check(insert.Bind(2,i));Check(insert.BindText(3,i.ToString("D4")));Check(insert.Step(),ResultCode.Done);Check(insert.Reset());}
        db.Execute("COMMIT");using var statement=kind is not (8 or 9)?Prepare(db,Queries[kind]):null;
        long hooks=0,total=0;object marker=new();if(kind==6)db.SetTrace(TraceEvents.Statement|TraceEvents.Row|TraceEvents.Profile,_=>hooks++);if(kind==7)db.SetProgressHandler(100,()=>{hooks++;return false;});if(kind==8)db.SetClientData("key",marker);
        long before=GC.GetAllocatedBytesForCurrentThread();long start=Stopwatch.GetTimestamp();
        for(int i=0;i<count;i++)
        {
            if(kind==8){db.SetClientData("key",marker);if(ReferenceEquals(marker,db.GetClientData<object>("key")))total++;continue;}
            if(kind==9){total+=SqliteUtilities.Format("%08d:%Q",SqlValue.FromInteger(i),SqlValue.FromText("a'b")).Length;continue;}
            if(kind==5){total+=statement!.GetColumnName(0).Length+statement.GetDeclaredType(0)!.Length+statement.GetColumnName(1).Length+statement.GetDeclaredType(1)!.Length;continue;}
            if(kind==0)Check(statement!.Bind(1,i));
            if(kind==4){Check(statement!.Bind(1,i));Check(statement.BindText(2,"café"u8));Check(statement.BindBlob(3,"blob"u8));}
            ResultCode code;while((code=statement!.Step())==ResultCode.Row){total+=statement.GetInt64(0);if(kind==4)total+=statement.GetByteCount(1)+statement.GetByteCount(2);}
            Check(code,ResultCode.Done);Check(statement.Reset());
        }
        double elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;return(elapsed,total,hooks,GC.GetAllocatedBytesForCurrentThread()-before);
    }
    private static Statement Prepare(Database db,string sql){var r=db.Prepare(sql);return r.Statement??throw new Exception(db.LastError?.Message);}
    private static void Check(ResultCode actual,ResultCode expected=ResultCode.Ok){if(actual!=expected)throw new Exception($"{actual}, expected {expected}");}
    private static double Median(List<double> values)=>values.Order().ElementAt(values.Count/2);
    private static string Hash(string path)=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
}
