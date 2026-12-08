using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;

string root = Directory.GetCurrentDirectory();
while (!File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName ?? throw new InvalidOperationException("Run inside the repository.");
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "pumadb_btree_bench" ? NativeLibrary.Load(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/btree/pumadb_btree_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/btree/libpumadb_btree_bench.so" : "artifacts/native/btree/libpumadb_btree_bench.dylib"))) : 0);
if (args.Length > 0 && args[0] is "--indexes" or "--indexes-owned")
{
    IndexBench.Run(root, args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(root, "benchmarks/results/btree-index.json"), args[0] == "--indexes-owned");
    return;
}
string directory = Path.Combine(Path.GetTempPath(), "pumadb-btree-bench-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
byte[] record = RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Range(0, 64).Select(i => (byte)(i * 37 + 11)).ToArray())]);
const int rows = 3000, seeks = 30000, passes = 10, repeats = 7;
var reports = new List<object>();
try
{
    foreach (Durability durability in new[] { Durability.Normal, Durability.Full }) Measure("insert_3000_single_transaction", rows, durability);
    Measure("rowid_random_seek_copy_payload", seeks, Durability.Normal);
    Measure("cursor_scan_copy_payload", rows * passes, Durability.Normal);
    Measure("rowid_random_seek_owned_native_control", seeks, Durability.Normal);
    Measure("cursor_scan_owned_native_control", rows * passes, Durability.Normal);
    var result = new
    {
        schemaVersion = 1, kind = "paired-btree", measuredAtUtc = DateTimeOffset.UtcNow, sqliteVersion = "3.54.0",
        sourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3",
        managedRevision = "see-loaded-assembly-hash", workspaceSourceSha256 = SourceHash(root),
        managedAssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(BtreeDatabase).Assembly.Location))).ToLowerInvariant(),
        nativeAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/btree/pumadb_btree_bench.dll" : OperatingSystem.IsLinux() ? "artifacts/native/btree/libpumadb_btree_bench.so" : "artifacts/native/btree/libpumadb_btree_bench.dylib"))))),
        environment = new { os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
            tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default", build = "Release .NET10; native clang -O3 -DNDEBUG +FTS4/FTS5/RTREE" },
        fixture = new { version = "sampled-consumption-full-validation-v3", rows, pageSize = 4096, cachePages = 128, recordBytes = record.Length, rowidSequence = "1..3000; seeks (i*7919)%3000+1", threads = 1 },
        method = new { timing = "3 warmups; 7 repetitions; alternating engine order; setup/open/checkpoint/close excluded; commits included for insertion", slowdownFormula = "managed.elapsedMs / native.elapsedMs",
            nativeBoundary = "one P/Invoke per batch into original Btree cursor/insert/seek/payload APIs", managedBoundary = "BtreeDatabase.UpsertTable/SeekTable/OpenTableCursor; both copy full record bytes and consume rowid, length and first/middle/last payload byte; every rowid and complete record is validated outside timing",
            caveat = "Subsystem workloads, not SQL throughput. Managed returns owned record arrays and caches a traversal path; native reuses a positioned cursor and caller buffer. These ownership/decoding costs are included. Additional owned_native_control jobs allocate/copy/free an independent native payload per result, with a compiler barrier retaining the whole copy; managed jobs are unchanged. Allocation strategies still differ (malloc/free versus GC). Native uses its default host device characteristics; managed retains conservative FULL padding/synchronization. Autocheckpoint disabled." },
        measurements = reports
    };
    string output = args.Length == 0 ? Path.Combine(root, "benchmarks/results/m4-btree.json") : Path.GetFullPath(args[0]);
    Directory.CreateDirectory(Path.GetDirectoryName(output)!); File.WriteAllText(output, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }) + "\n"); Console.WriteLine(output);
}
finally { Directory.Delete(directory, true); }

