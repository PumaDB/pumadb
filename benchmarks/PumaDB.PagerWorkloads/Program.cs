using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Storage;

internal static unsafe class Program
{
    private const int Tables = 64, Warmups = 4, Repetitions = 7;
    private static readonly uint[] Roots = new uint[Tables];
    private static readonly System.Reflection.PropertyInfo? PowerSafeOverwriteOption =
        typeof(PagerOptions).GetProperty("PowerSafeOverwrite");

    private static void Main(string[] args)
    {
        bool validateOnly = args.Contains("--validate-only");
        string root = Directory.GetCurrentDirectory();
        while (!File.Exists(Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName ?? throw new Exception("Run inside the repository.");
        int outputIndex = Array.IndexOf(args, "--output");
        if (outputIndex >= 0 && (outputIndex + 1 == args.Length || args[outputIndex + 1].StartsWith("--", StringComparison.Ordinal)))
            throw new ArgumentException("--output requires a report path.");
        string output = outputIndex < 0 ? Path.Combine(root, "benchmarks/results/pager-workloads.json") : Path.GetFullPath(args[outputIndex + 1], root);
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) => name == "pumadb_pager_workloads"
            ? NativeLibrary.Load(Path.Combine(root, (OperatingSystem.IsWindows() ? "artifacts/native/pager-workloads/pumadb_pager_workloads.dll" : OperatingSystem.IsLinux() ? "artifacts/native/pager-workloads/libpumadb_pager_workloads.so" : "artifacts/native/pager-workloads/libpumadb_pager_workloads.dylib"))) : 0);
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-workloads-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string fixture = Path.Combine(directory, "fixture.db");
            fixed (uint* roots = Roots) Check(Native.Fixture(fixture, Tables, roots));
            Verify(fixture, 0, 0);
            if (args.Contains("--io-diagnostics"))
            {
                PagerIoDiagnostics.Run(fixture, Roots, output);
                return;
            }
            string fixtureSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))).ToLowerInvariant();
            var workloads = new List<Workload>
            {
                new("hot_16_pages", null, 16, 128, 200000),
                new("cyclic_64_pages_cache_8", null, 64, 8, 8192),
                new("hot_16_pages_copy_range", null, 16, 128, 200000),
                new("cyclic_64_pages_cache_8_copy_range", null, 64, 8, 8192),
            };
            foreach (Durability durability in new[] { Durability.Normal, Durability.Full })
            foreach (int psow in durability == Durability.Full ? new[] { -1, 0 } : new[] { -1 })
            {
                workloads.Add(new("batch_16_pages", durability, 16, 128, 64, psow));
                workloads.Add(new("growing_wal_300_commits", durability, 1, 128, 300, psow));
                workloads.Add(new("growing_wal_3000_commits", durability, 1, 128, 3000, psow));
            }
            var measurements = new List<object>();
            foreach (Workload configured in workloads)
            {
                Workload workload = validateOnly ? configured with { Operations = configured.Mode is null ? configured.Pages * 2 : 2 } : configured;
                var native = new List<Sample>(); var managed = new List<Sample>();
                int warmups = validateOnly ? 0 : Warmups, repeats = validateOnly ? 1 : Repetitions;
                for (int run = -warmups; run < repeats; run++)
                {
                    Sample n = null!, m = null!;
                    if ((run & 1) == 0) { RunNative(); RunManaged(); }
                    else { RunManaged(); RunNative(); }
                    if (run >= 0) { native.Add(n); managed.Add(m); }

                    void RunNative()
                    {
                        string path = Path.Combine(directory, "native.db");
                        File.Copy(fixture, path, overwrite: true);
                        n = NativeSample(path, workload);
                        Verify(path, workload.Mode is null ? 0U : (uint)workload.Pages, workload.Mode is null ? 0U : (uint)workload.Operations);
                    }
                    void RunManaged()
                    {
                        string path = Path.Combine(directory, "managed.db");
                        File.Copy(fixture, path, overwrite: true);
                        m = ManagedSample(path, workload);
                        Verify(path, workload.Mode is null ? 0U : (uint)workload.Pages, workload.Mode is null ? 0U : (uint)workload.Operations);
                    }
                }
                object? latency = workload.Mode is null ? null : LatencyDiagnostic(fixture, directory, workload, validateOnly ? 2 : 128);
                if (validateOnly) Console.WriteLine($"Validated {configured.Name} {configured.Mode} {configured.Reference}");
                else measurements.Add(Report(workload, native, managed, latency));
            }
            if (fixtureSha256 != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fixture))).ToLowerInvariant())
                throw new Exception("Immutable benchmark seed fixture changed.");
            if (validateOnly) return;
            var report = new
            {
                schemaVersion = 1, kind = "production-pager-workloads", measuredAtUtc = DateTimeOffset.UtcNow,
                nativeSourceId = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "vendor/sqlite/upstream.json"))).RootElement.GetProperty("source_id").GetString(),
                workspaceSourceSha256 = SourceHash(root), managedRevision = "see-loaded-assembly-hash",
                managedAssemblySha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(PagePager).Assembly.Location))),
                environment = new
                {
                    os = RuntimeInformation.OSDescription, architecture = RuntimeInformation.ProcessArchitecture.ToString(), runtime = RuntimeInformation.FrameworkDescription,
                    cpu = OperatingSystem.IsWindows() ? Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") : OperatingSystem.IsLinux() ? File.ReadLines("/proc/cpuinfo").FirstOrDefault(line => line.StartsWith("model name")) : Command("/usr/sbin/sysctl", "-n", "machdep.cpu.brand_string"), operatingSystem = !OperatingSystem.IsMacOS() ? RuntimeInformation.OSDescription : Command("/usr/bin/sw_vers", "-productVersion"),
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default",
                    nativeBuild = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "artifacts/native/pager-workloads/metadata.json"))).RootElement.Clone(),
                    serverGc = GCSettings.IsServerGC, gcLatency = GCSettings.LatencyMode.ToString(),
                },
                fixture = new { version = "empty-table-roots-v1", sha256 = fixtureSha256, pageSize = 4096, tables = Tables, rootPages = Roots, mmapBytes = 0, threads = 1,
                    description = "Native-created empty table leaves; update unused four bytes at offset 100; native integrity_check and all root markers checked after every sample." },
                method = new
                {
                    slowdownFormula = "managed.elapsedMs / native.elapsedMs",
                    checkpointPolicy = "autocheckpoint disabled; foreground batch and subsequent single TRUNCATE checkpoint timed separately; open/setup/close/validation excluded",
                    timing = "four complete untimed warmups, seven repetitions, alternating native/managed order; warmed working set; steady read transaction for read batches",
                    nativeBoundary = "one P/Invoke per batch; original SQLite Btree/Pager internals; production managed PagePager with public lease and copy/write API; separate sequential files. Added _copy_range read series copies the consumed four bytes into a caller buffer without acquiring a public lease; original lease series is unchanged",
                    caveats = "Cache misses mean page-cache misses with a warm OS file cache, not cold-disk I/O. Native Btree retains its page-1 pin. FULL uses each engine's default PSOW policy; the separate psow=0 series explicitly disables PSOW in both engines. Checkpoint is a short single-call sample and may be noisy. This does not measure SQL throughput.",
                },
                measurements,
            };
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine(output);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static Sample NativeSample(string path, Workload workload)
    {
        nint db = Native.Open(path, (int)(workload.Mode ?? Durability.Normal), workload.Psow, (uint)workload.CachePages);
        if (db == 0) throw new Exception("Native open failed.");
        try
        {
            Check(Native.BeginRead(db));
            fixed (uint* roots = Roots)
            {
                if (Native.Reads(db, roots, (uint)workload.Pages, (uint)workload.Pages) != 0) throw new Exception("Native fixture mismatch.");
                if (workload.Mode is not null) Check(Native.EndRead(db));
                long started = Stopwatch.GetTimestamp();
                if (workload.Mode is null)
                {
                    ulong sum = Native.Reads(db, roots, (uint)workload.Pages, (uint)workload.Operations);
                    double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    if (sum != 0) throw new Exception("Native read mismatch.");
                    Check(Native.EndRead(db));
                    return new(elapsed, 0, [], null, 0, null);
                }
                int result = Native.Commits(db, roots, (uint)workload.Pages, (uint)workload.Operations);
                double elapsedWrites = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                Check(result);
                long walBytes = new FileInfo(path + "-wal").Length;
                int padding = Native.Padding(db);
                started = Stopwatch.GetTimestamp();
                result = Native.Checkpoint(db);
                double checkpoint = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                Check(result);
                return new(elapsedWrites, 0, [], checkpoint, walBytes, padding);
            }
        }
        finally { Check(Native.Close(db)); }
    }

    private static PagerOptions ManagedOptions(Workload workload)
    {
        var options = new PagerOptions
        {
            Durability = workload.Mode ?? Durability.Normal, CachePages = workload.CachePages,
            AutoCheckpointPages = 0, CheckpointOnClose = false,
        };
        // Setup only: use this identical driver with the frozen pre-PSOW engine,
        // whose default was already conservative and which lacks the option.
        if (workload.Psow >= 0)
        {
            if (workload.Psow != 0 && PowerSafeOverwriteOption is null)
                throw new NotSupportedException("This frozen engine cannot enable powersafe overwrite.");
            PowerSafeOverwriteOption?.SetValue(options, workload.Psow != 0);
        }
        return options;
    }

    private static Sample ManagedSample(string path, Workload workload)
    {
        using var pager = PagePager.Open(path, ManagedOptions(workload));
        byte[] buffer = new byte[pager.PageSize];
        pager.BeginRead();
        for (int i = 0; i < workload.Pages; i++)
        {
            using var page = pager.ReadPage(Roots[i]);
            if (BinaryPrimitives.ReadUInt32BigEndian(page.Span[100..]) != 0) throw new Exception("Managed fixture mismatch.");
        }
        if (workload.Mode is not null) pager.Rollback();
        int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
        long allocation = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        ulong sum = 0;
        if (workload.Mode is null && workload.Name.EndsWith("_copy_range", StringComparison.Ordinal))
        {
            Span<byte> range = stackalloc byte[4];
            for (int i = 0; i < workload.Operations; i++)
            {
                pager.CopyPageRange(Roots[i % workload.Pages], 100, range);
                sum += BinaryPrimitives.ReadUInt32BigEndian(range);
            }
        }
        else if (workload.Mode is null)
        {
            for (int i = 0; i < workload.Operations; i++)
            {
                using var page = pager.ReadPage(Roots[i % workload.Pages]);
                sum += BinaryPrimitives.ReadUInt32BigEndian(page.Span[100..]);
            }
        }
        else
        {
            for (uint i = 1; i <= workload.Operations; i++)
            {
                pager.BeginWrite();
                for (int j = 0; j < workload.Pages; j++)
                {
                    using (var page = pager.ReadPage(Roots[j])) page.Span.CopyTo(buffer);
                    BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(100), i);
                    pager.WritePage(Roots[j], buffer);
                }
                pager.Commit();
            }
        }
        double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocation;
        int[] collections = [GC.CollectionCount(0) - gc0, GC.CollectionCount(1) - gc1, GC.CollectionCount(2) - gc2];
        if (sum != 0) throw new Exception("Managed read mismatch.");
        if (workload.Mode is null) { pager.Rollback(); return new(elapsed, allocated, collections, null, 0, null); }
        long walBytes = new FileInfo(path + "-wal").Length;
        started = Stopwatch.GetTimestamp();
        Check((int)pager.Checkpoint(CheckpointMode.Truncate).Code);
        double checkpoint = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        return new(elapsed, allocated, collections, checkpoint, walBytes,
            workload.Mode == Durability.Full && (workload.Psow == 0 || PowerSafeOverwriteOption is null) ? 1 : 0);
    }

    private static object LatencyDiagnostic(string fixture, string directory, Workload workload, int count)
    {
        var native = new double[count]; var managed = new double[count];
        string nativePath = Path.Combine(directory, "native-latency.db"), managedPath = Path.Combine(directory, "managed-latency.db");
        File.Copy(fixture, nativePath, overwrite: true); File.Copy(fixture, managedPath, overwrite: true);
        // Separate fixtures/loops keep clock-per-transaction overhead out of the
        // primary throughput samples. Grow the WAL to the named starting size.
        nint db = Native.Open(nativePath, (int)workload.Mode!.Value, workload.Psow, (uint)workload.CachePages);
        if (db == 0) throw new Exception("Native latency open failed.");
        try
        {
            fixed (uint* roots = Roots)
            fixed (double* samples = native)
            {
                Check(Native.Commits(db, roots, (uint)workload.Pages, (uint)workload.Operations));
                Check(Native.Latencies(db, roots, (uint)workload.Pages, (uint)count, samples));
            }
        }
        finally { Check(Native.Close(db)); }
        using (var pager = PagePager.Open(managedPath, ManagedOptions(workload)))
        {
            byte[] buffer = new byte[pager.PageSize];
            for (uint i = 1; i <= workload.Operations; i++) Commit(i);
            for (int i = 0; i < count; i++)
            {
                long started = Stopwatch.GetTimestamp(); Commit(1);
                managed[i] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            }
            Check((int)pager.Checkpoint(CheckpointMode.Truncate).Code);
            void Commit(uint value)
            {
                pager.BeginWrite();
                for (int j = 0; j < workload.Pages; j++)
                {
                    using (var page = pager.ReadPage(Roots[j])) page.Span.CopyTo(buffer);
                    BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(100), value);
                    pager.WritePage(Roots[j], buffer);
                }
                pager.Commit();
            }
        }
        Verify(nativePath, (uint)workload.Pages, 1); Verify(managedPath, (uint)workload.Pages, 1);
        return new
        {
            description = "Separate diagnostic, not inferred from batch times: native then managed; grow each WAL by workload.operations commits before 128 individually clocked transactions; includes native per-transaction mutex boundaries; excludes open/setup/checkpoint/close and interop per sample.",
            samplesPerEngine = count, preexistingTransactions = workload.Operations,
            native = new { samplesMs = native, p50Ms = Percentile(native, 0.50), p95Ms = Percentile(native, 0.95), p99Ms = Percentile(native, 0.99) },
            managed = new { samplesMs = managed, p50Ms = Percentile(managed, 0.50), p95Ms = Percentile(managed, 0.95), p99Ms = Percentile(managed, 0.99) },
            p50Slowdown = Percentile(managed, 0.50) / Percentile(native, 0.50),
            p95Slowdown = Percentile(managed, 0.95) / Percentile(native, 0.95),
        };
    }

    private static object Report(Workload workload, List<Sample> native, List<Sample> managed, object? latency)
    {
        double n = Median(native.Select(s => s.Elapsed)), m = Median(managed.Select(s => s.Elapsed));
        Console.WriteLine($"{workload.Name} {workload.Mode} {workload.Reference}: {m / n:F3}x ({n:F3}/{m:F3} ms native/managed)");
        return new
        {
            workload = workload.Name, durability = workload.Mode?.ToString().ToUpperInvariant(), status = "measured", reference = workload.Reference,
            operationsPerRepeat = workload.Operations, workingSetPages = workload.Pages, cachePages = workload.CachePages,
            native = new { elapsedMs = n, samplesMs = native.Select(s => s.Elapsed), operationsPerSecond = workload.Operations / n * 1000, walBytes = native.Select(s => s.WalBytes), paddingEnabled = native.Select(s => s.Padding) },
            managed = new { elapsedMs = m, samplesMs = managed.Select(s => s.Elapsed), operationsPerSecond = workload.Operations / m * 1000,
                allocatedBytesPerRepeat = managed.Select(s => s.Allocated), allocatedBytesPerOperation = Median(managed.Select(s => (double)s.Allocated)) / workload.Operations,
                gcCollectionsPerRepeat = managed.Select(s => s.Collections), walBytes = managed.Select(s => s.WalBytes), paddingEnabled = managed.Select(s => s.Padding) },
            slowdown = m / n,
            transactionLatencyDiagnostic = latency,
            checkpoint = workload.Mode is null ? null : new
            {
                nativeElapsedMs = Median(native.Select(s => s.Checkpoint!.Value)), managedElapsedMs = Median(managed.Select(s => s.Checkpoint!.Value)),
                nativeSamplesMs = native.Select(s => s.Checkpoint), managedSamplesMs = managed.Select(s => s.Checkpoint),
                slowdown = Median(managed.Select(s => s.Checkpoint!.Value)) / Median(native.Select(s => s.Checkpoint!.Value)),
            },
        };
    }

    private static double Median(IEnumerable<double> values) { double[] a = values.Order().ToArray(); return a[a.Length / 2]; }
    private static double Percentile(double[] values, double percentile) => values.Order().ElementAt((int)Math.Ceiling(percentile * values.Length) - 1);
    private static void Verify(string path, uint updated, uint value) { fixed (uint* roots = Roots) Check(Native.Verify(path, roots, Tables, updated, value)); }
    private static void Check(int code) { if (code != 0) throw new Exception("Pager workload result " + code); }
    private static string Command(string executable, params string[] args)
    {
        var info = new ProcessStartInfo(executable) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd(); process.WaitForExit();
        return process.ExitCode == 0 ? output.Trim() : "unavailable";
    }
    private static string SourceHash(string root)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in Directory.EnumerateFiles(Path.Combine(root, "src/PumaDB"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Replace('\\','/').Contains("/obj/") && !p.Replace('\\','/').Contains("/bin/")).Order())
        {
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(Path.GetRelativePath(root, path).Replace('\\','/')));
            hash.AppendData(File.ReadAllBytes(path));
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    private sealed record Workload(string Name, Durability? Mode, int Pages, int CachePages, int Operations, int Psow = -1)
    {
        internal string Reference => Psow == 0 ? "conservative-psow-0" : "native-default";
    }
    private sealed record Sample(double Elapsed, long Allocated, int[] Collections, double? Checkpoint, long WalBytes, int? Padding);
}

