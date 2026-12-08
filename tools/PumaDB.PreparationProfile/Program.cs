using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Diagnostics.Tracing.Etlx;
using Microsoft.Diagnostics.Tracing.Parsers.Clr;

if (args.Length is <2 or >3) throw new ArgumentException("Usage: profile.nettrace output.json [required-stack-frame]");
if (File.Exists(args[1])) throw new IOException("Preserve existing profile summaries.");
string requiredFrame=args.Length==3?args[2]:"PumaDB.Api.Database.PrepareCore";
string converted = TraceLog.CreateFromEventPipeDataFile(args[0]);
using var log = new TraceLog(converted);
var types = new Dictionary<string, long>();
var inclusive = new Dictionary<string, long>();
var exclusive = new Dictionary<string, long>();
var cpuInclusive = new Dictionary<string, long>();
var cpuExclusive = new Dictionary<string, long>();
long bytes = 0, allocationSamples = 0, cpuSamples = 0, missingStacks = 0;
foreach (var item in log.Events)
{
    bool allocation = item is GCAllocationTickTraceData;
    bool cpu = item.ProviderName == "Microsoft-DotNETCore-SampleProfiler";
    if (!allocation && !cpu) continue;
    var stack = item.CallStack();
    if (stack is null) { missingStacks++; continue; }
    List<string> frames = [];
    for (; stack is not null; stack = stack.Caller) frames.Add(stack.CodeAddress.FullMethodName);
    if (!frames.Any(f => f.Contains(requiredFrame, StringComparison.Ordinal))) continue;
    if (item is GCAllocationTickTraceData tick)
    {
        long amount = tick.AllocationAmount64; bytes += amount; allocationSamples++;
        Add(types, tick.TypeName, amount); Add(exclusive, frames[0], amount);
        foreach (string frame in frames.Distinct()) Add(inclusive, frame, amount);
    }
    else
    {
        cpuSamples++; Add(cpuExclusive, frames[0], 1);
        foreach (string frame in frames.Distinct()) Add(cpuInclusive, frame, 1);
    }
}
var report = new
{
    kind = args.Length==2?"sampled-preparation-allocations-and-stacks":"sampled-frame-allocations-and-stacks", trace = args[0],requiredFrame,
    traceSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(args[0]))),
    caveat = "GC allocation ticks are sampled and weight a sample by its allocation quantum, not the size of that object. Inclusive totals overlap. SampleProfiler events on macOS are sampled thread time with safepoint bias, not exact CPU time; do not infer exclusive CPU shares without corroboration. Includes every setup/warmup/execution with the required frame on stack. Inlined allocations may be attributed to callers.",
    bytes, allocationSamples, cpuSamples, missingStacks,
    allocatedTypes = types.OrderByDescending(p => p.Value).Select(p => new { type = p.Key, estimatedBytes = p.Value }),
    frames = inclusive.Keys.Union(cpuInclusive.Keys).Select(name => new
    {
        name, inclusiveBytes = inclusive.GetValueOrDefault(name), exclusiveBytes = exclusive.GetValueOrDefault(name),
        inclusiveSamples = cpuInclusive.GetValueOrDefault(name), exclusiveSamples = cpuExclusive.GetValueOrDefault(name)
    }).OrderByDescending(f => f.inclusiveBytes)
};
File.WriteAllText(args[1], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine($"{allocationSamples} allocation ticks, {bytes} estimated bytes, {cpuSamples} stack samples containing {requiredFrame}.");
foreach (var p in types.OrderByDescending(p => p.Value).Take(15)) Console.WriteLine($"{p.Value,14:N0} {p.Key}");
static void Add(Dictionary<string, long> values, string key, long amount) => values[key] = values.GetValueOrDefault(key) + amount;
