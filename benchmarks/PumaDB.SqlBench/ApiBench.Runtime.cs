using System.Runtime.InteropServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

internal static partial class ApiBench
{
    // Additional runtime-history controls. The original --api population,
    // counts, warmups, repetitions and archived harness remain unchanged.
    internal static void RunHistory(string root,string output)
    {
        string[] names=["scalar_callback","aggregate_callback","window_callback","custom_collation_sort","bind_and_columns","column_metadata","trace_scan","progress_scan","client_data","format_helper","custom_collation_distinct","scalar_callback_scan","multiple_window_callbacks","custom_collation_partitions"];
        int[] counts=[10000,100,20,50,10000,20000,25,25,20000,10000,10,100,20,10];
        List<object> measurements=[];
        for(int kind=0;kind<names.Length;kind++)
        {
            RunPhase("first-operation",1,0,1);
            RunPhase("sustained",counts[kind],30,7);
            void RunPhase(string phase,int operations,int warmups,int repetitions)
            {
                List<double> native=[],managed=[],allocated=[];List<object> samples=[];
                for(int run=-warmups;run<repetitions;run++)
                {
                    double nm=0,mm=0;long ns=0,ms=0,nh=0,mh=0,bytes=0;
                    void N(){int code=NativeRun(kind,operations,out nm,out ns,out nh);if(code!=0)throw new Exception("Native API history failed: "+code);}
                    void M(){(mm,ms,mh,bytes)=ManagedRun(kind,operations);}
                    if(((kind+run)&1)==0){N();M();}else{M();N();}
                    if(ns!=ms || kind==6 && nh!=mh || kind==7 && (nh==0 || mh==0))
                        throw new Exception($"API history mismatch: {names[kind]}/{phase}, {ns}/{ms}");
                    if(run<0)continue;
                    native.Add(nm);managed.Add(mm);allocated.Add(bytes);
                    samples.Add(new{run,nativeFirst=((kind+run)&1)==0,nativeMs=nm,managedMs=mm,allocatedBytes=bytes,checksum=ms,nativeHooks=nh,managedHooks=mh});
                }
                double n=Median(native),m=Median(managed);
                measurements.Add(new{workload=names[kind],phase,operationsPerRepeat=operations,warmups,repeats=repetitions,
                    native=new{elapsedMs=n,samplesMs=native},managed=new{elapsedMs=m,samplesMs=managed,allocatedBytesPerOperation=Median(allocated)/operations},
                    slowdown=n>0 ? (double?)(m/n) : null,ratioUnavailable=n>0 ? null : "Native duration below timer resolution",samples});
                Console.WriteLine($"{names[kind]}/{phase}: {m/n:F3}x ({m:F4}/{n:F4} ms)");
            }
        }
        var report=new{kind="m17-api-runtime-histories",sqliteSourceId=EngineInfo.SqliteSourceId,
            managedAssemblySha256=Hash(typeof(Database).Assembly.Location),harnessSha256=Hash(typeof(ApiBench).Assembly.Location),
            nativeHelperSha256=Hash(Path.Combine(root,(OperatingSystem.IsWindows() ? "artifacts/native/api/pumadb_api_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/api/libpumadb_api_bench.so" : "artifacts/native/api/libpumadb_api_bench.dylib"))),
            environment=new{architecture=RuntimeInformation.ProcessArchitecture.ToString(),runtime=RuntimeInformation.FrameworkDescription,tieredCompilation=Environment.GetEnvironmentVariable("DOTNET_TieredCompilation")},
            method="Supplemental complete 14-case API history. Each first-operation row is one execution, without workload warmup, within this whole process history; earlier cases may have compiled shared code. Setup and prepare remain outside timing, as in --api. This is not isolated process startup. Sustained rows use the original operation counts, 30 whole-batch warmups and seven alternating samples to expose later tier/PGO behavior. No forced GC. These rows never replace original --api timing or the original 448 population. First-operation pairs are observations, not confidence intervals.",
            measurements};
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true})+"\n");
    }
}
