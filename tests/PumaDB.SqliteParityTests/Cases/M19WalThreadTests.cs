extern alias Native;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19StorageThread")]
internal sealed partial class M19WalThreadTests
{
    private static IEnumerable<TestCaseData> CheckpointCases()
    {
        foreach (string engine in new[] { "native", "puma" })
        foreach (string mode in new[] { "Normal", "Full" })
        foreach (bool restart in new[] { false, true }) yield return new(engine, mode, restart);
    }

    [TestCaseSource(nameof(CheckpointCases))]
    public void OriginalCheckpointStarvationSchedule(string engine, string mode, bool restart)
    {
        using var run = new ThreadRun("test/tt3_checkpoint.c", engine, mode, 1024);
        using var writer = run.Open();
        Execute(writer, "CREATE TABLE t1(x)");
        using var ready = new CountdownEvent(4);
        var readers = new Task[4];
        int snapshots = 0, inserts = 0, peak = 0, checkpoints = 0;
        var callbackErrors = new ConcurrentQueue<int>();
        run.Start(10_000); // Original tt3_checkpoint duration, not a reduced sample.
        for (int i = 0; i < readers.Length; i++)
        {
            readers[i] = run.Worker(() =>
            {
                using var db = run.Open();
                bool first = true;
                do
                {
                    Execute(db, "BEGIN");
                    long before = Number(db, "SELECT count(x) FROM t1");
                    if (first) { ready.Signal(); first = false; }
                    Thread.Sleep(100);
                    Assert.That(Number(db, "SELECT count(x) FROM t1"), Is.EqualTo(before), "Held reader snapshot changed");
                    Execute(db, "COMMIT");
                    Interlocked.Increment(ref snapshots);
                } while (!run.Stopped);
            });
            Thread.Sleep(25); // Preserve the original staggered reader overlap.
        }
        Assert.That(ready.Wait(TimeSpan.FromSeconds(5)), Is.True, "Every reader must acknowledge its first snapshot");
        void OnCommit(int frames)
        {
            peak = Math.Max(peak, frames);
            if (frames < 50) return;
            int code;
            if (writer is ManagedConnection managed)
                code = (int)managed.Session.TryCheckpoint(restart ? CheckpointMode.Restart : CheckpointMode.Passive, "main").Code;
            else
                code = SQLitePCL.raw.sqlite3_wal_checkpoint_v2(((NativeConnection)writer).Handle, "main", restart ? 2 : 0, out _, out _);
            checkpoints++;
            if (code is not (0 or 5)) callbackErrors.Enqueue(code);
        }
        if (writer is ManagedConnection puma)
            puma.Session.SetWalHook((_, _, frames) => { OnCommit(checked((int)frames)); return ResultCode.Ok; });
        else
            run.NativeWalHook((NativeConnection)writer, OnCommit);
        try
        {
            do { Execute(writer, "INSERT INTO t1 VALUES(randomblob(1200))"); inserts++; } while (!run.Stopped);
        }
        finally { run.Join(readers); }
        Assert.That(callbackErrors, Is.Empty);
        Assert.That(checkpoints, Is.Positive);
        Assert.That(snapshots, Is.GreaterThanOrEqualTo(4));
        Assert.That(peak, restart ? Is.LessThanOrEqualTo(60) : Is.GreaterThanOrEqualTo(500));
        Assert.That(Number(writer, "SELECT count(*) FROM t1"), Is.EqualTo(inserts));
        Assert.That(Scalar(writer, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { restart, peak, checkpoints, snapshots, inserts, threads = 5, durationMs = 10000 });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Walthread3SixWritersPreserveOrderedAggregateHistory(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, """
            CREATE TABLE t1(cnt PRIMARY KEY,sum1,sum2);
            CREATE INDEX i1 ON t1(sum1); CREATE INDEX i2 ON t1(sum2);
            INSERT INTO t1 VALUES(0,0,0);
            """);
        long[] iterations = new long[6];
        run.Start(20_000);
        var workers = Enumerable.Range(0, 6).Select(index => run.Worker(() =>
        {
            using var db = run.Open();
            Execute(db, "PRAGMA wal_autocheckpoint=10");
            long next = index + 1;
            while (!run.Stopped)
            {
                if (Number(db, "SELECT max(cnt) FROM t1") + 1 != next) { Thread.Yield(); continue; }
                long sum1 = Number(db, "SELECT sum(cnt) FROM t1"), sum2 = Number(db, "SELECT sum(sum1) FROM t1");
                Execute(db, $"INSERT INTO t1 VALUES({next},{sum1},{sum2})");
                Assert.That(Scalar(db, "PRAGMA integrity_check"), Is.EqualTo("ok"));
                iterations[index]++; next += 6;
            }
        })).ToArray();
        run.Join(workers);
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        long count = Number(check, "SELECT count(*) FROM t1");
        Assert.That(count, Is.EqualTo(iterations.Sum() + 1));
        Assert.That(Number(check, "SELECT count(*) FROM t1 WHERE sum1<>cnt*(cnt-1)/2 OR sum2<>cnt*(cnt-1)*(cnt-2)/6"), Is.Zero);
        run.Receipt(new { schedule = "walthread3", iterations, count, durationMs = 20000 });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Walthread4IntegrityReaderOverlapsReplaceAndAutomaticCheckpoints(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, "CREATE TABLE t1(a INTEGER PRIMARY KEY,b UNIQUE)");
        int checks = 0, writes = 0;
        using var ready = new Barrier(2);
        run.Start(20_000);
        var reader = run.Worker(() =>
        {
            using var db = run.Open(); ready.SignalAndWait(TimeSpan.FromSeconds(5));
            do { Assert.That(Scalar(db, "PRAGMA integrity_check"), Is.EqualTo("ok")); checks++; } while (!run.Stopped);
        });
        var writer = run.Worker(() =>
        {
            using var db = run.Open(); Execute(db, "PRAGMA wal_autocheckpoint=15");
            ready.SignalAndWait(TimeSpan.FromSeconds(5));
            int row = 1;
            do
            {
                Execute(db, $"REPLACE INTO t1 VALUES({row},randomblob(300))");
                writes++; if (++row == 10) row = 0;
            } while (!run.Stopped);
        });
        run.Join([reader, writer]);
        Assert.That(checks, Is.Positive); Assert.That(writes, Is.GreaterThanOrEqualTo(10));
        using var check = run.Open();
        Assert.That(Number(check, "SELECT count(*) FROM t1"), Is.EqualTo(10));
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "walthread4", checks, writes, durationMs = 20000 });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Walthread5FiveConnectionsRecoverTheFullLargeWal(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode, 1024);
        using (var setup = run.Open())
        {
            Execute(setup, "CREATE TABLE t1(x); BEGIN; INSERT INTO t1 VALUES(randomblob(900))");
            for (int i = 0; i < 16; i++) Execute(setup, "INSERT INTO t1 SELECT randomblob(900) FROM t1");
            Execute(setup, "COMMIT");
            File.Copy(run.Path, run.Path + ".saved");
            File.Copy(run.Path + "-wal", run.Path + ".saved-wal");
        }
        File.Copy(run.Path + ".saved", run.Path, true);
        File.Copy(run.Path + ".saved-wal", run.Path + "-wal", true);
        File.Delete(run.Path + "-shm");
        long beforeWal = new FileInfo(run.Path + "-wal").Length;
        Assert.That(beforeWal, Is.GreaterThan(65536L * 900));
        using var ready = new Barrier(5);
        run.Start(1000);
        var workers = Enumerable.Range(0, 5).Select(_ => run.Worker(() =>
        {
            Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(5)), Is.True);
            using var db = run.Open();
            Assert.That(Number(db, "SELECT count(*) FROM t1"), Is.EqualTo(65536));
        })).ToArray();
        run.Join(workers);
        using var check = run.Open();
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "walthread5", rows = 65536, payloadBytes = 900, threads = 5, beforeWal });
    }

    private static object? Scalar(DbConnection db, string sql)
    {
        if (db is NativeConnection native)
        {
            NativeCheck(native, SQLitePCL.raw.sqlite3_prepare_v2(native.Handle, sql, out var statement));
            using (statement)
            {
                object? result = null;
                bool first = true;
                int code;
                while ((code = SQLitePCL.raw.sqlite3_step(statement)) == 100)
                {
                    if (!first) continue;
                    first = false;
                    result = SQLitePCL.raw.sqlite3_column_type(statement, 0) switch
                    {
                        1 => SQLitePCL.raw.sqlite3_column_int64(statement, 0),
                        2 => SQLitePCL.raw.sqlite3_column_double(statement, 0),
                        3 => SQLitePCL.raw.sqlite3_column_text(statement, 0).utf8_to_string(),
                        4 => SQLitePCL.raw.sqlite3_column_blob(statement, 0).ToArray(),
                        _ => DBNull.Value
                    };
                }
                NativeCheck(native, code == 101 ? 0 : code);
                return result;
            }
        }
        using var command = db.CreateCommand(); command.CommandText = sql; return command.ExecuteScalar();
    }
    private static long Number(DbConnection db, string sql) => Convert.ToInt64(Scalar(db, sql));
    private static void Execute(DbConnection db, string sql)
    {
        if (db is NativeConnection native)
        {
            // The original C driver installs a ten-millisecond busy handler.
            // Calling the C API preserves it across every statement and batch;
            // ADO command timeout handling must not replace that policy.
            NativeCheck(native, SQLitePCL.raw.sqlite3_exec(native.Handle, sql));
            return;
        }
        using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery();
    }

    private static void NativeCheck(NativeConnection db, int code)
    {
        if (code != 0) throw new Native::Microsoft.Data.Sqlite.SqliteException(
            SQLitePCL.raw.sqlite3_errmsg(db.Handle).utf8_to_string(), code & 255, code);
    }

    private sealed class ThreadRun : IDisposable
    {
        private readonly string _source, _sourceHash, _engine, _mode, _folder;
        private readonly int _pageSize;
        private readonly Stopwatch _clock = new();
        private readonly CancellationTokenSource _cancel = new();
        private System.Runtime.ExceptionServices.ExceptionDispatchInfo? _firstFailure;
        private readonly ConcurrentDictionary<DbConnection, List<Delegate>> _nativeCallbacks = [];
        private readonly Dictionary<string, string> _ownerHashes;
        private readonly string _engineHash;
        private static readonly nint Library = NativeLibrary.Load(System.IO.Path.Combine(Oracle.Root, "artifacts/native/enabled",
            OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib"));
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int BusyCallback(nint state, int attempts);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int WalCallback(nint state, nint db, nint name, int frames);
        private int _duration;
        internal string Path { get; }
        internal bool Stopped => _cancel.IsCancellationRequested || _clock.ElapsedMilliseconds >= _duration;
        internal ThreadRun(string source, string engine, string mode, int pageSize = 4096)
        {
            _source = source; _engine = engine; _mode = mode; _pageSize = pageSize;
            string EnginePath() => engine == "native" ? System.IO.Path.Combine(Oracle.Root, "artifacts/native/enabled",
                OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib") : typeof(PumaDB.Api.Database).Assembly.Location;
            static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
            _engineHash = Hash(EnginePath());
            _ownerHashes = new[] { "M19WalThreadTests.cs", "M19StorageThreadOperations.cs", "M19ThreadMoreOperations.cs", "M19ThreadStressOperations.cs" }
                .ToDictionary(name => name, name => Hash(System.IO.Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Cases", name)));
            _sourceHash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(System.IO.Path.Combine(Oracle.Root, "vendor/sqlite/source", source))));
            using var ledger = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
            Assert.That(_sourceHash, Is.EqualTo(ledger.RootElement.GetProperty("files").EnumerateArray().Single(r => r.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
            _folder = System.IO.Path.Combine(Oracle.Root, "artifacts/m19-storage/thread3", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder); Path = System.IO.Path.Combine(_folder, "test.db");
        }
        internal void Start(int milliseconds) { _duration = milliseconds; _clock.Start(); }
        internal unsafe DbConnection Open()
        {
            bool Retry() { Thread.Sleep(10); return !_cancel.IsCancellationRequested && (!_clock.IsRunning || _clock.ElapsedMilliseconds < _duration + 180000); }
            DbConnection db = _engine == "native" ? new NativeConnection($"Data Source={Path};Pooling=False") :
                new ManagedConnection($"Data Source={Path}") { Options = new() { Storage = new() { PageSize = _pageSize, AutoCheckpointPages = 0, BusyHandler = _ => Retry() } } };
            try
            {
            db.Open();
            // Original busyhandler sleeps 10 ms and retries forever. Retain
            // that cadence, with a bounded escape only for a failing worker.
            if (db is ManagedConnection managed) managed.Session.SetBusyHandler(_ => Retry());
            else
            {
                BusyCallback callback = (_, _) => Retry() ? 1 : 0;
                _nativeCallbacks[db] = [callback];
                db.Disposed += (_, _) => _nativeCallbacks.TryRemove(db, out _);
                var install = (delegate* unmanaged[Cdecl]<nint, nint, nint, int>)NativeLibrary.GetExport(Library, "sqlite3_busy_handler");
                Assert.That(install(((NativeConnection)db).Handle!.DangerousGetHandle(), Marshal.GetFunctionPointerForDelegate(callback), 0), Is.Zero);
            }
            Execute(db, $"PRAGMA page_size={_pageSize}; PRAGMA journal_mode=WAL; PRAGMA synchronous={_mode}; PRAGMA wal_autocheckpoint=0");
            return db;
            }
            catch { db.Dispose(); throw; }
        }
        internal unsafe void NativeWalHook(NativeConnection db, Action<int> action)
        {
            WalCallback callback = (_, _, _, frames) => { action(frames); return 0; };
            _nativeCallbacks[db].Add(callback);
            var install = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint>)NativeLibrary.GetExport(Library, "sqlite3_wal_hook");
            install(db.Handle!.DangerousGetHandle(), Marshal.GetFunctionPointerForDelegate(callback), 0);
        }
        internal Task Worker(Action action) => Task.Factory.StartNew(() =>
        {
            try { action(); }
            catch (Exception error)
            {
                Interlocked.CompareExchange(ref _firstFailure,
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error), null);
                _cancel.Cancel();
                throw;
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        internal void Join(Task[] tasks)
        {
            // Stop starting new batches at the original duration. A batch
            // already in progress must still finish: the C driver does not
            // turn its infinite busy handler into BUSY ten seconds later.
            // Keep the same bounded 180-second cleanup allowance as the native
            // driver launcher, including final scans of a large starved WAL.
            try { Task.WhenAll(tasks).WaitAsync(TimeSpan.FromMilliseconds(_duration + 180000)).GetAwaiter().GetResult(); }
            catch { _firstFailure?.Throw(); throw; }
            finally
            {
                _cancel.Cancel();
                try { Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult(); }
                catch when (_firstFailure is not null) { }
            }
        }
        internal void Receipt(object results) => File.WriteAllText(System.IO.Path.Combine(_folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source = _source, sourceSha256 = _sourceHash, ownerHashes = _ownerHashes, engineSha256 = _engineHash,
            engine = _engine, mode = _mode, pageSize = _pageSize, results,
            elapsedMs = _clock.ElapsedMilliseconds, batchCompletionAllowanceMs = 180000,
            boundary = "Original thread populations, workloads and durations; WAL/NORMAL and WAL/FULL replace native synchronous=OFF. Real dedicated threads and independent connections, with bounded failure cleanup."
        }, new JsonSerializerOptions { WriteIndented = true }));
        public void Dispose() { _cancel.Cancel(); _cancel.Dispose(); }
    }
}