internal static unsafe partial class Native
{
    private const string Library = "pumadb_pager_workloads";
    [LibraryImport(Library, EntryPoint = "pumadb_workload_fixture", StringMarshalling = StringMarshalling.Utf8)] internal static partial int Fixture(string path, uint tables, uint* roots);
    [LibraryImport(Library, EntryPoint = "pumadb_workload_open", StringMarshalling = StringMarshalling.Utf8)] internal static partial nint Open(string path, int mode, int psow, uint cache);
    [LibraryImport(Library, EntryPoint = "pumadb_workload_reads")] internal static partial ulong Reads(nint db, uint* roots, uint pages, uint count);
    [LibraryImport(Library, EntryPoint = "pumadb_workload_commits")] internal static partial int Commits(nint db, uint* roots, uint pages, uint count);
    [LibraryImport(Library, EntryPoint = "pumadb_workload_verify", StringMarshalling = StringMarshalling.Utf8)] internal static partial int Verify(string path, uint* roots, uint tables, uint updated, uint expected);
    [LibraryImport(Library, EntryPoint = "pumadb_workload_latencies")] internal static partial int Latencies(nint db, uint* roots, uint pages, uint count, double* milliseconds);
    [LibraryImport(Library, EntryPoint = "pumadb_pager_begin_read")] internal static partial int BeginRead(nint db);
    [LibraryImport(Library, EntryPoint = "pumadb_pager_end_read")] internal static partial int EndRead(nint db);
    [LibraryImport(Library, EntryPoint = "pumadb_pager_checkpoint")] internal static partial int Checkpoint(nint db);
    [LibraryImport(Library, EntryPoint = "pumadb_pager_close")] internal static partial int Close(nint db);
    [LibraryImport(Library, EntryPoint = "pumadb_pager_wal_padding_enabled")] internal static partial int Padding(nint db);
}
