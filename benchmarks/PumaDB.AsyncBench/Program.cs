using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Async;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

if (args.Length != 1 || File.Exists(args[0])) throw new ArgumentException("Supply a fresh output JSON path.");
string directory = Path.Combine(Path.GetTempPath(), "pumadb-async-bench-" + Guid.NewGuid());
Directory.CreateDirectory(directory);
var measurements = new List<object>();
try
{
    await using var executor = new AsyncExecutor(new() { WorkerCount = 2 });
    using var sync = Database.Open(":memory:");
    await using var asyncDb = await AsyncDatabase.OpenAsync(":memory:", executor: executor);
    const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB); " +
        "WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<1024) " +
        "INSERT INTO t SELECT x,'value-'||x,CASE WHEN x=1 THEN zeroblob(1048576) ELSE NULL END FROM c";
    sync.Execute(setup); await asyncDb.ExecuteAsync(setup);
    using var point = sync.Prepare("SELECT v FROM t WHERE id=?1").Statement!;
    await using var asyncPoint = (await asyncDb.PrepareAsync(point.Sql)).ThrowIfFailed()!.Statement!;
    SqlValue[] one = [SqlValue.FromInteger(7)];
    SqlValue[][] batch = Enumerable.Range(1, 128).Select(i => new[] { SqlValue.FromInteger(i) }).ToArray();
    await Measure("prepared-read-1", 256, () => Read(point, [one]), async () =>
    {
        var rows = (await asyncPoint.RunAsync(one)).ThrowIfFailed()!;
        Check(rows.Count == 1 && rows[0][0].GetText() == "value-7");
    });
    await Measure("prepared-read-128", 16, () => Read(point, batch), async () =>
    {
        var rows = (await asyncPoint.RunBatchAsync(batch)).ThrowIfFailed()!;
        Check(rows.Count == 128 && rows[^1][0].GetText() == "value-128");
    });
    await Measure("query-scan-1024", 16, () => Check(sync.Query("SELECT id,v FROM t").Count == 1024),
        async () => Check((await asyncDb.QueryAsync("SELECT id,v FROM t")).Count == 1024));
    await Measure("stream-scan-1024", 16, () =>
    {
        using var statement = sync.Prepare("SELECT id,v FROM t").Statement!;
        int count = 0;
        while (statement.Step() == ResultCode.Row) { _ = statement.CopyValue(0); _ = statement.CopyValue(1); count++; }
        Check(count == 1024);
    }, async () =>
    {
        int count = 0;
        await foreach (var row in asyncDb.StreamAsync("SELECT id,v FROM t")) { _ = row[0]; count++; }
        Check(count == 1024);
    });
    const string cpuSql = "SELECT sum(a.id*b.id) FROM t a,t b WHERE a.id<=64";
    long expected = sync.Query(cpuSql)[0][0].Integer;
    await Measure("cpu-aggregate-65536", 4, () => Check(sync.Query(cpuSql)[0][0].Integer == expected),
        async () => Check((await asyncDb.QueryAsync(cpuSql))[0][0].Integer == expected));
    using (var blob = sync.OpenBlob("t", "b", 1))
    await using (var asyncBlob = (await asyncDb.OpenBlobAsync("t", "b", 1)).ThrowIfFailed()!)
    {
        var destination = new byte[1_048_576];
        await Measure("blob-read-1MiB", 16, () => { blob.Read(0, destination); Check(destination[0] == 0); },
            async () => { (await asyncBlob.ReadAsync(0, destination)).ThrowIfFailed(); Check(destination[^1] == 0); });
    }
    foreach (var durability in new[] { Durability.Normal, Durability.Full })
    {
        var options = new DatabaseOptions { Storage = new() { Durability = durability, AutoCheckpointPages = 0, CheckpointOnClose = false } };
        using var writer = Database.Open(Path.Combine(directory, "sync-" + durability + ".db"), options);
        await using var asyncWriter = await AsyncDatabase.OpenAsync(Path.Combine(directory, "async-" + durability + ".db"), options, executor);
        const string writes = "CREATE TABLE t(x); INSERT INTO t VALUES(0)";
        writer.Execute(writes); await asyncWriter.ExecuteAsync(writes);
        long syncCount = 0, asyncCount = 0;
        await Measure("commit-checkpoint-" + durability.ToString().ToLowerInvariant(), 32, () =>
        {
            writer.Execute("UPDATE t SET x=x+1"); syncCount++;
            Check(writer.Checkpoint().Code == ResultCode.Ok);
        }, async () =>
        {
            await asyncWriter.ExecuteAsync("UPDATE t SET x=x+1"); asyncCount++;
            (await asyncWriter.CheckpointAsync()).ThrowIfFailed();
        });
        Check(writer.Query("SELECT x FROM t")[0][0].Integer == syncCount);
        Check((await asyncWriter.QueryAsync("SELECT x FROM t"))[0][0].Integer == asyncCount);
    }
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    await using var callback = (await asyncDb.RegisterScalarAsync("blocked", 0, (context, _) =>
    { entered.Set(); if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException(); context.SetResult(1L); })).ThrowIfFailed()!;
    long invocationStart = Stopwatch.GetTimestamp();
    var pending = asyncDb.QueryAsync("SELECT blocked()");
    double invocationUs = Stopwatch.GetElapsedTime(invocationStart).TotalMicroseconds;
    bool suspended;
    try { Check(entered.Wait(TimeSpan.FromSeconds(10))); suspended = !pending.IsCompleted; }
    finally { release.Set(); }
    await pending;
    string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    var report = new
    {
        schemaVersion = 1, purpose = "M14 basic async/sync verification; the established 448 native comparisons remain synchronous only",
        platform = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        runtime = RuntimeInformation.FrameworkDescription, tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
        engineSha256 = Hash(typeof(Database).Assembly.Location), asyncSha256 = Hash(typeof(AsyncDatabase).Assembly.Location),
        benchmarkSha256 = Hash(typeof(Program).Assembly.Location), measurements,
        responsiveness = new { invocationUs, forcedSuspension = suspended, executor = executor.GetStatistics() },
        method = "Two warmups then seven alternating paired rounds; owned result consumption; async/same-managed-sync ratio. " +
            "Warm in-memory reads; real local WAL NORMAL/FULL commits with PASSIVE checkpoint included. No native or cold-storage async claims. " +
            "Allocations cover all process threads. Single caller; callback latch is a deterministic scheduling probe, not I/O latency."
    };
    File.WriteAllText(args[0], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    Check(suspended);
}
finally { Directory.Delete(directory, recursive: true); }

