extern alias Native;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19StorageThread")]
internal sealed class M19LegacyThreadTests
{
    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Threadtest1RetainsTenWorkersAllQueriesAndFiveDatabasePairs(string engine, string mode)
    {
        using var run = new Workload("threadtest1.c", engine, mode);
        for (int file = 1; file <= 5; file++)
            using (run.Open($"testdb-{file}", initialize: true)) { }
        using var start = new Barrier(10);
        int[] threads = new int[10], iterations = new int[10], queries = new int[10];
        run.Join(Enumerable.Range(0, 10).Select(worker => run.Worker(() =>
        {
            threads[worker] = Environment.CurrentManagedThreadId;
            Assert.That(start.SignalAndWait(TimeSpan.FromSeconds(15)), Is.True);
            int table = worker % 2 + 1, file = (worker + 2) / 2;
            for (int iteration = 0; iteration < 10; iteration++)
            {
                using var db = run.Open($"testdb-{file}");
                SetTimeout(db, 2000);
                run.Require(db, $"CREATE TABLE t{table}(a,b,c)");
                for (int i = 1; i <= 100; i++)
                    run.Require(db, $"INSERT INTO t{table} VALUES({i},{2 * i},{i * i})");
                Assert.That(run.Query(db, $"SELECT count(*) FROM t{table}"), Is.EqualTo(new object[] { 100L }));
                // Keep AVG as a real value: integer conversion would hide a
                // fractional wrong answer and the old SQLite-2 text spelling.
                Assert.That(run.Query(db, $"SELECT avg(b) FROM t{table}"), Is.EqualTo(new object[] { 101d }));
                run.Require(db, $"DELETE FROM t{table} WHERE a>50");
                Assert.That(run.Query(db, $"SELECT avg(b) FROM t{table}"), Is.EqualTo(new object[] { 51d }));
                for (int i = 1; i <= 50; i++)
                    Assert.That(run.Query(db, $"SELECT b,c FROM t{table} WHERE a={i}"),
                        Is.EqualTo(new object[] { 2L * i, (long)i * i }));
                run.Require(db, $"DROP TABLE t{table}");
                queries[worker] += 53;
                iterations[worker]++;
            }
        })).ToArray());
        Assert.That(threads.Distinct().Count(), Is.EqualTo(10));
        Assert.That(iterations, Is.All.EqualTo(10));
        Assert.That(queries, Is.All.EqualTo(530));
        for (int file = 1; file <= 5; file++)
            run.Integrity($"testdb-{file}", "SELECT count(*) FROM sqlite_schema WHERE type='table'", [0L]);
        run.Receipt(new { threads, iterations, queries, inserts = 10_000,
            boundary = "All ten workers, five paired databases, ten iterations, 100 autocommit inserts, both AVG values and fifty point reads remain. WAL replaces the old rollback default. A bounded 2000-ms busy timeout replaces the original ~2.5-ms callback allowance, which failed the compatibility control in native-legacy-706. Worker joins remove the native detached-thread early-exit race." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Threadtest2RetainsAllFiftyThousandOpenInsertCloseAttempts(string engine, string mode)
    {
        using var run = new Workload("threadtest2.c", engine, mode);
        using (var setup = run.Open("test.db", initialize: true)) run.Require(setup, "CREATE TABLE t1(x)");
        using var start = new Barrier(5);
        int[] threads = new int[5], attempts = new int[5], inserted = new int[5], busy = new int[5];
        run.Join(Enumerable.Range(0, 5).Select(worker => run.Worker(() =>
        {
            threads[worker] = Environment.CurrentManagedThreadId;
            Assert.That(start.SignalAndWait(TimeSpan.FromSeconds(15)), Is.True);
            for (int i = 0; i < 10_000; i++)
            {
                using var db = run.Open("test.db");
                // The source deliberately attempts each INSERT just once and
                // ignores its result. Preserve that contention, but record and
                // reject every error other than actual BUSY.
                SetTimeout(db, 0);
                int code = Sql(db, "INSERT INTO t1 VALUES('bogus data')", out _);
                Assert.That(code & 255, Is.AnyOf(0, 5));
                if (code == 0) inserted[worker]++; else busy[worker]++;
                attempts[worker]++;
            }
        })).ToArray());
        Assert.That(threads.Distinct().Count(), Is.EqualTo(5));
        Assert.That(attempts, Is.All.EqualTo(10_000));
        Assert.That(inserted.Sum(), Is.Positive);
        Assert.That(inserted.Sum() + busy.Sum(), Is.EqualTo(50_000));
        run.Integrity("test.db", "SELECT count(*),sum(x IS NOT 'bogus data') FROM t1", [(long)inserted.Sum(), 0L]);
        run.Receipt(new { threads, attempts, inserted, busy,
            boundary = "All five dedicated workers and 10000 open/insert/close iterations remain. WAL/NORMAL and WAL/FULL replace native OFF. Eager managed Open and SQL configuration retry only actual BUSY with a bounded deadline. INSERT has no retry or busy timeout, as in the original. Final rows equal observed successful attempts, with all payloads and fresh native integrity checked. The commented-out original integrity callback is not counted as an original assertion." });
    }

    private static void SetTimeout(DbConnection db, int milliseconds)
    {
        if (db is ManagedConnection managed) managed.Session.SetBusyTimeout(milliseconds);
        else Assert.That(SQLitePCL.raw.sqlite3_busy_timeout(((NativeConnection)db).Handle, milliseconds), Is.Zero);
    }

    private static int Sql(DbConnection db, string sql, out object[] values)
    {
        var rows = new List<object>();
        int code;
        if (db is ManagedConnection managed)
            code = (int)managed.Session.TryExecute(sql, (row, _) =>
            {
                foreach (var value in row)
                    rows.Add(value.Type switch
                    {
                        StorageClass.Integer => value.ToInteger(), StorageClass.Real => value.ToReal(),
                        StorageClass.Text => value.GetText(), _ => throw new InvalidDataException("Unexpected result storage class")
                    });
                return true;
            });
        else
        {
            // Direct C API calls preserve the per-source busy handler. An ADO
            // command would silently replace it with its command timeout.
            code = SQLitePCL.raw.sqlite3_prepare_v2(((NativeConnection)db).Handle, sql, out var statement);
            using (statement)
            {
                if (code == 0)
                {
                    while ((code = SQLitePCL.raw.sqlite3_step(statement)) == 100)
                        for (int i = 0; i < SQLitePCL.raw.sqlite3_column_count(statement); i++)
                            rows.Add(SQLitePCL.raw.sqlite3_column_type(statement, i) switch
                            {
                                1 => SQLitePCL.raw.sqlite3_column_int64(statement, i),
                                2 => SQLitePCL.raw.sqlite3_column_double(statement, i),
                                3 => SQLitePCL.raw.sqlite3_column_text(statement, i).utf8_to_string()!,
                                _ => throw new InvalidDataException("Unexpected result storage class")
                            });
                    if (code == 101) code = 0;
                }
            }
        }
        values = rows.ToArray();
        return code;
    }

    private sealed class Workload : IDisposable
    {
        private readonly string _source, _engine, _mode, _folder;
        private readonly CancellationTokenSource _deadline = new(TimeSpan.FromSeconds(240));
        private int _openBusy, _sqlBusy, _opens;

        internal Workload(string source, string engine, string mode)
        {
            _source = source; _engine = engine; _mode = mode;
            _folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/legacy-threads", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
                "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
            Assert.That(Hash(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", source)), Is.EqualTo(selection.RootElement
                .GetProperty("files").EnumerateArray().Single(r => r.GetProperty("path").GetString() == "test/" + source)
                .GetProperty("sourceSha256").GetString()));
        }

        internal DbConnection Open(string file, bool initialize = false)
        {
            while (true)
            {
                _deadline.Token.ThrowIfCancellationRequested();
                string path = Path.Combine(_folder, file);
                DbConnection db = _engine == "native" ? new NativeConnection($"Data Source={path};Pooling=False") :
                    new ManagedConnection($"Data Source={path}") { Options = new() { Storage = new()
                        { Durability = Enum.Parse<Durability>(_mode) } } };
                try
                {
                    db.Open();
                    SetTimeout(db, 0);
                    if (initialize) Require(db, "PRAGMA journal_mode=WAL");
                    Require(db, $"PRAGMA synchronous={_mode}");
                    Interlocked.Increment(ref _opens);
                    return db;
                }
                catch (ManagedException error) when (error.SqliteErrorCode == 5)
                {
                    db.Dispose();
                    Interlocked.Increment(ref _openBusy);
                    Thread.Yield();
                }
                catch { db.Dispose(); throw; }
            }
        }

        internal object[] Query(DbConnection db, string sql)
        {
            while (true)
            {
                _deadline.Token.ThrowIfCancellationRequested();
                int code = Sql(db, sql, out object[] values);
                if (code == 0) return values;
                Assert.That(code & 255, Is.EqualTo(5), sql);
                // Retrying a partly delivered rowset could hide duplicates.
                Assert.That(values, Is.Empty, sql);
                Interlocked.Increment(ref _sqlBusy);
                Thread.Yield();
            }
        }

        internal void Require(DbConnection db, string sql) => Query(db, sql);

        internal Task Worker(Action action) => Task.Factory.StartNew(() =>
        {
            Assert.That(Thread.CurrentThread.IsThreadPoolThread, Is.False);
            try { action(); }
            catch { _deadline.Cancel(); throw; }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        internal void Join(Task[] tasks) => Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(245)).GetAwaiter().GetResult();

        internal void Integrity(string file, string sql, object[] expected)
        {
            using (var db = Open(file))
            {
                Assert.That(Query(db, "PRAGMA integrity_check"), Is.EqualTo(new object[] { "ok" }));
                Assert.That(Query(db, sql), Is.EqualTo(expected));
                Assert.That(Query(db, "PRAGMA wal_checkpoint(TRUNCATE)"), Is.EqualTo(new object[] { 0L, 0L, 0L }));
            }
            using var native = new NativeConnection($"Data Source={Path.Combine(_folder, file)};Pooling=False");
            native.Open();
            Assert.That(Query(native, "PRAGMA integrity_check"), Is.EqualTo(new object[] { "ok" }));
            Assert.That(Query(native, sql), Is.EqualTo(expected));
        }

        internal void Receipt(object results) => File.WriteAllText(Path.Combine(_folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source = "test/" + _source, sourceSha256 = Hash(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", _source)),
            ownerSha256 = Hash(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Cases/M19LegacyThreadTests.cs")),
            engineSha256 = Hash(_engine == "puma" ? typeof(Database).Assembly.Location : Path.Combine(Oracle.Root,
                "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib")),
            engine = _engine, mode = _mode, opens = _opens, openBusyRetries = _openBusy, sqlBusyRetries = _sqlBusy, results
        }, new JsonSerializerOptions { WriteIndented = true }));

        private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        public void Dispose() { _deadline.Cancel(); _deadline.Dispose(); }
    }
}
