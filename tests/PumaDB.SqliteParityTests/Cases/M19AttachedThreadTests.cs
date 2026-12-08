extern alias Native;
using System.Collections.Concurrent;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19StorageThread")]
internal sealed class M19AttachedThreadTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (string engine in new[] { "native", "puma" })
        foreach (string mode in new[] { "Normal", "Full" })
        foreach (int workers in new[] { 2, 10 }) yield return new(engine, mode, workers);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalThreadtest4AttachedDatabases(string engine, string mode, int workers)
    {
        const string source = "test/threadtest4.c";
        string sourceHash = Hash(Path.Combine(Oracle.Root, "vendor/sqlite/source", source));
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(sourceHash, Is.EqualTo(ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(row => row.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/thread4", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string[] paths = Enumerable.Range(1, 3).Select(i => Path.Combine(folder, $"tt4-test{i}.db")).ToArray();
        int[][] orders = [[1, 2, 3], [1, 3, 2], [2, 1, 3], [2, 3, 1], [3, 1, 2], [3, 2, 1]];
        string[] columns = ["a,b,c", "d,e,f", "x,y,z"];
        var writerMutex = new object(); // The original driver serializes writers explicitly.
        using var cancel = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var failures = new ConcurrentQueue<Exception>();
        var clock = Stopwatch.StartNew();
        using var keeper = Open([1, 2, 3]);
        for (int table = 1; table <= 3; table++)
        {
            string schema = table == 1 ? "main" : $"aux{table - 1}";
            string[] names = columns[table - 1].Split(',');
            Execute(keeper, $"CREATE TABLE {schema}.t{table}(tid INTEGER,sp,{columns[table - 1]});" +
                $"CREATE INDEX {schema}.t{table}tid ON t{table}(tid);" +
                $"CREATE INDEX {schema}.t{table}values ON t{table}({names[0]},{names[1]})");
        }
        var completed = new int[workers];
        var rowsStepped = new int[workers];
        var releases = new int[workers];
        var vacuums = new int[workers];
        var selectedOrders = new int[6];
        using var start = new Barrier(workers);
        var tasks = Enumerable.Range(1, workers).Select(tid => Task.Factory.StartNew(() =>
        {
            try
            {
                Assert.That(start.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                for (int outer = 1; outer <= workers; outer++)
                {
                    cancel.Token.ThrowIfCancellationRequested();
                    int order = (tid + outer) % 6;
                    Interlocked.Increment(ref selectedOrders[order]);
                    using var db = Open(orders[order]);
                    for (int batch = 0; batch < 4; batch++)
                    for (int offset = 0; offset < 3; offset++)
                    {
                        int table = (tid + outer + offset) % 3 + 1;
                        lock (writerMutex)
                            Execute(db, $"WITH RECURSIVE c(i) AS (VALUES({batch * 100 + 1}) " +
                                $"UNION ALL SELECT i+1 FROM c WHERE i<{(batch + 1) * 100}) " +
                                $"INSERT INTO t{table}(tid,sp,{columns[table - 1]}) " +
                                $"SELECT {tid},zeroblob(3000),i,printf('%d',i),i FROM c");
                    }
                    Assert.That(Number(db, $"SELECT count(a) FROM t1 WHERE tid={tid}"), Is.EqualTo(400));
                    if ((outer + tid) % 3 == 0)
                    {
                        if (db is ManagedConnection puma) puma.Session.ReleaseMemory();
                        else ReleaseNativeMemory((NativeConnection)db);
                        releases[tid - 1]++;
                    }
                    lock (writerMutex)
                        Execute(db, "BEGIN;UPDATE t1 SET c=NULL WHERE a=55;UPDATE t2 SET f=NULL WHERE d=42;" +
                            "UPDATE t3 SET z=NULL WHERE x=31;ROLLBACK");
                    if (outer == tid)
                    {
                        lock (writerMutex) Execute(db, "VACUUM");
                        vacuums[tid - 1]++;
                    }
                    using (var query = db.CreateCommand())
                    {
                        // Preserve the original unbounded 400^3 join. Dispose
                        // after N rows rather than changing the SQL with LIMIT.
                        query.CommandText = "SELECT t1.rowid,t2.rowid,t3.rowid FROM t1,t2,t3 " +
                            $"WHERE t1.tid={tid} AND t2.tid={tid} AND t3.tid={tid} " +
                            "AND t1.a<>t2.d AND t2.d<>t3.x ORDER BY 1,2,3";
                        using var reader = query.ExecuteReader();
                        long[]? previous = null;
                        for (int row = 0; row < workers; row++)
                        {
                            Assert.That(reader.Read(), Is.True);
                            long[] value = [reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2)];
                            if (previous is not null)
                                Assert.That(Compare(previous, value), Is.LessThan(0), "Ordered prefix");
                            previous = value;
                            rowsStepped[tid - 1]++;
                            Thread.Yield();
                        }
                    }
                    // Supplemental rollback controls retain all original rows.
                    Assert.That(Number(db, $"SELECT count(*) FROM t1 WHERE tid={tid} AND c IS NULL"), Is.Zero);
                    Assert.That(Number(db, $"SELECT count(*) FROM t2 WHERE tid={tid} AND f IS NULL"), Is.Zero);
                    Assert.That(Number(db, $"SELECT count(*) FROM t3 WHERE tid={tid} AND z IS NULL"), Is.Zero);
                    if ((tid + outer) % 2 != 0)
                    {
                        lock (writerMutex)
                            Execute(db, $"BEGIN;DELETE FROM t1 WHERE tid={tid};DELETE FROM t2 WHERE tid={tid};" +
                                $"DELETE FROM t3 WHERE tid={tid};COMMIT");
                    }
                    else
                        for (int table = 1; table <= 3; table++)
                            lock (writerMutex) Execute(db, $"DELETE FROM t{table} WHERE tid={tid}");
                    completed[tid - 1]++;
                }
            }
            catch (Exception error) { failures.Enqueue(error); cancel.Cancel(); throw; }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        try { Task.WhenAll(tasks).WaitAsync(TimeSpan.FromMinutes(6)).GetAwaiter().GetResult(); }
        catch
        {
            cancel.Cancel();
            try { Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult(); } catch { }
            if (failures.TryPeek(out var first)) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
            throw;
        }
        Assert.That(completed, Is.All.EqualTo(workers));
        Assert.That(rowsStepped, Is.All.EqualTo(workers * workers));
        Assert.That(vacuums, Is.All.EqualTo(1));
        Assert.That(releases.Sum(), Is.EqualTo(Enumerable.Range(1, workers)
            .Sum(tid => Enumerable.Range(1, workers).Count(outer => (outer + tid) % 3 == 0))));
        if (workers == 10) Assert.That(selectedOrders, Is.All.Positive);
        for (int table = 1; table <= 3; table++)
        {
            Assert.That(Number(keeper, $"SELECT count(*) FROM t{table}"), Is.Zero);
            string schema = table == 1 ? "main" : $"aux{table - 1}";
            Assert.That(Scalar(keeper, $"PRAGMA {schema}.integrity_check"), Is.EqualTo("ok"));
        }
        File.WriteAllText(Path.Combine(folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source, sourceSha256 = sourceHash, engine, mode, workers, completed, rowsStepped, releases,
            vacuums, selectedOrders, elapsedMs = clock.ElapsedMilliseconds,
            ownerSha256 = Hash(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Cases/M19AttachedThreadTests.cs")),
            engineSha256 = Hash(engine == "puma" ? typeof(PumaDB.Api.Database).Assembly.Location :
                Path.Combine(Oracle.Root, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" :
                    OperatingSystem.IsMacOS() ? "libsqlite3.dylib" : "libsqlite3.so")),
            boundary = "All original N-by-N rounds, 400 rows/table/worker, 3000-byte payloads, six attach orders, " +
                "rollback, VACUUM, memory release, unbounded early-finalized joins and alternating deletion transactions. " +
                "Independent caches and WAL/NORMAL or WAL/FULL on all three databases replace native shared-cache, " +
                "synchronous=OFF and rollback attachments. The unchanged C reference owns those native controls."
        }, new JsonSerializerOptions { WriteIndented = true }));

        DbConnection Open(int[] order)
        {
            DbConnection db = engine == "native" ? new NativeConnection($"Data Source={paths[order[0] - 1]};Pooling=False") :
                new ManagedConnection($"Data Source={paths[order[0] - 1]}");
            try
            {
                db.Open();
                Execute(db, "PRAGMA busy_timeout=10000");
                if (engine == "native") Execute(db, "PRAGMA read_uncommitted=ON");
                if (db is ManagedConnection puma) puma.Session.SetProgressHandler(1000, () => cancel.IsCancellationRequested);
                else SQLitePCL.raw.sqlite3_progress_handler(((NativeConnection)db).Handle, 1000,
                    _ => cancel.IsCancellationRequested ? 1 : 0, null);
                Execute(db, $"ATTACH '{paths[order[1] - 1].Replace("'", "''")}' AS aux1;" +
                    $"ATTACH '{paths[order[2] - 1].Replace("'", "''")}' AS aux2");
                foreach (string schema in new[] { "main", "aux1", "aux2" })
                {
                    Assert.That(Scalar(db, $"PRAGMA {schema}.journal_mode=WAL"), Is.EqualTo("wal"));
                    Execute(db, $"PRAGMA {schema}.synchronous={mode}");
                }
                return db;
            }
            catch { db.Dispose(); throw; }
        }
    }

    private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    private static readonly nint NativeLibraryHandle = NativeLibrary.Load(Path.Combine(Oracle.Root,
        "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" :
            OperatingSystem.IsMacOS() ? "libsqlite3.dylib" : "libsqlite3.so"));
    private static unsafe void ReleaseNativeMemory(NativeConnection db)
    {
        var release = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(NativeLibraryHandle, "sqlite3_db_release_memory");
        Assert.That(release(db.Handle!.DangerousGetHandle()), Is.Zero);
    }
    private static int Compare(long[] left, long[] right)
    {
        for (int i = 0; i < left.Length; i++) { int order = left[i].CompareTo(right[i]); if (order != 0) return order; }
        return 0;
    }
    private static object? Scalar(DbConnection db, string sql)
    {
        using var command = db.CreateCommand(); command.CommandText = sql; return command.ExecuteScalar();
    }
    private static long Number(DbConnection db, string sql) => Convert.ToInt64(Scalar(db, sql));
    private static void Execute(DbConnection db, string sql)
    {
        using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery();
    }
}