void Measure(string workload, int operations, Durability durability)
{
    Dictionary<string, long>? managedIoUntimed = null;
    var nativeSamples = new List<double>(); var managedSamples = new List<double>(); var allocated = new List<long>(); var collections = new List<int[]>();
    for (int run = -3; run < repeats; run++)
    {
        double native = 0, managed = 0; long allocation = 0; int[] gc = [];
        if ((run & 1) == 0) { RunNative(); RunManaged(); } else { RunManaged(); RunNative(); }
        if (run >= 0) { nativeSamples.Add(native); managedSamples.Add(managed); allocated.Add(allocation); collections.Add(gc); }
        void RunNative()
        {
            string path = Path.Combine(directory, $"native-{workload}-{durability}-{run}.db"); nint handle = Native.Open(path, (int)durability);
            if (handle == 0) throw new InvalidOperationException("Native open failed.");
            try
            {
                if (!workload.StartsWith("insert", StringComparison.Ordinal)) Check(Native.Insert(handle, rows, record, record.Length));
                Check(Native.Checkpoint(handle));
                var watch = Stopwatch.StartNew();
                if (workload.StartsWith("insert", StringComparison.Ordinal)) Check(Native.Insert(handle, rows, record, record.Length));
                else
                {
                    bool owned = workload.EndsWith("owned_native_control", StringComparison.Ordinal);
                    ulong sum = workload.StartsWith("rowid", StringComparison.Ordinal)
                        ? owned ? Native.SeekOwned(handle, rows, seeks) : Native.Seek(handle, rows, seeks)
                        : owned ? Native.ScanOwned(handle, passes) : Native.Scan(handle, passes);
                    if (sum != Expected(workload)) throw new InvalidOperationException("Native checksum mismatch.");
                }
                watch.Stop(); native = watch.Elapsed.TotalMilliseconds;
                Check(Native.Verify(handle, rows, record, record.Length));
            }
            finally { Check(Native.Close(handle)); }
        }
        void RunManaged()
        {
            string path = Path.Combine(directory, $"managed-{workload}-{durability}-{run}.db");
            CountingVfs? counter = run == -3 ? new(PlatformVfs.Default) : null;
            using var pager = PagePager.Open(path, new() { Durability = durability, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false }, counter);
            var tree = new BtreeDatabase(pager); uint table = tree.CreateTable();
            tree.UpsertTable(1, 1, RecordCodec.Encode([SqlValue.FromText("table"), SqlValue.FromText("t"), SqlValue.FromText("t"), SqlValue.FromInteger(table), SqlValue.FromText("CREATE TABLE t(v BLOB)")]));
            tree.SchemaCookie++; pager.Commit();
            if (!workload.StartsWith("insert", StringComparison.Ordinal)) { for (long id = 1; id <= rows; id++) tree.UpsertTable(table, id, record); pager.Commit(); }
            Check((int)pager.Checkpoint(CheckpointMode.Truncate).Code);
            if (!workload.StartsWith("insert", StringComparison.Ordinal)) { pager.BeginRead(); for (long id = 1; id <= rows; id++) tree.SeekTable(table, id); }
            counter?.Counts.Clear();
            int[] beforeGc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)]; long before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
            if (workload.StartsWith("insert", StringComparison.Ordinal)) { for (long id = 1; id <= rows; id++) tree.UpsertTable(table, id, record); pager.Commit(); }
            else
            {
                ulong sum = 0;
                if (workload.StartsWith("rowid", StringComparison.Ordinal))
                    for (uint i = 0; i < seeks; i++) { BtreeRow row = tree.SeekTable(table, (long)((ulong)i * 7919 % rows + 1))!.Value; sum += Consume(row); }
                else for (int pass = 0; pass < passes; pass++) { var cursor = tree.OpenTableCursor(table); while (cursor.MoveNext()) { BtreeRow row = cursor.Current!.Value; sum += Consume(row); } }
                if (sum != Expected(workload)) throw new InvalidOperationException("Managed checksum mismatch.");
            }
            watch.Stop(); managed = watch.Elapsed.TotalMilliseconds; allocation = GC.GetAllocatedBytesForCurrentThread() - before;
            if (counter is not null) managedIoUntimed = new(counter.Counts);
            gc = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) }.Zip(beforeGc, (a, b) => a - b).ToArray();
            var actual = tree.ReadTable(table);
            if (actual.Count != rows) throw new InvalidOperationException("Managed row count mismatch.");
            for (int i = 0; i < actual.Count; i++)
                if (actual[i].RowId != i + 1 || !actual[i].Record.AsSpan().SequenceEqual(record))
                    throw new InvalidOperationException("Managed full record validation failed.");
            pager.Rollback();
        }
    }
    double n = nativeSamples.Order().ElementAt(repeats / 2), m = managedSamples.Order().ElementAt(repeats / 2);
    reports.Add(new { workload, durability = workload.StartsWith("insert", StringComparison.Ordinal) ? durability.ToString().ToUpperInvariant() : null, operationsPerRepeat = operations,
        native = new { elapsedMs = n, samplesMs = nativeSamples }, managed = new { elapsedMs = m, samplesMs = managedSamples, allocatedBytesPerRepeat = allocated, gcCollectionsPerRepeat = collections, ioOperationsFromUntimedWarmup = managedIoUntimed }, slowdown = m / n });
    Console.WriteLine($"{workload} {durability}: {m / n:F2}x (native {n:F3} ms; managed {m:F3} ms)");
}
ulong Expected(string workload) => (ulong)(rows * (rows + 1L) / 2 + rows * (record.Length + record[0] + record[record.Length / 2] + record[^1])) * (uint)(workload.StartsWith("rowid", StringComparison.Ordinal) ? seeks / rows : passes);
static ulong Consume(BtreeRow row) => (ulong)(row.RowId + row.Record.Length + row.Record[0] + row.Record[row.Record.Length / 2] + row.Record[^1]);
static void Check(int rc) { if (rc != 0) throw new InvalidOperationException("SQLite result " + rc); }
static string SourceHash(string root)
{
    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (string path in Directory.EnumerateFiles(Path.Combine(root, "src/PumaDB"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Replace('\\','/').Contains("/obj/") && !p.Replace('\\','/').Contains("/bin/")).Order())
    { hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(root, path).Replace('\\','/'))); hash.AppendData(File.ReadAllBytes(path)); }
    return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
}
internal static partial class Native
{
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path, int synchronous);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_insert")] internal static partial int Insert(nint handle, uint count, byte[] record, int length);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_seek")] internal static partial ulong Seek(nint handle, uint rows, uint count);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_seek_owned")] internal static partial ulong SeekOwned(nint handle, uint rows, uint count);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_scan_owned")] internal static partial ulong ScanOwned(nint handle, uint passes);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_scan")] internal static partial ulong Scan(nint handle, uint passes);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_btree_verify")] internal static partial int Verify(nint handle, uint count, byte[] record, int length);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_pager_checkpoint")] internal static partial int Checkpoint(nint handle);
    [LibraryImport("pumadb_btree_bench", EntryPoint = "pumadb_pager_close")] internal static partial int Close(nint handle);
}
