using System.Data;
using System.Data.Common;

namespace PumaDB.SqliteParityTests;

internal sealed partial class M19WalThreadTests
{
    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalCgtPagerWorkloadRetainsAllTenThousandRows(string engine, string mode)
    {
        using var run = new ThreadRun("test/threadtest3.c", engine, mode, 1024);
        using var db = run.Open();
        Execute(db, "PRAGMA cache_size=2000; CREATE TABLE t1(a INTEGER PRIMARY KEY,b BLOB)");
        foreach (string operation in new[] { "INSERT INTO t1 VALUES(@row,zeroblob(@size))", "UPDATE t1 SET b=zeroblob(@size) WHERE a=@row" })
        {
            using var command = db.CreateCommand(); command.CommandText = operation;
            var row = command.CreateParameter(); row.ParameterName = "@row"; row.DbType = DbType.Int64; command.Parameters.Add(row);
            var size = command.CreateParameter(); size.ParameterName = "@size"; size.DbType = DbType.Int64; command.Parameters.Add(size);
            Execute(db, "BEGIN");
            for (int i = 1; i <= 10000; i++)
            {
                row.Value = i; size.Value = 600 + (i + (operation.StartsWith("UPDATE", StringComparison.Ordinal) ? 100 : 0)) % 300;
                Assert.That(command.ExecuteNonQuery(), Is.EqualTo(1));
            }
            Execute(db, "COMMIT");
        }
        Execute(db, "BEGIN");
        using (var command = db.CreateCommand())
        {
            command.CommandText = "SELECT * FROM t1 WHERE a=@row";
            var row = command.CreateParameter(); row.ParameterName = "@row"; row.DbType = DbType.Int64; command.Parameters.Add(row);
            for (int i = 1; i <= 10000; i++)
            {
                row.Value = i;
                using var reader = command.ExecuteReader();
                Assert.That(reader.Read(), Is.True);
                Assert.That(reader.GetInt64(0), Is.EqualTo(i));
                Assert.That(((byte[])reader.GetValue(1)).Length, Is.EqualTo(600 + (i + 100) % 300));
                Assert.That(reader.Read(), Is.False);
            }
        }
        Execute(db, "COMMIT");
        Assert.That(Scalar(db, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "cgt_pager_1", inserts = 10000, updates = 10000, pointReads = 10000, cachePages = 2000 });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalSharedDriverConnectionChurnUsesFiveActualThreads(string engine, string mode)
    {
        using var run = new ThreadRun("test/tt3_shared.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, "CREATE TABLE t1(x)");
        int[] iterations = new int[5];
        run.Start(10000);
        run.Join(Enumerable.Range(0, 5).Select(index => run.Worker(() =>
        {
            do { using var db = run.Open(); Assert.That(Scalar(db, "SELECT * FROM t1"), Is.Null); iterations[index]++; } while (!run.Stopped);
        })).ToArray());
        Assert.That(iterations, Is.All.Positive);
        run.Receipt(new { schedule = "shared1", iterations, durationMs = 10000, boundary = "Retain all five open/read/close workloads using independent WAL connections. Native shared-cache implementation and mutex internals have no managed equivalent." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalLookasideDriverRetainsNestedReadsAndRollbackWriter(string engine, string mode)
    {
        using var run = new ThreadRun("test/tt3_lookaside1.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, """
            CREATE TABLE t1(x PRIMARY KEY) WITHOUT ROWID;
            WITH data(x,y) AS (
              SELECT 1,quote(randomblob(750)) UNION ALL SELECT x*2,y||y FROM data WHERE x<5
            ) INSERT INTO t1 SELECT y FROM data;
            CREATE TABLE t3(x PRIMARY KEY,i) WITHOUT ROWID; INSERT INTO t3 VALUES(1,1);
            CREATE TABLE t2(x,y,z); INSERT INTO t2 VALUES(randomblob(50),randomblob(50),randomblob(50));
            """);
        int[] iterations = new int[6];
        using var ready = new Barrier(6);
        run.Start(10000);
        run.Join(Enumerable.Range(0, 6).Select(index => run.Worker(() =>
        {
            using var db = run.Open(); Assert.That(ready.SignalAndWait(TimeSpan.FromSeconds(5)), Is.True);
            do
            {
                if (index == 5) Execute(db, "BEGIN; UPDATE t3 SET i=i+1 WHERE x=1; ROLLBACK");
                else
                {
                    using var command = db.CreateCommand(); command.CommandText = "SELECT 1 FROM t1";
                    using var reader = command.ExecuteReader();
                    int rows = 0;
                    while (reader.Read()) { Execute(db, "SELECT length(x||y||z) FROM t2"); rows++; }
                    Assert.That(rows, Is.EqualTo(4));
                }
                iterations[index]++;
            } while (!run.Stopped);
        })).ToArray());
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Number(check, "SELECT i FROM t3 WHERE x=1"), Is.EqualTo(1));
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "lookaside1", iterations, durationMs = 10000, boundary = "Preserve the five nested-reader workloads and one rollback writer. Managed memory ownership replaces native lookaside and shared-cache allocator internals." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalIndexDriverRetainsFiveConcurrentSchemaWriters(string engine, string mode)
    {
        using var run = new ThreadRun("test/tt3_index.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, """
            CREATE TABLE t11(a,b,c,d);
            WITH data(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM data WHERE x<100)
            INSERT INTO t11 SELECT x,x,x,x FROM data;
            """);
        int[] iterations = new int[5];
        run.Start(10000);
        run.Join(Enumerable.Range(0, 5).Select(index => run.Worker(() =>
        {
            do
            {
                using var db = run.Open();
                Execute(db, """
                    DROP INDEX IF EXISTS i1; DROP INDEX IF EXISTS i2;
                    DROP INDEX IF EXISTS i3; DROP INDEX IF EXISTS i4;
                    CREATE INDEX IF NOT EXISTS i1 ON t11(a); CREATE INDEX IF NOT EXISTS i2 ON t11(b);
                    CREATE INDEX IF NOT EXISTS i3 ON t11(c); CREATE INDEX IF NOT EXISTS i4 ON t11(d);
                    SELECT * FROM t11 ORDER BY a; SELECT * FROM t11 ORDER BY b;
                    SELECT * FROM t11 ORDER BY c; SELECT * FROM t11 ORDER BY d;
                    """);
                iterations[index]++;
            } while (!run.Stopped);
        })).ToArray());
        Assert.That(iterations, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Number(check, "SELECT count(*) FROM t11"), Is.EqualTo(100));
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "create_drop_index_1", iterations, durationMs = 10000, boundary = "Retain all five open/drop/create/ordered-read workloads under independent WAL connections; native shared-cache locking is excluded." });
    }
}
