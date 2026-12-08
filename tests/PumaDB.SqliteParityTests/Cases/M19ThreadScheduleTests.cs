extern alias Native;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.SqliteParity;
using PumaDB.Platform;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19StorageThread")]
internal sealed class M19ThreadScheduleTests
{
    [TestCase("native", "Normal", false), TestCase("native", "Full", false)]
    [TestCase("puma", "Normal", false), TestCase("puma", "Full", false)]
    [TestCase("native", "Normal", true), TestCase("native", "Full", true)]
    [TestCase("puma", "Normal", true), TestCase("puma", "Full", true)]
    public void Threadtest5RunsAllHundredTasksOnFourIndependentConnections(string engine, string mode, bool memory)
    {
        const string source = "test/threadtest5.c";
        string hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(
            Path.Combine(Oracle.Root, "vendor/sqlite/source", source))));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(hash, Is.EqualTo(selection.RootElement.GetProperty("files").EnumerateArray()
            .Single(row => row.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/thread5", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        var memoryVfs = memory ? new MemoryVfs() : null;
        string nativePath = memory ? "file:/m19-thread5-" + Guid.NewGuid().ToString("N") + "?vfs=memdb" : path;
        var completed = new ConcurrentDictionary<int, string>();
        using var populated = new ManualResetEventSlim();
        int busyRetries = 0;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        using var setup = Open();
        Execute(setup, """
            DROP TABLE IF EXISTS task;
            DROP TABLE IF EXISTS p1;
            DROP TABLE IF EXISTS p2;
            DROP TABLE IF EXISTS verify;
            CREATE TABLE IF NOT EXISTS task(tid INTEGER PRIMARY KEY, doneby TEXT);
            WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<100)
            INSERT INTO task(tid) SELECT x FROM c;
            """);
        // Dedicated threads retain the original in-process connection/lock
        // ownership. No global writer mutex serializes the worker workload.
        var workers = Enumerable.Range(0, 4).Select(index => Task.Factory.StartNew(() =>
        {
            string name = $"W{index:00}";
            using var db = Open();
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                object? result = Retry(() => Scalar(db, $"UPDATE task SET doneby='{name}' WHERE tid=(SELECT tid FROM task WHERE doneby IS NULL LIMIT 1) RETURNING tid"));
                if (result is null or DBNull) break;
                int task = Convert.ToInt32(result);
                if (task == 1) Write(db, "CREATE TABLE IF NOT EXISTS p1(x INTEGER PRIMARY KEY)");
                else if (task is >= 2 and <= 51)
                {
                    WaitForTable(db, "p1");
                    int first = (task - 2) * 200 + 1;
                    for (int value = first; value < first + 200; value++)
                        if (IsPrime(value)) Write(db, $"INSERT INTO p1(x) VALUES({value})");
                }
                else if (task == 52)
                {
                    Write(db, "CREATE TABLE IF NOT EXISTS p2(x INTEGER PRIMARY KEY)");
                    Write(db, """
                        WITH RECURSIVE c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<10000)
                        INSERT INTO p2(x) SELECT x FROM c;
                        """);
                    populated.Set();
                }
                else if (task is >= 53 and <= 62)
                {
                    WaitForTable(db, "p2");
                    // The original CREATE and INSERT commit separately. Seeing
                    // the table alone can let DELETE finish before population,
                    // even with native SQLite. Retain the independent workers,
                    // but make this required data dependency explicit.
                    populated.Wait(cancellation.Token);
                    int first = (task - 53) * 10 + 2;
                    for (int divisor = first; divisor <= first + 9; divisor++)
                        Write(db, $"DELETE FROM p2 WHERE x>{divisor} AND (x % {divisor})==0");
                }
                Assert.That(completed.TryAdd(task, name), Is.True, "A task may only be claimed once");
                Thread.Sleep(1); // Preserve the original yield after each task.
            }
        }, cancellation.Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        try
        {
            Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(125)).GetAwaiter().GetResult();
        }
        finally
        {
            cancellation.Cancel();
            Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
        }
        Assert.That(completed.Keys.Order(), Is.EqualTo(Enumerable.Range(1, 100)));
        Assert.That(Convert.ToInt64(Scalar(setup, "SELECT count(*) FROM p2")), Is.GreaterThanOrEqualTo(10));
        Assert.That(Scalar(setup, "SELECT x FROM p1 EXCEPT SELECT x FROM p2"), Is.Null);
        Assert.That(Scalar(setup, "SELECT x FROM p2 EXCEPT SELECT x FROM p1"), Is.Null);
        // Keep the original bidirectional EXCEPT checks and add a fixed
        // population control so matching partial worker output cannot pass.
        Assert.That(Convert.ToInt64(Scalar(setup, "SELECT count(*) FROM p1")), Is.EqualTo(1230));
        Assert.That(Scalar(setup, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        Execute(setup, "PRAGMA wal_checkpoint(TRUNCATE)");
        if (memory) Assert.That(File.Exists(path), Is.False, "The shared memory fixture unexpectedly used a disk database");
        File.WriteAllText(Path.Combine(folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source, sourceSha256 = hash, engine, mode, memory, workerThreads = 4, busyRetries,
            storage = memory ? engine == "native" ? "native memdb VFS / MEMORY journal" : "shared MemoryVfs / WAL" : "disk / WAL",
            boundary = "Keep all 100 tasks, four workers and 10,000 candidates. Both engines wait for task 52's population before dependent deletes: the original table-existence signal races its separate INSERT commit. Retain the original 2 s busy timeout per attempt, but retry and count plain BUSY within the 120 s workload deadline instead of dropping original work on slower FULL storage. BUSY_SNAPSHOT and all other errors still fail. Native's original memdb VFS uses MEMORY journaling; the managed named memory VFS retains WAL ownership. This is a shared-memory workload comparison, not a claim of native in-memory WAL or physical durability.",
            tasks = completed.OrderBy(pair => pair.Key).ToArray(), candidates = 10000, primesIncludingOne = 1230
        }, new JsonSerializerOptions { WriteIndented = true }));

        T Retry<T>(Func<T> operation)
        {
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                try { return operation(); }
                catch (DbException error) when (IsPlainBusy(error))
                {
                    // The original C driver discards failed exec operations.
                    // Both engines can exhaust 2 s on FULL storage; retain all
                    // work and final population checks in the owned fixture.
                    Interlocked.Increment(ref busyRetries);
                    Thread.Sleep(1);
                }
            }
        }

        void Write(DbConnection db, string sql) => Retry(() => { Execute(db, sql); return 0; });

        DbConnection Open()
        {
            DbConnection db = engine == "native"
                ? new NativeConnection($"Data Source={nativePath};Pooling=False")
                : new ManagedConnection($"Data Source={path}") { Options = new() { Vfs = memoryVfs } };
            db.Open();
            Assert.That(Scalar(db, "PRAGMA journal_mode=WAL"), Is.EqualTo(memory && engine == "native" ? "memory" : "wal"));
            Execute(db, $"PRAGMA synchronous={mode}; PRAGMA busy_timeout=2000");
            return db;
        }

        void WaitForTable(DbConnection db, string table)
        {
            while (Scalar(db, $"SELECT 1 FROM sqlite_schema WHERE name='{table}'") is null)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                Thread.Sleep(1);
            }
        }
    }

    private static bool IsPlainBusy(DbException error) => error switch
    {
        ManagedException managed => managed.SqliteExtendedErrorCode == 5,
        NativeException native => native.SqliteExtendedErrorCode == 5,
        _ => false
    };

    private static object? Scalar(DbConnection db, string sql)
    {
        using var command = db.CreateCommand();
        // Native ADO otherwise replaces PRAGMA busy_timeout with its 30 s
        // default on the next command. Retain the original 2 s on both sides.
        command.CommandTimeout = 2;
        command.CommandText = sql;
        try { return command.ExecuteScalar(); }
        catch (ManagedException error)
        {
            if (!IsPlainBusy(error)) TestContext.Error.WriteLine($"SQL failed with extended code {error.SqliteExtendedErrorCode}: {sql}");
            throw;
        }
    }

    private static void Execute(DbConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandTimeout = 2;
        command.CommandText = sql;
        try { command.ExecuteNonQuery(); }
        catch (ManagedException error)
        {
            if (!IsPlainBusy(error)) TestContext.Error.WriteLine($"SQL failed with extended code {error.SqliteExtendedErrorCode}: {sql}");
            throw;
        }
    }

    private static bool IsPrime(int value)
    {
        if (value < 2) return true; // threadtest5 deliberately includes 1.
        for (int divisor = 2; divisor * divisor <= value; divisor++)
            if (value % divisor == 0) return false;
        return true;
    }
}
