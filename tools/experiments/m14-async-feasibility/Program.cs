// Feasibility measurements ONLY. Not an async database API. No cancellation,
// transaction ownership, general scheduling, or lifetime policy is implemented here.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

string root = Path.GetFullPath(args[0]);
string output = Path.GetFullPath(args[1]);
string native = Path.Combine(root, "artifacts/native/enabled/libsqlite3.dylib");
NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, _, _) =>
    name == "m14_sqlite" ? NativeLibrary.Load(native) : IntPtr.Zero);
string work = Path.Combine(root, "artifacts/m14-feasibility", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);
var cases = new[] {
    new Scenario("cached-read-1", 1, 1024),
    new Scenario("cached-read-128", 128, 32),
    new Scenario("blob-1MiB-64KiB", 0, 16),
    new Scenario("commit-checkpoint-normal-1", 1, 32),
    new Scenario("commit-checkpoint-full-1", 1, 32),
    new Scenario("commit-checkpoint-normal-128", 128, 8),
    new Scenario("commit-checkpoint-full-128", 128, 8)
};
var samples = new List<Sample>();
using var lane = new ExperimentalLane();
try
{
    string seed = Path.Combine(work, "seed.db");
    using (var db = new Native(seed))
    {
        db.Exec("PRAGMA page_size=4096; PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; " +
            "CREATE TABLE kv(id INTEGER PRIMARY KEY,v INTEGER); " +
            "WITH RECURSIVE n(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024) " +
            "INSERT INTO kv SELECT x,x*3 FROM n; CREATE TABLE blobs(id INTEGER PRIMARY KEY,b BLOB); " +
            "INSERT INTO blobs VALUES(1,zeroblob(1048576));");
        byte[] pattern = new byte[1048576];
        for (int i = 0; i < pattern.Length; i++) pattern[i] = (byte)(i * 31 + i / 4096);
        db.WriteSeedBlob(pattern);
        db.Checkpoint();
    }
    foreach (Scenario scenario in cases)
    {
        // Three full warmup passes; seven retained, paired rounds. Rotate mode
        // order and reverse engine order to avoid one consistently running first.
        for (int round = -3; round < 7; round++)
        {
            string[] modes = ["sync", "inline-valuetask", "worker"];
            int shift = (round + 3) % 3;
            foreach (string mode in modes.Skip(shift).Concat(modes.Take(shift)))
            foreach (bool managed in round % 2 == 0 ? new[] { true, false } : new[] { false, true })
            {
                using var fixture = new Fixture(seed, work, scenario, managed);
                Sample sample = await Measure(fixture, scenario, managed, mode, round, lane);
                // Validation/close/reopen are deliberately outside every timer.
                fixture.Validate();
                if (round >= 0) samples.Add(sample);
            }
        }
        Console.WriteLine(scenario.Name + " complete (7 paired rounds)");
    }
    var probes = await Probe(seed, work, lane);
    var report = new {
        schemaVersion = 1, kind = "m14-feasibility-experiment-not-supported-api",
        utc = DateTimeOffset.UtcNow, runtime = RuntimeInformation.FrameworkDescription,
        os = RuntimeInformation.OSDescription, arch = RuntimeInformation.ProcessArchitecture.ToString(),
        logicalProcessors = Environment.ProcessorCount,
        tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation"),
        engineSha256 = Hash(typeof(Database).Assembly.Location), nativeSha256 = Hash(native),
        harnessSha256 = Hash(Assembly.GetExecutingAssembly().Location),
        harnessSourceSha256 = Hash(Path.Combine(root, "tools/experiments/m14-async-feasibility/Program.cs")),
        nativeVersion = Marshal.PtrToStringUTF8(Native.sqlite3_libversion()),
        policy = "Single caller, one bounded blocking worker (capacity 8), no engine awaits. " +
            "Native uses identical C# calls/scheduling, not the 448-case C-batch reference. " +
            "4096-byte pages, mmap=0, cache=16 pages, auto-checkpoint=0, fullfsync=0. " +
            "BLOB reads exceed pager cache; OS file cache is uncontrolled/warm. " +
            "Every write job includes BEGIN, prepared updates, COMMIT, PASSIVE checkpoint. " +
            "Setup, open, prepare, validation and final close excluded. Process-wide allocations/CPU.",
        probes, samples
    };
    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
    File.WriteAllText(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    Console.WriteLine(output);
}
finally { Directory.Delete(work, recursive: true); }

static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
static double Us(long ticks) => ticks * 1_000_000d / Stopwatch.Frequency;
static double Percentile(double[] values, double p) => values.Order().ElementAt((int)Math.Ceiling(p * values.Length) - 1);

static async Task<Sample> Measure(Fixture fixture, Scenario scenario, bool managed, string mode,
    int round, ExperimentalLane lane)
{
    double[] latency = new double[scenario.Jobs], invoke = new double[scenario.Jobs], queue = new double[scenario.Jobs];
    int completed = 0; long checksum = 0;
    using Process process = Process.GetCurrentProcess();
    long allocated = GC.GetTotalAllocatedBytes(precise: true);
    var cpu = process.TotalProcessorTime;
    int[] gc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
    long all = Stopwatch.GetTimestamp();
    for (int i = 0; i < scenario.Jobs; i++)
    {
        long start = Stopwatch.GetTimestamp();
        if (mode == "sync") checksum += fixture.Run();
        else
        {
            Job? job = null;
            ValueTask<long> operation = mode == "inline-valuetask"
                ? ValueTask.FromResult(fixture.Run()) : lane.Submit(fixture.Run, out job);
            invoke[i] = Us(Stopwatch.GetTimestamp() - start);
            if (operation.IsCompletedSuccessfully) completed++;
            checksum += await operation.ConfigureAwait(false);
            if (job is not null) queue[i] = Us(job.Started - job.Enqueued);
        }
        latency[i] = Us(Stopwatch.GetTimestamp() - start);
        if (mode == "sync") { invoke[i] = latency[i]; completed++; }
    }
    double elapsed = Stopwatch.GetElapsedTime(all).TotalMilliseconds;
    long bytes = GC.GetTotalAllocatedBytes(precise: true) - allocated;
    double cpuMs = (process.TotalProcessorTime - cpu).TotalMilliseconds;
    for (int g = 0; g < 3; g++) gc[g] = GC.CollectionCount(g) - gc[g];
    return new(scenario.Name, managed ? "pumadb" : "sqlite", mode, round, scenario.Jobs,
        elapsed, cpuMs, bytes, gc, checksum, completed, scenario.Jobs * 1000d / elapsed,
        Percentile(latency, .5), Percentile(latency, .95), Percentile(latency, .99),
        Percentile(invoke, .5), Percentile(invoke, .99), Percentile(queue, .5), Percentile(queue, .99));
}

static async Task<object> Probe(string seed, string work, ExperimentalLane lane)
{
    // Force an actually incomplete operation without relying on a timing race.
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var held = lane.Submit(() => { entered.Set(); release.Wait(); return 0; }, out _);
    entered.Wait();
    using var fixture = new Fixture(seed, work, new("cached-read-1", 1, 1), true);
    var suspended = lane.Submit(fixture.Run, out _);
    bool incomplete = !suspended.IsCompleted;
    var pending = new List<ValueTask<long>> { suspended };
    for (int i = 0; i < 7; i++) pending.Add(lane.Submit(() => 0, out _));
    bool bounded;
    try { lane.Submit(() => 0, out _).GetAwaiter().GetResult(); bounded = false; }
    catch (InvalidOperationException) { bounded = true; }
    release.Set();
    await held;
    foreach (var item in pending) await item;
    fixture.Validate();
    // Artificial 20-ms VFS read delay, once per request, is a responsiveness
    // probe, NOT a device performance or native SQLite comparison.
    var io = new DelayedVfs();
    string file = Path.Combine(work, "delay.db"); File.Copy(seed, file);
    using var database = Database.Open(file, new() { Vfs = io, Storage = new() {
        CachePages = 1, DatabaseMmapBytes = 0, AutoCheckpointPages = 0 } });
    using var blob = database.OpenBlob("blobs", "b", 1);
    byte[] buffer = new byte[65536];
    long Read() { blob.Read(0, buffer); return buffer[4096]; }
    io.DelayNextRead = true;
    long at = Stopwatch.GetTimestamp();
    var inline = ValueTask.FromResult(Read());
    double inlineInvoke = Us(Stopwatch.GetTimestamp() - at);
    await inline;
    io.DelayNextRead = true;
    at = Stopwatch.GetTimestamp();
    var queued = lane.Submit(Read, out _);
    double workerInvoke = Us(Stopwatch.GetTimestamp() - at);
    bool ioSuspended = !queued.IsCompleted;
    await queued;
    double workerTotal = Us(Stopwatch.GetTimestamp() - at);
    if (!incomplete || !bounded || !ioSuspended || io.Delays != 2)
        throw new InvalidOperationException("Experimental completion/queue/I/O probe failed.");
    return new { forcedSuspension = incomplete, queueBoundEnforced = bounded,
        queueCapacity = 8, workerThreads = 1, injectedReadDelayMs = 20,
        injectedReads = io.Delays, inlineCompleted = inline.IsCompletedSuccessfully,
        workerIoSuspended = ioSuspended, inlineInvokeUs = inlineInvoke,
        workerInvokeUs = workerInvoke, workerCompletionUs = workerTotal,
        vfsReadCalls = io.Reads, vfsReadBytesRequested = io.Bytes };
}

sealed record Scenario(string Name, int Batch, int Jobs);
sealed record Sample(string Scenario, string Engine, string Mode, int Round, int Jobs,
    double ElapsedMs, double CpuMs, long AllocatedBytes, int[] GcCollections, long Checksum,
    int SynchronousCompletions, double JobsPerSecond, double P50Us, double P95Us, double P99Us,
    double InvokeP50Us, double InvokeP99Us, double QueueP50Us, double QueueP99Us);

sealed class Job(Func<long> operation)
{
    internal readonly TaskCompletionSource<long> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal readonly long Enqueued = Stopwatch.GetTimestamp();
    internal long Started;
    internal void Run()
    {
        Started = Stopwatch.GetTimestamp();
        try { Completion.SetResult(operation()); }
        catch (Exception e) { Completion.SetException(e); }
    }
}

sealed class ExperimentalLane : IDisposable
{
    private readonly BlockingCollection<Job> _queue = new(8);
    private readonly Thread _worker;
    internal ExperimentalLane()
    {
        _worker = new(() => { foreach (var job in _queue.GetConsumingEnumerable()) job.Run(); })
            { IsBackground = true, Name = "M14 experiment only" };
        _worker.Start();
    }
    internal ValueTask<long> Submit(Func<long> operation, out Job job)
    {
        job = new(operation);
        if (!_queue.TryAdd(job)) throw new InvalidOperationException("Experimental queue full.");
        return new(job.Completion.Task);
    }
    public void Dispose() { _queue.CompleteAdding(); _worker.Join(); _queue.Dispose(); }
}

sealed class Fixture : IDisposable
{
    private readonly string _path;
    private readonly Scenario _scenario;
    private Database? _managed;
    private Statement? _statement;
    private BlobHandle? _blob;
    private Native? _native;
    private readonly byte[] _buffer = new byte[65536];
    private int _position;
    private long _writes;
    internal Fixture(string seed, string work, Scenario scenario, bool managed)
    {
        _scenario = scenario;
        _path = Path.Combine(work, Guid.NewGuid().ToString("N") + ".db"); File.Copy(seed, _path);
        bool full = scenario.Name.Contains("-full-");
        string sql = scenario.Name.StartsWith("cached") ? "SELECT v FROM kv WHERE id=?1" : "UPDATE kv SET v=v+1 WHERE id=?1";
        if (managed)
        {
            _managed = Database.Open(_path, new() { Storage = new() { CachePages = 16,
                Durability = full ? Durability.Full : Durability.Normal, AutoCheckpointPages = 0 } });
            if (scenario.Batch == 0) _blob = _managed.OpenBlob("blobs", "b", 1);
            else { var result = _managed.Prepare(sql); Check((int)result.Code, 0); _statement = result.Statement!; }
        }
        else
        {
            _native = new(_path);
            _native.Exec($"PRAGMA cache_size=16; PRAGMA mmap_size=0; PRAGMA wal_autocheckpoint=0; " +
                $"PRAGMA synchronous={(full ? "FULL" : "NORMAL")}; PRAGMA fullfsync=0; PRAGMA checkpoint_fullfsync=0;");
            if (scenario.Batch == 0) _native.OpenBlob(); else _native.Prepare(sql);
        }
        // Warm one lookup; retain a prepared statement, but no open read transaction.
        if (scenario.Name.StartsWith("cached")) { Run(); _position = 0; }
    }
    internal long Run()
    {
        long sum = 0;
        if (_scenario.Batch == 0)
        {
            for (int offset = 0; offset < 1048576; offset += _buffer.Length)
            {
                if (_blob is not null) _blob.Read(offset, _buffer); else _native!.ReadBlob(offset, _buffer);
                // Consume identical page samples; verify every returned byte too.
                // The all-byte check is performed in Validate, outside timing.
                for (int i = 0; i < _buffer.Length; i += 4096) sum += _buffer[i];
            }
            if (sum != 32640) throw new InvalidOperationException("BLOB sample mismatch.");
            return sum;
        }
        bool write = !_scenario.Name.StartsWith("cached");
        if (write) Exec("BEGIN IMMEDIATE");
        for (int i = 0; i < _scenario.Batch; i++)
        {
            int id = ++_position % 1024 + 1;
            if (_statement is not null)
            {
                Check((int)_statement.Bind(1, (long)id), 0);
                Check((int)_statement.Step(), write ? 101 : 100);
                if (!write) { long v = _statement.GetInt64(0); if (v != id * 3) throw new Exception("Read mismatch"); sum += v; }
                Check((int)_statement.Reset(), 0);
            }
            else sum += _native!.RunStatement(id, write);
        }
        if (write)
        {
            Exec("COMMIT");
            if (_managed is not null) Check((int)_managed.Checkpoint().Code, 0); else _native!.Checkpoint();
            _writes += _scenario.Batch;
        }
        return sum;
    }
    private void Exec(string sql) { if (_managed is not null) _managed.Execute(sql); else _native!.Exec(sql); }
    internal void Validate()
    {
        if (_scenario.Batch == 0)
            for (int offset = 0; offset < 1048576; offset += _buffer.Length)
            {
                if (_blob is not null) _blob.Read(offset, _buffer); else _native!.ReadBlob(offset, _buffer);
                for (int i = 0; i < _buffer.Length; i++)
                    if (_buffer[i] != (byte)((offset + i) * 31 + (offset + i) / 4096)) throw new Exception("BLOB content mismatch");
            }
        Close();
        using var verifier = new Native(_path);
        if (verifier.Scalar("SELECT sum(v) FROM kv") != 1574400 + _writes)
            throw new InvalidOperationException("Native reopened database mismatch.");
    }
    private void Close()
    {
        _blob?.Dispose(); _blob = null; _statement?.Dispose(); _statement = null;
        _managed?.Dispose(); _managed = null; _native?.Dispose(); _native = null;
    }
    public void Dispose() { Close(); File.Delete(_path); File.Delete(_path + "-wal"); File.Delete(_path + "-shm"); }
    internal static void Check(int code, int expected) { if (code != expected) throw new InvalidOperationException($"SQLite code {code}, expected {expected}"); }
}

sealed class Native : IDisposable
{
    private nint _db, _statement, _blob;
    internal Native(string file) { Fixture.Check(sqlite3_open_v2(file, out _db, 6 | 0x10000, 0), 0); }
    internal void Exec(string sql) => Fixture.Check(sqlite3_exec(_db, sql, 0, 0, 0), 0);
    internal void Prepare(string sql) => Fixture.Check(sqlite3_prepare_v2(_db, sql, -1, out _statement, 0), 0);
    internal long RunStatement(int id, bool write)
    {
        Fixture.Check(sqlite3_bind_int64(_statement, 1, id), 0);
        Fixture.Check(sqlite3_step(_statement), write ? 101 : 100);
        long v = write ? 0 : sqlite3_column_int64(_statement, 0);
        if (!write && v != id * 3) throw new Exception("Native read mismatch");
        Fixture.Check(sqlite3_reset(_statement), 0); return v;
    }
    internal long Scalar(string sql)
    {
        Prepare(sql); Fixture.Check(sqlite3_step(_statement), 100);
        long v = sqlite3_column_int64(_statement, 0);
        Fixture.Check(sqlite3_finalize(_statement), 0); _statement = 0; return v;
    }
    internal void Checkpoint() => Fixture.Check(sqlite3_wal_checkpoint_v2(_db, "main", 0, out _, out _), 0);
    internal void OpenBlob() => Fixture.Check(sqlite3_blob_open(_db, "main", "blobs", "b", 1, 0, out _blob), 0);
    internal unsafe void ReadBlob(int offset, byte[] buffer)
    { fixed (byte* p = buffer) Fixture.Check(sqlite3_blob_read(_blob, p, buffer.Length, offset), 0); }
    internal unsafe void WriteSeedBlob(byte[] buffer)
    {
        Fixture.Check(sqlite3_blob_open(_db, "main", "blobs", "b", 1, 1, out var blob), 0);
        try { fixed (byte* p = buffer) Fixture.Check(sqlite3_blob_write(blob, p, buffer.Length, 0), 0); }
        finally { Fixture.Check(sqlite3_blob_close(blob), 0); }
    }
    public void Dispose()
    {
        if (_blob != 0) { Fixture.Check(sqlite3_blob_close(_blob), 0); _blob = 0; }
        if (_statement != 0) { Fixture.Check(sqlite3_finalize(_statement), 0); _statement = 0; }
        if (_db != 0) { Fixture.Check(sqlite3_close(_db), 0); _db = 0; }
    }
    private const string Lib = "m14_sqlite";
    [DllImport(Lib)] internal static extern nint sqlite3_libversion();
    [DllImport(Lib)] private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out nint db, int flags, nint vfs);
    [DllImport(Lib)] private static extern int sqlite3_close(nint db);
    [DllImport(Lib)] private static extern int sqlite3_exec(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, nint callback, nint arg, nint error);
    [DllImport(Lib)] private static extern int sqlite3_prepare_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int bytes, out nint statement, nint tail);
    [DllImport(Lib)] private static extern int sqlite3_bind_int64(nint statement, int index, long value);
    [DllImport(Lib)] private static extern int sqlite3_step(nint statement);
    [DllImport(Lib)] private static extern int sqlite3_reset(nint statement);
    [DllImport(Lib)] private static extern int sqlite3_finalize(nint statement);
    [DllImport(Lib)] private static extern long sqlite3_column_int64(nint statement, int column);
    [DllImport(Lib)] private static extern int sqlite3_wal_checkpoint_v2(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string schema, int mode, out int frames, out int checkpointed);
    [DllImport(Lib)] private static extern int sqlite3_blob_open(nint db, [MarshalAs(UnmanagedType.LPUTF8Str)] string schema,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string table, [MarshalAs(UnmanagedType.LPUTF8Str)] string column, long rowid, int write, out nint blob);
    [DllImport(Lib)] private static extern unsafe int sqlite3_blob_read(nint blob, byte* buffer, int count, int offset);
    [DllImport(Lib)] private static extern unsafe int sqlite3_blob_write(nint blob, byte* buffer, int count, int offset);
    [DllImport(Lib)] private static extern int sqlite3_blob_close(nint blob);
}

