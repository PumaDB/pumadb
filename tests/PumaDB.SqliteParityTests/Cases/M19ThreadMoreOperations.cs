extern alias Native;
using System.Data.Common;
using System.Security.Cryptography;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Values;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParityTests;

internal sealed partial class M19WalThreadTests
{
    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Walthread1TenWritersVerifyDigestSnapshotsWhileCheckpointing(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode);
        using (var setup = run.Open())
        {
            using var registration = RegisterDigest(setup);
            // sqlite3_value_text preserves these blob bytes and stops at NUL.
            Assert.That(Scalar(setup, "SELECT md5sum(x'FF0080')"),
                Is.EqualTo(Convert.ToHexStringLower(MD5.HashData(new byte[] { 255 }))));
            Execute(setup, "CREATE TABLE t1(x PRIMARY KEY); INSERT INTO t1 VALUES(randomblob(100)); INSERT INTO t1 VALUES(randomblob(100)); INSERT INTO t1 SELECT md5sum(x) FROM t1");
        }
        int[] iterations = new int[11];
        run.Start(20000);
        run.Join(Enumerable.Range(0, 11).Select(index => run.Worker(() =>
        {
            using var db = run.Open();
            using var registration = RegisterDigest(db);
            do
            {
                if (index == 10)
                {
                    Thread.Sleep(500);
                    Execute(db, "PRAGMA wal_checkpoint");
                }
                else
                {
                    Execute(db, "BEGIN");
                    Assert.That(Scalar(db, "PRAGMA integrity_check"), Is.EqualTo("ok"));
                    const string digest = "SELECT md5sum(x) FROM t1 WHERE rowid != (SELECT max(rowid) FROM t1)";
                    var before = Scalar(db, digest);
                    Assert.That(Scalar(db, "SELECT x FROM t1 WHERE rowid = (SELECT max(rowid) FROM t1)"), Is.EqualTo(before));
                    Assert.That(Scalar(db, digest), Is.EqualTo(before));
                    Execute(db, "COMMIT; BEGIN; INSERT INTO t1 VALUES(randomblob(100)); INSERT INTO t1 VALUES(randomblob(100)); INSERT INTO t1 SELECT md5sum(x) FROM t1; COMMIT");
                }
                iterations[index]++;
            } while (!run.Stopped);
        })).ToArray());
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Number(check, "SELECT count(*) FROM t1"), Is.EqualTo(3L + 3L * iterations.Take(10).Sum()));
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "walthread1", iterations, writerThreads = 10, checkpointThreads = 1, durationMs = 20000, payloadBytes = 100 });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Walthread2RetainsBothWalWorkersAndFilePresenceChecks(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, "CREATE TABLE t1(x INTEGER PRIMARY KEY,y UNIQUE)");
        int[] iterations = new int[2];
        run.Start(20000);
        run.Join(Enumerable.Range(0, 2).Select(index => run.Worker(() =>
        {
            do
            {
                using var db = run.Open();
                Execute(db, "PRAGMA journal_mode=WAL; BEGIN; INSERT INTO t1 VALUES(NULL,randomblob(100))");
                Assert.That(File.Exists(run.Path + "-wal"), Is.True);
                Assert.That(File.Exists(run.Path + "-journal"), Is.False);
                Execute(db, "COMMIT");
                Assert.That(Scalar(db, "PRAGMA integrity_check"), Is.EqualTo("ok"));
                iterations[index]++;
            } while (!run.Stopped);
        })).ToArray());
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Number(check, "SELECT count(*) FROM t1"), Is.EqualTo(iterations.Sum()));
        run.Receipt(new { schedule = "walthread2", iterations, durationMs = 20000,
            boundary = "Retain both original WAL workers, per-transaction file checks and integrity. Exclude the two rollback DELETE mode-switch workers." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalDynamicTriggersRunsThreeWritersAndAllSixteenTriggers(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode, 1024);
        using (var setup = run.Open())
            for (int i = 1; i <= 9; i++) Execute(setup, $"CREATE TABLE t{i}(x,y)");
        int[] iterations = new int[4];
        run.Start(20000);
        Task Writer(int index) => run.Worker(() =>
        {
            using var db = run.Open();
            do
            {
                for (int i = 1; i <= 100; i++) Execute(db, $"INSERT INTO t1 VALUES({i % 100},{i % 100}+1)");
                for (int i = 1; i <= 100; i++) Execute(db, $"DELETE FROM t1 WHERE x={i % 100}");
                iterations[index]++;
            } while (!run.Stopped);
        });
        var tasks = new List<Task> { Writer(0), Writer(1) };
        Thread.Sleep(2000);
        tasks.Add(Writer(2));
        tasks.Add(run.Worker(() =>
        {
            using var db = run.Open();
            do
            {
                for (int i = 1; i < 9; i++) Execute(db, $"CREATE TRIGGER itr{i} BEFORE INSERT ON t{i} BEGIN INSERT INTO t{i + 1} VALUES(new.x,new.y); END");
                for (int i = 1; i < 9; i++) Execute(db, $"CREATE TRIGGER dtr{i} BEFORE DELETE ON t{i} BEGIN DELETE FROM t{i + 1} WHERE x=old.x; END");
                for (int i = 1; i < 9; i++) Execute(db, $"DROP TRIGGER itr{i}");
                for (int i = 1; i < 9; i++) Execute(db, $"DROP TRIGGER dtr{i}");
                iterations[3]++;
            } while (!run.Stopped);
        }));
        run.Join(tasks.ToArray());
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Number(check, "SELECT count(*) FROM t1"), Is.Zero);
        Assert.That(Number(check, "SELECT count(*) FROM sqlite_schema WHERE type='trigger'"), Is.Zero);
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "dynamic_triggers", iterations, durationMs = 20000, delayedStartMs = 2000, tables = 9,
            boundary = "Retain the three 100-insert/100-delete writers and concurrent 16-trigger creation/deletion. Native shared-cache toggles have no managed counterpart; all connections use independent WAL ownership." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalVacuumDriverRunsThreeWritersAndOneVacuumer(string engine, string mode)
    {
        using var run = new ThreadRun("test/tt3_vacuum.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, "CREATE TABLE t1(x PRIMARY KEY,y BLOB); CREATE INDEX i1 ON t1(y)");
        int[] iterations = new int[4];
        run.Start(10000);
        run.Join(Enumerable.Range(0, 4).Select(index => run.Worker(() =>
        {
            using var db = run.Open();
            do
            {
                if (index == 3) Execute(db, "VACUUM");
                else
                {
                    Execute(db, "WITH loop(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM loop WHERE i<100) INSERT INTO t1 SELECT randomblob(50),randomblob(2500) FROM loop");
                    Execute(db, $"DELETE FROM t1 WHERE rowid={iterations[index] + 1}");
                    Execute(db, "SELECT * FROM t1 ORDER BY x");
                }
                iterations[index]++;
            } while (!run.Stopped);
        })).ToArray());
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "vacuum1", iterations, durationMs = 10000, insertedRowsPerIteration = 100, keyBytes = 50, payloadBytes = 2500,
            boundary = "Retain all three writer workloads and concurrent VACUUM using independent WAL connections. Native shared-cache mutex/LOCKED behavior is outside the managed contract." });
    }

    private static IDisposable? RegisterDigest(DbConnection db)
    {
        if (db is ManagedConnection puma) return puma.Session.RegisterAggregate("md5sum", 1, () => new DigestAggregate());
        ((NativeConnection)db).CreateAggregate<byte[]?, IncrementalHash?, string>("md5sum", null,
            (hash, bytes) =>
            {
                hash ??= IncrementalHash.CreateHash(HashAlgorithmName.MD5);
                if (bytes is not null) AppendDigest(hash, bytes);
                return hash;
            }, hash =>
            {
                if (hash is null) return "b0e641c998cc3eae6fa2f8726d98cddd";
                using (hash) return Convert.ToHexStringLower(hash.GetHashAndReset());
            });
        return null;
    }
    private static void AppendDigest(IncrementalHash hash, ReadOnlySpan<byte> bytes)
    {
        int nul = bytes.IndexOf((byte)0);
        hash.AppendData(nul < 0 ? bytes : bytes[..nul]);
    }
    private sealed class DigestAggregate : AggregateFunction
    {
        private IncrementalHash? _hash;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {
            _hash ??= IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            if (arguments[0].Type != StorageClass.Null)
                AppendDigest(_hash, arguments[0].Cast(Affinity.Text, TextEncoding.Utf8).Bytes);
        }
        public override void Finish(FunctionContext context) => context.SetText(_hash is null
            ? "b0e641c998cc3eae6fa2f8726d98cddd" : Convert.ToHexStringLower(_hash.GetHashAndReset()));
        public override void Dispose() => _hash?.Dispose();
    }
}
