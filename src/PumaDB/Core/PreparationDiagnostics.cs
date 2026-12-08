using System.Diagnostics;

namespace PumaDB.Core;

// Opt-in investigation build only. Conditional calls (including their arguments)
// disappear completely from ordinary builds; this is not a public API or timer
// on production prepare paths. Diagnostic times include instrumentation overhead.
internal static class PreparationDiagnostics
{
#if PUMADB_PREPARATION_DIAGNOSTICS
    private sealed class Measure
    {
        internal long Calls, Ticks, Bytes;
    }
    private sealed class Frame(string input)
    {
        internal string Input=input, Sql="", Phase="input";
        internal long Started=Stopwatch.GetTimestamp(), Allocated=GC.GetAllocatedBytesForCurrentThread();
        internal readonly Dictionary<string,Measure> Phases=[];
        internal readonly Dictionary<string,long> Counts=[];
    }
    private sealed class Total(string input,string sql)
    {
        public string Input {get;}=input;
        public string Sql {get;}=sql;
        public long Preparations {get;set;}
        public Dictionary<string,long> Counts {get;}=[];
        internal readonly Dictionary<string,Measure> Phases=[];
        internal readonly Dictionary<string,Measure> WarmPhases=[];
        public object[] PhaseTotals=>Phases.OrderBy(p=>p.Key).Select(p=>(object)new
        {phase=p.Key,visits=p.Value.Calls,milliseconds=p.Value.Ticks*1000.0/Stopwatch.Frequency,allocatedBytes=p.Value.Bytes}).ToArray();
        // The first occurrence includes JIT/module/schema initialization.
        // Keep it in totals, but do not mistake it for recurring prepare work.
        public object[] WarmPhaseTotals=>WarmPhases.OrderBy(p=>p.Key).Select(p=>(object)new
        {phase=p.Key,visits=p.Value.Calls,milliseconds=p.Value.Ticks*1000.0/Stopwatch.Frequency,allocatedBytes=p.Value.Bytes}).ToArray();
    }
    [ThreadStatic] private static Stack<Frame>? _frames;
    private static readonly Dictionary<(string,string),Total> Totals=[];
    static PreparationDiagnostics()
    {
        AppDomain.CurrentDomain.ProcessExit+=(_,_)=>
        {
            string? path=Environment.GetEnvironmentVariable("PUMADB_PREPARATION_DIAGNOSTICS");
            if(path is null)return;
            lock(Totals)File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(new
            {
                kind="instrumented-preparation-phases", measuredAtUtc=DateTimeOffset.UtcNow,
                engineSha256=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(typeof(PreparationDiagnostics).Assembly.Location))),
                caveat="Instrumentation changes timing/allocation. Phase times are inclusive of reentrant preparations; use ordinary frozen harnesses for performance acceptance. Counts include warmups and fixture preparation.",
                measurements=Totals.Values.OrderBy(t=>t.Sql).ThenBy(t=>t.Input).ToArray()
            },new System.Text.Json.JsonSerializerOptions{WriteIndented=true})+"\n");
        };
    }
#endif
    [Conditional("PUMADB_PREPARATION_DIAGNOSTICS")]
    internal static void Begin(bool utf8)
    {
#if PUMADB_PREPARATION_DIAGNOSTICS
        (_frames??=new()).Push(new(utf8?"utf8":"string"));
#endif
    }
    [Conditional("PUMADB_PREPARATION_DIAGNOSTICS")]
    internal static void Source(string sql)
    {
#if PUMADB_PREPARATION_DIAGNOSTICS
        if(_frames is {Count:>0})_frames.Peek().Sql=sql;
#endif
    }
    [Conditional("PUMADB_PREPARATION_DIAGNOSTICS")]
    internal static void Mark(string phase)
    {
#if PUMADB_PREPARATION_DIAGNOSTICS
        if(_frames is not {Count:>0})return;
        var frame=_frames.Peek();long now=Stopwatch.GetTimestamp(),bytes=GC.GetAllocatedBytesForCurrentThread();
        if(!frame.Phases.TryGetValue(frame.Phase,out var total))frame.Phases.Add(frame.Phase,total=new());
        total.Calls++;total.Ticks+=now-frame.Started;total.Bytes+=bytes-frame.Allocated;
        frame.Phase=phase;frame.Started=Stopwatch.GetTimestamp();frame.Allocated=GC.GetAllocatedBytesForCurrentThread();
#endif
    }
    [Conditional("PUMADB_PREPARATION_DIAGNOSTICS")]
    internal static void Count(string operation)
    {
#if PUMADB_PREPARATION_DIAGNOSTICS
        if(_frames is {Count:>0}){var counts=_frames.Peek().Counts;counts[operation]=counts.GetValueOrDefault(operation)+1;}
#endif
    }
    [Conditional("PUMADB_PREPARATION_DIAGNOSTICS")]
    internal static void End()
    {
#if PUMADB_PREPARATION_DIAGNOSTICS
        if(_frames is not {Count:>0})return;
        Mark("end");var frame=_frames.Pop();
        lock(Totals)
        {
            var key=(frame.Input,frame.Sql);
            if(!Totals.TryGetValue(key,out var total))Totals.Add(key,total=new(frame.Input,frame.Sql));
            total.Preparations++;
            foreach(var pair in frame.Counts)total.Counts[pair.Key]=total.Counts.GetValueOrDefault(pair.Key)+pair.Value;
            foreach(var pair in frame.Phases)
            {
                if(!total.Phases.TryGetValue(pair.Key,out var phase))total.Phases.Add(pair.Key,phase=new());
                phase.Calls+=pair.Value.Calls;phase.Ticks+=pair.Value.Ticks;phase.Bytes+=pair.Value.Bytes;
                if(total.Preparations>1)
                {
                    if(!total.WarmPhases.TryGetValue(pair.Key,out var warm))total.WarmPhases.Add(pair.Key,warm=new());
                    warm.Calls+=pair.Value.Calls;warm.Ticks+=pair.Value.Ticks;warm.Bytes+=pair.Value.Bytes;
                }
            }
        }
#endif
    }
}