sealed class DelayedVfs : IVfs
{
    private readonly IVfs _inner = PlatformVfs.Default;
    internal bool DelayNextRead;
    internal long Reads, Bytes;
    internal int Delays;
    public IVfsFile Open(string path, bool readOnly = false, bool create = true) => new File(this, _inner.Open(path, readOnly, create));
    public bool Exists(string path) => _inner.Exists(path);
    public void Delete(string path) => _inner.Delete(path);
    public void SyncDirectory(string path) => _inner.SyncDirectory(path);
    public void FillRandom(Span<byte> destination) => _inner.FillRandom(destination);
    public DateTimeOffset UtcNow => _inner.UtcNow;
    public VfsCapabilities Capabilities => _inner.Capabilities;
    private sealed class File(DelayedVfs owner, IVfsFile inner) : IVfsFile
    {
        public string Path => inner.Path;
        public bool HasMoved => inner.HasMoved;
        public long Length => inner.Length;
        public int Read(long offset, Span<byte> destination)
        {
            owner.Reads++; owner.Bytes += destination.Length;
            if (owner.DelayNextRead) { owner.DelayNextRead = false; owner.Delays++; Thread.Sleep(20); }
            return inner.Read(offset, destination);
        }
        public void Write(long offset, ReadOnlySpan<byte> source) => inner.Write(offset, source);
        public void WriteGathered(long offset, ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => inner.WriteGathered(offset, a, b);
        public void Truncate(long length) => inner.Truncate(length);
        public void ResetSharedMemory() => inner.ResetSharedMemory();
        public void Sync(bool fullSync = false) => inner.Sync(fullSync);
        public bool TryLock(long offset, long length, bool exclusive) => inner.TryLock(offset, length, exclusive);
        public bool TryLockDatabaseShared() => inner.TryLockDatabaseShared();
        public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
        public void Unlock(long offset, long length) => inner.Unlock(offset, length);
        public IVfsMapping Map(long offset, int length, bool writable) => inner.Map(offset, length, writable);
        public void Dispose() => inner.Dispose();
    }
}
