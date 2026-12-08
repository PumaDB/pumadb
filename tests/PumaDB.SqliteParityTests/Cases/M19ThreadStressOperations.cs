extern alias Native;
using System.Data.Common;
using PumaDB.SqliteParity;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;

namespace PumaDB.SqliteParityTests;

internal sealed partial class M19WalThreadTests
{
    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalStress1RunsAllTenSchemaAndDmlWorkers(string engine, string mode)
    {
        using var run = new ThreadRun("test/tt3_stress.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, "CREATE TABLE t1(a PRIMARY KEY,b)");
        int[] attempts = new int[10], missingTable = new int[10];
        run.Start(10000);
        run.Join(Enumerable.Range(0, 10).Select(index => run.Worker(() =>
        {
            DbConnection? db = null;
            try
            {
                if (index is not (2 or 3 or 9)) db = run.Open();
                do
                {
                    if (index is 2 or 3 or 9) db = run.Open();
                    try
                    {
                        if (index < 2)
                            Execute(db!, "CREATE TABLE IF NOT EXISTS t1(a PRIMARY KEY,b); DROP TABLE IF EXISTS t1");
                        else if (index < 4) Execute(db!, "SELECT * FROM sqlite_schema");
                        else if (index < 6) Execute(db!, "SELECT * FROM t1 ORDER BY a");
                        else if (index < 8)
                            // The original CTE is intentionally unused: each
                            // iteration inserts one row, not 200 generated rows.
                            Execute(db!, "WITH loop(i) AS (SELECT 1 UNION ALL SELECT i+1 FROM loop LIMIT 200) INSERT INTO t1 VALUES(randomblob(60),randomblob(60))");
                        else Execute(db!, $"DELETE FROM t1 WHERE (rowid % 4)=={attempts[index] % 4}");
                    }
                    catch (DbException error) when (index >= 4 && IsMissingStressTable(error))
                    {
                        // sqlite3_exec workers explicitly clear ERROR; the C
                        // cached DELETE workers report a warning for the same
                        // concurrently dropped table. Preserve and count it.
                        missingTable[index]++;
                    }
                    finally
                    {
                        if (index is 2 or 3 or 9) { db!.Dispose(); db = null; }
                    }
                    attempts[index]++;
                } while (!run.Stopped);
            }
            finally { db?.Dispose(); }
        })).ToArray());
        Assert.That(attempts, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        run.Receipt(new { schedule = "stress1", attempts, missingTable, durationMs = 10000,
            boundary = "All ten original worker roles and SQL populations under independent WAL ownership; retain missing-table results from concurrent DROP and record their counts. Shared-cache mutex/LOCKED internals have no managed counterpart." });
    }

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void OriginalStress2RunsAllRetainedRolesForSixtySeconds(string engine, string mode)
    {
        using var run = new ThreadRun("test/tt3_stress.c", engine, mode);
        using (var setup = run.Open()) Execute(setup, "CREATE TABLE t0(x PRIMARY KEY,y,z); CREATE INDEX i0 ON t0(y)");
        int[] attempts = new int[14];
        run.Start(60000);
        run.Join(Enumerable.Range(0, 14).Select(index => run.Worker(() =>
        {
            do
            {
                using var db = run.Open();
                // Original wrappers reopen after five operations. The two
                // connection-churn workers reopen after each catalog scan.
                int batch = index < 12 ? 5 : 1;
                for (int j = 0; j < batch; j++)
                {
                    int i = attempts[index];
                    string sql = index switch
                    {
                        0 => $"CREATE TABLE IF NOT EXISTS t{i % 4 + 1}(x PRIMARY KEY,y,z)",
                        1 => $"DROP TABLE IF EXISTS t{i % 4 + 1}",
                        2 => "SELECT * FROM t0 WHERE z='small'",
                        3 => "SELECT * FROM t0 WHERE z='big'",
                        4 => "INSERT INTO t0 VALUES(hex(random()),hex(randomblob(200)),'small')",
                        5 => "INSERT INTO t0 VALUES(hex(random()),hex(randomblob(57)),'big')",
                        6 => $"UPDATE t0 SET y=hex(randomblob(200)) WHERE x LIKE hex({i} % 5) AND z='small'",
                        7 => $"UPDATE t0 SET y=hex(randomblob(57)) WHERE x LIKE hex({i} % 5) AND z='big'",
                        8 => $"DELETE FROM t0 WHERE x LIKE hex({i} % 5) AND z='small'",
                        9 => $"DELETE FROM t0 WHERE x LIKE hex({i} % 5) AND z='big'",
                        10 => "VACUUM",
                        11 => "PRAGMA integrity_check",
                        _ => "SELECT * FROM sqlite_schema"
                    };
                    if (index == 11) Assert.That(Scalar(db, sql), Is.EqualTo("ok"));
                    else Execute(db, sql);
                    attempts[index]++;
                }
            } while (!run.Stopped);
        })).ToArray());
        Assert.That(attempts, Is.All.Positive);
        using var check = run.Open();
        Assert.That(Scalar(check, "PRAGMA integrity_check"), Is.EqualTo("ok"));
        Assert.That(Number(check, "SELECT count(*) FROM t0 WHERE (z='small' AND length(y)!=400) OR (z='big' AND length(y)!=114)"), Is.Zero);
        run.Receipt(new { schedule = "stress2", attempts, durationMs = 60000, operationBatch = 5,
            boundary = "Retain all twelve SQL roles and both connection-churn workers. Exclude only workload17's DELETE/WAL transitions and native shared-cache internals. Keep the original 200/57-byte payloads, predicates and full 60-second duration." });
    }

    private static bool IsMissingStressTable(DbException error)
    {
        int code = error is ManagedException managed ? managed.SqliteErrorCode : ((NativeException)error).SqliteErrorCode;
        // Native ADO may surface SCHEMA from an automatic reprepare after
        // DROP; its diagnostic still identifies exactly the missing table.
        return code is 1 or 17 && error.Message.Contains("no such table: t1", StringComparison.Ordinal);
    }
}