async Task Measure(string name, int operations, Action synchronous, Func<Task> asynchronous)
{
    for (int i = 0; i < 2; i++) { synchronous(); await asynchronous(); }
    var sync = new List<Sample>(); var asyncSamples = new List<Sample>();
    for (int round = 0; round < 7; round++)
    {
        if ((round & 1) == 0) { sync.Add(TimedSync()); asyncSamples.Add(await TimedAsync()); }
        else { asyncSamples.Add(await TimedAsync()); sync.Add(TimedSync()); }
    }
    double ratio = Median(sync.Zip(asyncSamples, (s, a) => a.ElapsedMs / s.ElapsedMs));
    measurements.Add(new { name, operations, asyncOverSync = ratio, sync, asyncSamples });
    Console.WriteLine($"{name}: async/sync {ratio:F3}x");
    Sample TimedSync()
    {
        var elapsed = new double[operations]; long allocated = GC.GetTotalAllocatedBytes(true);
        long started = Stopwatch.GetTimestamp();
        for (int i = 0; i < operations; i++) { long before = Stopwatch.GetTimestamp(); synchronous(); elapsed[i] = Stopwatch.GetElapsedTime(before).TotalMicroseconds; }
        return Finish(started, allocated, elapsed);
    }
    async Task<Sample> TimedAsync()
    {
        var elapsed = new double[operations]; long allocated = GC.GetTotalAllocatedBytes(true);
        long started = Stopwatch.GetTimestamp();
        for (int i = 0; i < operations; i++) { long before = Stopwatch.GetTimestamp(); await asynchronous(); elapsed[i] = Stopwatch.GetElapsedTime(before).TotalMicroseconds; }
        return Finish(started, allocated, elapsed);
    }
    Sample Finish(long started, long allocated, double[] samples)
    {
        double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        long bytes = GC.GetTotalAllocatedBytes(true) - allocated;
        Array.Sort(samples);
        return new(ms, bytes / (double)operations, samples[operations / 2], samples[Math.Min(operations - 1, (int)(operations * .95))], samples[Math.Min(operations - 1, (int)(operations * .99))]);
    }
}
static void Read(Statement statement, SqlValue[][] parameters)
{
    var rows = new List<SqlValue[]>();
    foreach (var bindings in parameters)
    {
        Check(statement.BindValue(1, bindings[0]) == ResultCode.Ok);
        Check(statement.Step() == ResultCode.Row);
        rows.Add([statement.CopyValue(0)]);
        Check(statement.Step() == ResultCode.Done);
        Check(statement.Reset() == ResultCode.Ok);
    }
    Check(rows.Count == parameters.Length);
}
static void Check(bool condition) { if (!condition) throw new InvalidOperationException("Benchmark result validation failed."); }
static double Median(IEnumerable<double> values) { double[] sorted = values.Order().ToArray(); return sorted[sorted.Length / 2]; }
internal sealed record Sample(double ElapsedMs, double AllocatedBytesPerOperation, double P50Us, double P95Us, double P99Us);
