extern alias Native;
using System.Data.Common;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Values;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19StorageThread")]
internal sealed class M19TclThreadTests
{
    [TestCase("thread3.test", 3), TestCase("thread004.test", 2), TestCase("thread005.test", 502)]
    [TestCase("thread001.test", 51), TestCase("thread002.test", 14)]
    [TestCase("thread003.test", 9)]
    [TestCase("sharedA.test", 8)]
    public void OriginalNativeThreadSourceCompletes(string source, int assertions)
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", source));
        var events = M19TclAdapterTests.Run(original, "native", sourceFileName: source,
            nativeProfile: "sqlite-default", timeoutSeconds: 180, retainSqlTrace: false);
        var cases = M19OriginalSchedule.Assertions(events);
        Assert.That(cases, Has.Count.EqualTo(assertions), "A native thread capability guard is not an execution pass");
        if (source == "thread3.test")
        {
            Assert.That(cases.Keys.Select(k => k.Item1), Does.Contain("thread3-1.0").And.Contain("thread3-1.1"));
            Assert.That(cases.Keys.Last().Item1, Does.Match(@"^thread3-1\.Total BUSY errors: \d+ \.2$"));
        }
        else if (source == "thread004.test")
            Assert.That(cases.Keys.Select(k => k.Item1), Is.EquivalentTo(new[] { "thread004-1.1", "thread004-1.2" }));
        else if (source == "thread005.test") Assert.That(cases.Keys.Select(k => k.Item1), Is.EquivalentTo(
            Enumerable.Range(1, 499).Select(i => $"thread005-1.{i}").Concat(new[] { "thread005-2.1", "thread005-2.2", "thread005-2.3" })));
        else if (source == "thread001.test") Assert.That(cases.Keys.Select(k => k.Item1), Is.EquivalentTo(
            Enumerable.Range(1, 3).SelectMany(n => Enumerable.Range(0, 4).Select(i => $"thread001.{n}.{i}")
                .Concat(Enumerable.Range(0, 10).Select(i => $"thread001.{n}.4.{i}"))
                .Concat(Enumerable.Range(5, 3).Select(i => $"thread001.{n}.{i}")))));
        else if (source == "thread002.test") Assert.That(cases.Keys.Select(k => k.Item1), Is.EquivalentTo(new[] { "thread002.1" }
            .Concat(Enumerable.Range(0, 10).Select(i => $"thread002.2.{i}"))
            .Concat(Enumerable.Range(0, 3).Select(i => $"thread002.3.{i}"))));
        else if (source == "sharedA.test") Assert.That(cases.Keys.Select(k => k.Item1), Is.EquivalentTo(
            new[] { "sharedA-0.1", "sharedA-1.1", "sharedA-1.2", "sharedA-1.3", "sharedA-2.1", "sharedA-2.2", "sharedA-2.3", "sharedA-2.4" }));
        else Assert.That(cases.Keys.Select(k => k.Item1), Is.EquivalentTo(
            Enumerable.Range(1, 6).Select(i => $"thread003.1.{i}").Concat(new[] { "thread003.2", "thread003.3", "thread003.4" })));
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void SharedARetainsCloseRollbackAndPreparedSchemaWriterLifetimes(string engine, string mode)
    {
        using var run = new Workload("sharedA.test", engine, mode, pageSize:1024);
        static void Batch(DbConnection db, string sql)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        using (var first = run.Open("close.db"))
        {
            var peer = run.Open("close.db");
            try
            {
                Batch(first, "CREATE TABLE t1(x); INSERT INTO t1 VALUES(randomblob(100));" +
                    string.Concat(Enumerable.Repeat("INSERT INTO t1 SELECT randomblob(100) FROM t1;", 6)) +
                    "CREATE INDEX i1 ON t1(x); BEGIN; DROP INDEX i1;");
                peer.Dispose();
                Batch(first, "INSERT INTO t1 SELECT randomblob(100) FROM t1; ROLLBACK");
                Assert.That(Query(first, "SELECT count(*) FROM t1 WHERE length(x)=100"), Is.EqualTo(new long[] { 64 }));
                run.Integrity(first, "close.db");
            }
            finally { peer.Dispose(); }
        }
        using (var peer = run.Open("rollback.db"))
        {
            using (var writer = run.Open("rollback.db"))
            {
                Batch(peer, "CREATE TABLE t1(x); INSERT INTO t1 VALUES(123)");
                Assert.That(Query(writer, "SELECT * FROM t1"), Is.EqualTo(new long[] { 123 }));
                Require(writer, "CREATE INDEX i1 ON t1(x)");
                Assert.That(Query(peer, "SELECT * FROM t1 ORDER BY x"), Is.EqualTo(new long[] { 123 }));
                Batch(writer, "BEGIN; DROP INDEX i1");
            }
            Assert.That(Query(peer, "SELECT * FROM t1 ORDER BY x"), Is.EqualTo(new long[] { 123 }));
            run.Integrity(peer, "rollback.db");
        }

        using var owner = run.Open();
        Batch(owner, run.Attach("test.db2", "two") + ";" +
            "CREATE TABLE t1(x); INSERT INTO t1 VALUES(1),(2),(3);" +
            "CREATE TABLE two.t2(x); INSERT INTO two.t2 SELECT * FROM t1");
        using var prepared = new ManualResetEventSlim();
        using var attempt = new ManualResetEventSlim();
        using var busy = new ManualResetEventSlim();
        using var rolledBack = new ManualResetEventSlim();
        int leader = Environment.CurrentManagedThreadId, worker = 0, blockedCode = -1, completedCode = -1;
        Task child = run.Worker(() =>
        {
            worker = Environment.CurrentManagedThreadId;
            using var peer = run.Open();
            SetTimeout(peer, 0);
            Assert.That(Query(peer, "SELECT * FROM t1"), Is.EqualTo(new long[] { 1, 2, 3 }));
            const string sql = "CREATE INDEX i1 ON t1(x)";
            Statement? managed = null;
            SQLitePCL.sqlite3_stmt? native = null;
            try
            {
                if (peer is ManagedConnection connection)
                {
                    var result = connection.Session.Prepare(sql);
                    Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
                    managed = result.Statement!;
                }
                else Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(((NativeConnection)peer).Handle, sql, out native), Is.Zero);
                prepared.Set();
                Assert.That(attempt.Wait(TimeSpan.FromSeconds(20)), Is.True);
                blockedCode = managed is not null ? (int)managed.Step() : SQLitePCL.raw.sqlite3_step(native!);
                Assert.That(blockedCode & 255, Is.EqualTo((int)ResultCode.Busy));
                int reset = managed is not null ? (int)managed.Reset() : SQLitePCL.raw.sqlite3_reset(native!);
                Assert.That(reset & 255, Is.EqualTo((int)ResultCode.Busy));
                busy.Set();
                Assert.That(rolledBack.Wait(TimeSpan.FromSeconds(20)), Is.True);
                completedCode = managed is not null ? (int)managed.Step() : SQLitePCL.raw.sqlite3_step(native!);
                Assert.That(completedCode, Is.EqualTo((int)ResultCode.Done));
            }
            finally { managed?.Dispose(); native?.Dispose(); }
            Assert.That(Query(peer, "SELECT * FROM t1 ORDER BY x"), Is.EqualTo(new long[] { 1, 2, 3 }));
        });
        try
        {
            Assert.That(prepared.Wait(TimeSpan.FromSeconds(20)), Is.True);
            Batch(owner, "BEGIN; CREATE INDEX i1 ON t1(x); INSERT INTO two.t2 VALUES('value!')");
            attempt.Set();
            Assert.That(busy.Wait(TimeSpan.FromSeconds(20)), Is.True);
            Require(owner, "ROLLBACK");
            rolledBack.Set();
            run.Join(child);
        }
        finally { attempt.Set(); rolledBack.Set(); run.Join(child); }
        Assert.That(worker, Is.Not.EqualTo(leader));
        Assert.That(Query(owner, "SELECT * FROM two.t2"), Is.EqualTo(new long[] { 1, 2, 3 }));
        Assert.That(Query(owner, "SELECT count(*) FROM sqlite_schema WHERE name='i1'"), Is.EqualTo(new long[] { 1 }));
        run.Integrity(owner);
        using (var attached = run.Open("test.db2")) run.Integrity(attached, "test.db2");
        run.Receipt(new { leader, worker, blockedCode, completedCode, originalPopulation=64,
            boundary = "Preserve all close/rollback fixtures, both attached B-trees, actual dedicated peer thread and statement prepared before the uncommitted schema change. Private WAL gives BUSY before rollback and DONE after rollback; no shared-schema mutex or legacy prepare SQLITE_SCHEMA ABI is claimed. The unchanged native original separately executes its rollback-journal xRead callback and legacy-schema result." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Thread3RetainsAll250ReturningWriterAndReaderPairs(string engine, string mode)
    {
        using var run = new Workload("thread3.test", engine, mode);
        using var setup = run.Open();
        Require(setup, "CREATE TABLE t1(a,b)");
        var observations = new List<object>();
        for (int attempt = 0; attempt < 250; attempt++)
        {
            using var ready = new Barrier(2);
            int[] threads = new int[2];
            int busy = 0, readCode = -1;
            long readCount = -1;
            Task writer = run.Worker(() =>
            {
                threads[0] = Environment.CurrentManagedThreadId;
                using var db = run.Open();
                SetTimeout(db, 100); // Preserve the original writer's 100 ms busy timeout.
                Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                int code;
                do
                {
                    run.CheckDeadline();
                    code = Sql(db, "INSERT INTO t1 VALUES(203,'message') RETURNING a", out long[] rows);
                    if (code == 0) Assert.That(rows, Is.EqualTo(new long[] { 203 }));
                    else
                    {
                        Assert.That(code & 255, Is.EqualTo(5), "Only genuine BUSY errors may be retried");
                        busy++;
                    }
                } while (code != 0);
            });
            Task reader = run.Worker(() =>
            {
                threads[1] = Environment.CurrentManagedThreadId;
                using var db = run.Open();
                Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                readCode = Sql(db, "SELECT count(*) FROM t1", out long[] rows);
                Assert.That(readCode & 255, Is.AnyOf(0, 5));
                if (readCode == 0)
                {
                    Assert.That(rows, Has.Length.EqualTo(1));
                    readCount = rows[0];
                    Assert.That(readCount, Is.InRange((long)attempt, attempt + 1L));
                }
            });
            run.Join(writer, reader);
            Assert.That(threads.Distinct().Count(), Is.EqualTo(2));
            observations.Add(new { attempt, threads, busy, readCode, readCount });
        }
        Assert.That(Query(setup, "SELECT count(*) FROM t1"), Is.EqualTo(new long[] { 250 }));
        Assert.That(Query(setup, "SELECT count(*) FROM t1 WHERE a=203 AND b='message'"), Is.EqualTo(new long[] { 250 }));
        run.Integrity(setup);
        run.Receipt(new { pairs = 250, writerTimeoutMs = 100, observations,
            boundary = "Original DELETE selector becomes WAL; all 250 distinct two-thread lifetimes, RETURNING values and final rows remain. Busy retries are observed, not assigned a golden count." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Thread004RetainsTwentySecondsOfChurnAndColumnMetadata(string engine, string mode)
    {
        using var run = new Workload("thread004.test", engine, mode);
        // Close the setup owner, preserving the original race with no long-lived
        // setup connection keeping the native schema cache alive.
        using (var setup = run.Open()) Require(setup, "CREATE TABLE t1(a,b,c)");
        using var ready = new Barrier(2);
        long opens = 0, metadataCalls = 0;
        int[] threads = new int[2];
        Task churn = run.Worker(() =>
        {
            threads[0] = Environment.CurrentManagedThreadId;
            Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
            var clock = Stopwatch.StartNew();
            do
            {
                using (run.Open()) { }
                opens++;
                run.CheckDeadline();
            } while (clock.ElapsedMilliseconds < 20_000);
        });
        Task metadata = run.Worker(() =>
        {
            threads[1] = Environment.CurrentManagedThreadId;
            using var db = run.Open();
            Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
            var clock = Stopwatch.StartNew();
            do
            {
                CheckMetadata(db);
                metadataCalls++;
                run.CheckDeadline();
            } while (clock.ElapsedMilliseconds < 20_000);
        });
        run.Join(churn, metadata);
        Assert.That(opens, Is.Positive);
        Assert.That(metadataCalls, Is.Positive);
        Assert.That(threads.Distinct().Count(), Is.EqualTo(2));
        using var check = run.Open();
        run.Integrity(check);
        run.Receipt(new { durationMs = 20_000, opens, metadataCalls, threads, errors = 0,
            boundary = "Private WAL connections retain the complete concurrent workload and metadata values. The unchanged native original separately checks shared-cache schema invalidation; managed private caches do not claim that mechanism." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Thread005Retains498OpenRacesAndAttachedTransactionVisibility(string engine, string mode)
    {
        // Keep all 498 pairs and the original 200 ms open retry cadence. Eager
        // WAL opens on the VM can spend most of two minutes in those retries;
        // this outer watchdog does not change any SQL busy timeout or workload.
        using var run = new Workload("thread005.test", engine, mode, seconds: 300);
        using (var setup = run.Open()) Require(setup, "CREATE TABLE t1(a,b)");
        int pairs = 0;
        for (int i = 2; i < 500; i++)
        {
            using var ready = new Barrier(2);
            DbConnection?[] connections = new DbConnection?[2];
            int[] threads = new int[2];
            try
            {
                run.Join(Enumerable.Range(0, 2).Select(index => run.Worker(() =>
                {
                    threads[index] = Environment.CurrentManagedThreadId;
                    Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                    connections[index] = run.Open();
                })).ToArray());
                Assert.That(threads.Distinct().Count(), Is.EqualTo(2));
                // Ownership transfers only after both opening threads finish.
                // Private WAL readers see committed rows while the first owner
                // writes; the unchanged native shared-cache source expects LOCKED.
                Require(connections[0]!, "BEGIN");
                Require(connections[0]!, "INSERT INTO t1 VALUES(1,2)");
                Assert.That(Query(connections[1]!, "SELECT * FROM t1"), Is.Empty);
                pairs++;
            }
            finally { foreach (var db in connections) db?.Dispose(); }
            run.CheckDeadline();
        }
        using (var setup = run.Open("attached-main.db"))
        {
            Require(setup, run.Attach("aux.db", "aux"));
            Require(setup, "PRAGMA aux.journal_mode=WAL");
            Require(setup, $"PRAGMA aux.synchronous={mode}");
            Require(setup, "CREATE TABLE aux.t1(a INTEGER PRIMARY KEY,b UNIQUE)");
            Require(setup, "INSERT INTO t1 VALUES(1,1)");
            Require(setup, "INSERT INTO t1 VALUES(2,2)");
        }
        using var start = new Barrier(2);
        int[] transactions = new int[2], busy = new int[2];
        run.Join(Enumerable.Range(0, 2).Select(index => run.Worker(() =>
        {
            using var db = run.Open("attached-main.db");
            Require(db, run.Attach("aux.db", "aux"));
            Require(db, $"PRAGMA aux.synchronous={mode}");
            Assert.That(start.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
            var clock = Stopwatch.StartNew();
            do
            {
                Require(db, "BEGIN");
                int code = 0;
                if (index == 1)
                {
                    code = Sql(db, "DELETE FROM t1 WHERE a=(SELECT max(a) FROM t1)", out _);
                    if (code == 0) code = Sql(db, "INSERT INTO t1 VALUES(NULL,NULL)", out _);
                    if (code == 0) code = Sql(db, "UPDATE t1 SET b=a WHERE a=(SELECT max(a) FROM t1)", out _);
                }
                if (code == 0)
                {
                    Assert.That(Query(db, "SELECT count(*) FROM t1 WHERE b IS NULL"), Is.EqualTo(new long[] { 0 }));
                    Require(db, "COMMIT");
                    transactions[index]++;
                }
                else
                {
                    Assert.That(code & 255, Is.EqualTo(5));
                    Require(db, "ROLLBACK");
                    busy[index]++;
                }
                run.CheckDeadline();
            } while (clock.ElapsedMilliseconds < 5000); // The source uses 5 s despite its 20 s comment.
        })).ToArray());
        Assert.That(pairs, Is.EqualTo(498));
        Assert.That(transactions, Is.All.Positive);
        using var check = run.Open("attached-main.db");
        Require(check, run.Attach("aux.db", "aux"));
        Assert.That(Query(check, "SELECT count(*) FROM t1 WHERE b IS NULL"), Is.EqualTo(new long[] { 0 }));
        Assert.That(Query(check, "SELECT count(*) FROM t1"), Is.EqualTo(new long[] { 2 }));
        using (var command = check.CreateCommand())
        {
            command.CommandText = "PRAGMA aux.integrity_check";
            Assert.That(command.ExecuteScalar(), Is.EqualTo("ok"));
        }
        using (var aux = run.Open("aux.db")) run.Integrity(aux, "aux.db");
        run.Receipt(new { pairs, durationMs = 5000, transactions, busy,
            boundary = "All 498 simultaneous opens and cross-thread owner transfers remain. Private WAL snapshot isolation replaces native shared-cache LOCKED. Retain the complete two-worker attached delete/insert/update/read workload and its actual five-second duration. No shared-cache implementation is claimed." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Thread001RetainsAllThreeTenThreadDigestWorkloads(string engine, string mode)
    {
        using var run = new Workload("thread001.test", engine, mode);
        var observations = new List<object>();
        for (int profile = 1; profile <= 3; profile++)
        {
            using var setup = run.Open();
            using var registration = RegisterDigest(setup);
            Require(setup, "DROP TABLE IF EXISTS ab");
            Require(setup, "CREATE TABLE ab(a INTEGER PRIMARY KEY,b)");
            Require(setup, "CREATE INDEX ab_i ON ab(b)");
            Require(setup, "INSERT INTO ab SELECT NULL,md5sum(a,b) FROM ab");
            Assert.That(Query(setup, "SELECT count(*) FROM ab"), Is.EqualTo(new long[] { 1 }));
            CheckDigest(setup);
            using var ready = new Barrier(10);
            int[] checks = new int[10], inserts = new int[10], threads = new int[10];
            run.Join(Enumerable.Range(0, 10).Select(index => run.Worker(() =>
            {
                threads[index] = Environment.CurrentManagedThreadId;
                DbConnection db = profile == 1 ? setup : run.Open();
                IDisposable? aggregate = profile == 1 ? null : RegisterDigest(db);
                try
                {
                    Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                    for (int i = 0; i < 100; i++)
                    {
                        CheckDigest(db);
                        checks[index]++;
                        Retry(db, "INSERT INTO ab SELECT NULL,md5sum(a,b) FROM ab", run);
                        inserts[index]++;
                    }
                }
                finally
                {
                    aggregate?.Dispose();
                    if (profile != 1) db.Dispose();
                }
            })).ToArray());
            Assert.That(threads.Distinct().Count(), Is.EqualTo(10));
            Assert.That(checks, Is.All.EqualTo(100));
            Assert.That(inserts, Is.All.EqualTo(100));
            Assert.That(Query(setup, "SELECT count(*) FROM ab"), Is.EqualTo(new long[] { 1001 }));
            CheckDigest(setup);
            run.Integrity(setup);
            observations.Add(new { profile, checks, inserts, threads, sharedConnection = profile == 1 });
        }
        run.Receipt(new { observations, invariantChecks = 3000, committedRowsPerProfile = 1001,
            boundary = "Keep all three original ten-thread, hundred-iteration workloads, including the shared serialized connection. The third managed/native WAL profile uses private caches; the unchanged native source independently retains its global shared-cache selector." });

        void CheckDigest(DbConnection db)
        {
            long[] rows = Retry(db, "SELECT (SELECT md5sum(a,b) FROM ab WHERE +a<(SELECT max(a) FROM ab))=(SELECT b FROM ab WHERE a=(SELECT max(a) FROM ab))", run);
            Assert.That(rows, Is.EqualTo(new long[] { 1 }));
        }
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Thread002RetainsTenWorkersSixAttachmentOrdersAndEveryMutation(string engine, string mode)
    {
        using var run = new Workload("thread002.test", engine, mode);
        for (int i = 0; i < 3; i++)
        {
            using var setup = run.Open($"test{i}.db");
            Require(setup, "CREATE TABLE t1(k,v)");
            Require(setup, "CREATE INDEX t1_i ON t1(v)");
            Require(setup, "INSERT INTO t1(v) VALUES(1.0)");
        }
        int[][] orders = [[0,1,2], [0,2,1], [1,0,2], [1,2,0], [2,0,1], [2,1,0]];
        using var ready = new Barrier(10);
        int[] completed = new int[10], threads = new int[10];
        run.Join(Enumerable.Range(0, 10).Select(index => run.Worker(() =>
        {
            threads[index] = Environment.CurrentManagedThreadId;
            using var db = run.Open();
            for (int i = 0; i < 3; i++)
            {
                Retry(db, run.Attach($"test{orders[index % 6][i]}.db", $"aux{i+1}"), run);
                Require(db, $"PRAGMA aux{i+1}.synchronous={mode}");
            }
            Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
            for (int i = 0; i < 100; i++)
            {
                for (int table = 1; table <= 3; table++)
                {
                    Retry(db, $"SELECT * FROM aux{table}.t1", run);
                    Retry(db, $"INSERT INTO aux{table}.t1(v) SELECT sum(v) FROM aux{table % 3 + 1}.t1", run);
                }
                Retry(db, "CREATE TABLE IF NOT EXISTS aux1.t2(a,b)", run);
                Retry(db, "DROP TABLE IF EXISTS aux1.t2", run);
                completed[index]++;
            }
        })).ToArray());
        Assert.That(threads.Distinct().Count(), Is.EqualTo(10));
        Assert.That(completed, Is.All.EqualTo(100));
        for (int i = 0; i < 3; i++)
        {
            using var check = run.Open($"test{i}.db");
            Assert.That(Query(check, "SELECT count(*) FROM t1"), Is.EqualTo(new long[] { 1001 }));
            run.Integrity(check, $"test{i}.db");
        }
        run.Receipt(new { threads, orders, completed, rowsPerDatabase = 1001,
            boundary = "All ten workers, six attachment orders, hundred-iteration reads, three INSERT SELECT mutations and paired DDL remain. Private WAL BUSY/schema retries replace shared-cache table locks; the unchanged native source separately retains the shared-cache deadlock regression." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void Thread003RetainsBoth5000RowImagesAndAllThirtySecondPhases(string engine, string mode)
    {
        using var run = new Workload("thread003.test", engine, mode, 1024, 300);
        string[] files = ["test.db", "test2.db"];
        foreach (string file in files)
        {
            using var setup = run.Open(file);
            Require(setup, "BEGIN");
            Require(setup, "CREATE TABLE t1(a,b,c)");
            for (int i = 0; i < 5000; i++) Require(setup, $"INSERT INTO t1 VALUES({i},randomblob(200),randomblob(200))");
            Require(setup, "CREATE INDEX i1 ON t1(a,b)");
            Require(setup, "COMMIT");
            Require(setup, "PRAGMA wal_checkpoint(TRUNCATE)");
            Assert.That(new FileInfo(run.FilePath(file)).Length / 1024, Is.GreaterThan(2000));
        }
        var observations = new List<object>();
        for (int phase = 2; phase <= 3; phase++)
        {
            using var ready = new Barrier(2);
            long[] reads = new long[2], updates = new long[2];
            int[] threads = new int[2];
            run.Join(Enumerable.Range(0, 2).Select(index => run.Worker(() =>
            {
                threads[index] = Environment.CurrentManagedThreadId;
                using var db = run.Open(files[index]);
                Require(db, "PRAGMA cache_size=15");
                Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                var random = new Random(190030 + phase * 2 + index);
                var clock = Stopwatch.StartNew();
                do
                {
                    int query = random.Next(5000);
                    Assert.That(Query(db, $"SELECT * FROM t1 WHERE a={query}"), Is.EqualTo(new long[] { query }));
                    reads[index]++;
                    if (phase == 3)
                    {
                        // Preserve the original contradictory predicate. It
                        // visits an UPDATE plan but cannot modify any row.
                        Require(db, $"UPDATE t1 SET b=randomblob(200) WHERE a<{query} AND a>{query}+20");
                        updates[index]++;
                    }
                    run.CheckDeadline();
                } while (clock.ElapsedMilliseconds < 30_000);
            })).ToArray());
            Assert.That(reads, Is.All.Positive);
            Assert.That(threads.Distinct().Count(), Is.EqualTo(2));
            if (phase == 3) Assert.That(updates, Is.EqualTo(reads));
            observations.Add(new { phase, reads, updates, threads, durationMs = 30000 });
        }
        using (var db = run.Open())
        using (var ready = new Barrier(2))
        {
            Require(db, "PRAGMA cache_size=15");
            long reads = 0, releases = 0;
            int[] threads = new int[2];
            run.Join(run.Worker(() =>
            {
                threads[0] = Environment.CurrentManagedThreadId;
                Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                var random = new Random(190034);
                var clock = Stopwatch.StartNew();
                do
                {
                    int query = random.Next(5000);
                    Assert.That(Query(db, $"SELECT * FROM t1 WHERE a={query}"), Is.EqualTo(new long[] { query }));
                    reads++;
                    run.CheckDeadline();
                } while (clock.ElapsedMilliseconds < 30_000);
            }), run.Worker(() =>
            {
                threads[1] = Environment.CurrentManagedThreadId;
                Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(10)), Is.True);
                var clock = Stopwatch.StartNew();
                do
                {
                    if (db is ManagedConnection managed) managed.Session.ReleaseMemory();
                    else ReleaseNativeMemory((NativeConnection)db);
                    releases++;
                    run.CheckDeadline();
                } while (clock.ElapsedMilliseconds < 30_000);
            }));
            Assert.That(reads, Is.Positive);
            Assert.That(releases, Is.Positive);
            Assert.That(threads.Distinct().Count(), Is.EqualTo(2));
            observations.Add(new { phase = 4, reads, releases, threads, durationMs = 30000 });
        }
        foreach (string file in files)
        {
            using var check = run.Open(file);
            Assert.That(Query(check, "SELECT count(*) FROM t1 WHERE length(b)=200 AND length(c)=200"), Is.EqualTo(new long[] { 5000 }));
            run.Integrity(check, file);
        }
        run.Receipt(new { observations, rowsPerImage = 5000, payloadBytes = 200, cachePages = 15, pageSize = 1024,
            boundary = "Full original populations and three 30-second phases. The original phase-3 predicate changes no rows and remains unchanged. Native global allocator reclamation is outside the managed API; retain the full reader phase and exercise real per-connection ReleaseMemory concurrently in the retained profiles. The unchanged original separately executes its global release-memory branch." });
    }

    private static unsafe void ReleaseNativeMemory(NativeConnection db)
    {
        var release = (delegate* unmanaged[Cdecl]<nint, int>)NativeLibrary.GetExport(
            Workload.NativeLibraryHandle, "sqlite3_db_release_memory");
        Assert.That(release(db.Handle!.DangerousGetHandle()), Is.Zero);
    }

    private static long[] Retry(DbConnection db, string sql, Workload run)
    {
        while (true)
        {
            run.CheckDeadline();
            int code = Sql(db, sql, out long[] rows);
            if (code == 0) return rows;
            Assert.That(code & 255, Is.AnyOf(5, 17), sql);
            if ((code & 255) == 5) Thread.Sleep(200); // Original thread_common.tcl retry cadence.
        }
    }

    private static IDisposable? RegisterDigest(DbConnection db)
    {
        if (db is ManagedConnection managed) return managed.Session.RegisterAggregate("md5sum", 2, () => new Digest());
        ((NativeConnection)db).CreateAggregate<long, string?, IncrementalHash?, string>("md5sum", null,
            (hash, a, b) =>
            {
                hash ??= IncrementalHash.CreateHash(HashAlgorithmName.MD5);
                hash.AppendData(System.Text.Encoding.UTF8.GetBytes(a.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                if (b is not null) hash.AppendData(System.Text.Encoding.UTF8.GetBytes(b));
                return hash;
            }, hash =>
            {
                if (hash is null) return "b0e641c998cc3eae6fa2f8726d98cddd";
                using (hash) return Convert.ToHexStringLower(hash.GetHashAndReset());
            });
        return null;
    }

    private sealed class Digest : AggregateFunction
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        private bool _stepped;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {
            _stepped = true;
            foreach (var argument in arguments)
            {
                if (argument.Type == StorageClass.Null) continue;
                ReadOnlySpan<byte> bytes = argument.Cast(Affinity.Text, TextEncoding.Utf8).Bytes;
                int nul = bytes.IndexOf((byte)0);
                _hash.AppendData(nul < 0 ? bytes : bytes[..nul]);
            }
        }
        public override void Finish(FunctionContext context) => context.SetText(_stepped
            ? Convert.ToHexStringLower(_hash.GetHashAndReset()) : "b0e641c998cc3eae6fa2f8726d98cddd");
        public override void Dispose() => _hash.Dispose();
    }

    private static unsafe void CheckMetadata(DbConnection db)
    {
        if (db is ManagedConnection managed)
        {
            Assert.That(managed.Session.GetTableColumnMetadata("t1", "a", "main"),
                Is.EqualTo(new TableColumnMetadata("", "BINARY", false, false, false)));
            return;
        }
        var call = (delegate* unmanaged[Cdecl]<nint, byte*, byte*, byte*, nint*, nint*, int*, int*, int*, int>)
            NativeLibrary.GetExport(Workload.NativeLibraryHandle, "sqlite3_table_column_metadata");
        nint type, collation;
        int notNull, primaryKey, autoIncrement;
        fixed (byte* schema = "main\0"u8, table = "t1\0"u8, column = "a\0"u8)
            Assert.That(call(((NativeConnection)db).Handle!.DangerousGetHandle(), schema, table, column,
                &type, &collation, &notNull, &primaryKey, &autoIncrement), Is.Zero);
        Assert.That(Marshal.PtrToStringUTF8(type) ?? "", Is.Empty);
        Assert.That(Marshal.PtrToStringUTF8(collation), Is.EqualTo("BINARY"));
        Assert.That(notNull | primaryKey | autoIncrement, Is.Zero);
    }

    private static void SetTimeout(DbConnection db, int milliseconds)
    {
        if (db is ManagedConnection managed) managed.Session.SetBusyTimeout(milliseconds);
        else Assert.That(SQLitePCL.raw.sqlite3_busy_timeout(((NativeConnection)db).Handle, milliseconds), Is.Zero);
    }

    private static long[] Query(DbConnection db, string sql)
    {
        Assert.That(Sql(db, sql, out long[] values), Is.Zero, sql);
        return values;
    }

    private static void Require(DbConnection db, string sql) => Assert.That(Sql(db, sql, out _), Is.Zero, sql);

    private static int Sql(DbConnection db, string sql, out long[] values)
    {
        var rows = new List<long>();
        int code;
        if (db is ManagedConnection managed)
            code = (int)managed.Session.TryExecute(sql, (row, _) => { rows.Add(row[0].ToInteger()); return true; });
        else
        {
            // Use the C API directly so the ADO command timeout cannot replace
            // the original 100 ms sqlite3_busy_timeout on every statement.
            code = SQLitePCL.raw.sqlite3_prepare_v2(((NativeConnection)db).Handle, sql, out var statement);
            using (statement)
            {
                if (code == 0)
                {
                    while ((code = SQLitePCL.raw.sqlite3_step(statement)) == 100)
                        rows.Add(SQLitePCL.raw.sqlite3_column_int64(statement, 0));
                    if (code == 101) code = 0;
                }
            }
        }
        values = rows.ToArray();
        return code;
    }

    private sealed class Workload : IDisposable
    {
        private readonly string _source, _engine, _mode, _folder, _path;
        private readonly CancellationTokenSource _deadline;
        private readonly int _pageSize;
        private int _openBusy;
        internal static readonly nint NativeLibraryHandle = NativeLibrary.Load(Path.Combine(Oracle.Root, "artifacts/native/enabled",
            OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib"));

        internal Workload(string source, string engine, string mode, int pageSize = 4096, int seconds = 120)
        {
            _source = source; _engine = engine; _mode = mode;
            _pageSize = pageSize;
            _deadline = new(TimeSpan.FromSeconds(seconds));
            _folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/tcl-threads", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            _path = Path.Combine(_folder, "test.db");
            using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
                "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
            Assert.That(Hash(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", source)), Is.EqualTo(selection.RootElement
                .GetProperty("files").EnumerateArray().Single(r => r.GetProperty("path").GetString() == "test/" + source)
                .GetProperty("sourceSha256").GetString()));
        }

        internal string FilePath(string file) => Path.Combine(_folder, file);
        internal string Attach(string file, string schema) => $"ATTACH '{FilePath(file).Replace("'", "''")}' AS {schema}";

        internal DbConnection Open(string? file = null)
        {
            string path = file is null ? _path : Path.Combine(_folder, file);
            while (true)
            {
                CheckDeadline();
                DbConnection db = _engine == "native" ? new NativeConnection($"Data Source={path};Pooling=False") :
                    new ManagedConnection($"Data Source={path}") { Options = new() { Storage = new() { PageSize = _pageSize } } };
                try
                {
                    // Native Open defers file admission until the first SQL;
                    // the managed API acquires its WAL reader during Open.
                    // Retain all simultaneous attempts and retry only BUSY,
                    // with the original thread_common.tcl 200 ms cadence.
                    db.Open();
                    SetTimeout(db, 2000);
                    Retry(db, $"PRAGMA page_size={_pageSize}", this);
                    Retry(db, "PRAGMA journal_mode=WAL", this);
                    Retry(db, $"PRAGMA synchronous={_mode}", this);
                    return db;
                }
                catch (ManagedException error) when (error.SqliteErrorCode == 5)
                {
                    db.Dispose();
                    Interlocked.Increment(ref _openBusy);
                    Thread.Sleep(200);
                }
                catch { db.Dispose(); throw; }
            }
        }

        internal Task Worker(Action action) => Task.Factory.StartNew(() =>
        {
            Assert.That(Thread.CurrentThread.IsThreadPoolThread, Is.False);
            try { action(); }
            catch { _deadline.Cancel(); throw; }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        internal void CheckDeadline() => _deadline.Token.ThrowIfCancellationRequested();
        internal void Join(params Task[] tasks) => Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(125)).GetAwaiter().GetResult();

        internal void Integrity(DbConnection db, string? file = null)
        {
            using (var command = db.CreateCommand())
            {
                command.CommandText = "PRAGMA integrity_check";
                Assert.That(command.ExecuteScalar(), Is.EqualTo("ok"));
            }
            Require(db, "PRAGMA wal_checkpoint(TRUNCATE)");
            // A fresh independent SQLite connection checks the persisted image.
            using var native = new NativeConnection($"Data Source={(file is null ? _path : FilePath(file))};Pooling=False");
            native.Open();
            using var check = native.CreateCommand();
            check.CommandText = "PRAGMA integrity_check";
            Assert.That(check.ExecuteScalar(), Is.EqualTo("ok"));
        }

        internal void Receipt(object results) => File.WriteAllText(Path.Combine(_folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source = "test/" + _source, sourceSha256 = Hash(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", _source)),
            ownerSha256 = Hash(Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Cases/M19TclThreadTests.cs")),
            engineSha256 = Hash(_engine == "puma" ? typeof(Database).Assembly.Location : Path.Combine(Oracle.Root,
                "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib")),
            engine = _engine, mode = _mode, openBusyRetries = _openBusy, results
        }, new JsonSerializerOptions { WriteIndented = true }));

        private static string Hash(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
        public void Dispose() { _deadline.Cancel(); _deadline.Dispose(); }
    }
}
