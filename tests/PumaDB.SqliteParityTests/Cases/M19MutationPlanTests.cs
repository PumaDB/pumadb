extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19MutationPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray()
                     .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19MutationPlanTests.cs", StringComparison.Ordinal)))
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!, item.GetProperty("sql").GetString()!,
                source.GetProperty("setupSql").GetString()!, Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalMutationProgramsRetainTheirWorkAndSideEffects(string id, string sql, string setup, Durability durability)
    {
        Oracle.Load();
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-mutation-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var db = Database.Open(Path.Combine(directory, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(directory, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            Both(setup);
            var program = Query(native, "EXPLAIN " + sql);
            if (id == "insert-5.3")
            {
                Assert.That(program.Any(r => r[1].ToValue() as string == "OpenEphemeral"), Is.True, "Original native temporary-copy golden");
                Both("SAVEPOINT s");
                Run(sql, 2);
                Check("SELECT rowid,x FROM t4 ORDER BY rowid");
                Assert.That(db.Query("SELECT x FROM t4 ORDER BY rowid").Select(r => r[0].Integer), Is.EqualTo(new long[] { 1, 2, 3, 4 }));
                Both("ROLLBACK TO s;RELEASE s");

                // Observe the complete input phase before the first write.
                // This companion makes buffering observable without changing
                // the original SQL or pretending to have native opcodes.
                int managedWrites = 0, nativeWrites = 0;
                var managedReads = new List<long>(); var nativeReads = new List<long>();
                db.SetUpdateHook(e => { if (e.Table == "t4") managedWrites++; });
                SQLitePCL.raw.sqlite3_update_hook(native.Handle!, (_, _, _, table, _) =>
                { if (table.utf8_to_string() == "t4") nativeWrites++; }, null);
                using var callback = db.RegisterScalar("observe", 1, (context, args) =>
                { managedReads.Add(managedWrites); context.SetResult(args[0]); });
                native.CreateFunction("observe", (long x) => { nativeReads.Add(nativeWrites); return x; });
                Both("SAVEPOINT s");
                Run("INSERT INTO t4 SELECT observe(x)+2 FROM t4", 2);
                Assert.That(managedReads, Is.EqualTo(new long[] { 0, 0 }));
                Assert.That(nativeReads, Is.EqualTo(managedReads));
                Assert.That(managedWrites, Is.EqualTo(2)); Assert.That(nativeWrites, Is.EqualTo(2));
                db.SetUpdateHook(null); SQLitePCL.raw.sqlite3_update_hook(native.Handle!, (SQLitePCL.delegate_update?)null, null);
                Both("ROLLBACK TO s;RELEASE s");
                Check("SELECT rowid,x FROM t4 ORDER BY rowid");
            }
            else if (id == "update2-5.2")
            {
                Assert.That(program.Count(r => r[1].ToValue() as string == "NotExists"), Is.EqualTo(1), "Original native single-reload golden");
                Both("SAVEPOINT s");
                Run(sql, 0, "SEARCH x1 USING COVERING INDEX x1c (b=?)");
                Check("SELECT * FROM x1 ORDER BY a");
                Assert.That(db.Query("SELECT c FROM x1 ORDER BY a").Select(r => r[0].Integer), Is.EqualTo(new long[] { 3, 4, 5 }));
                Both("ROLLBACK TO s;RELEASE s");
                // Nonmatching rows make a redundant full-table candidate scan
                // observable. The identity scan stays covering; assignments
                // run once after each queued target is reloaded.
                Both("WITH RECURSIVE n(x) AS(VALUES(4) UNION ALL SELECT x+1 FROM n WHERE x<2051) INSERT INTO x1 SELECT x,'z',x FROM n");
                int managedCalls = 0, nativeCalls = 0;
                using var callback = db.RegisterScalar("observe", 1, (context, args) =>
                { managedCalls++; context.SetResult(args[0]); });
                native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
                Both("SAVEPOINT s");
                Run("UPDATE x1 SET c=observe(c)+1 WHERE b='a'", 0, "SEARCH x1 USING COVERING INDEX x1c (b=?)");
                Assert.That(managedCalls, Is.EqualTo(3)); Assert.That(nativeCalls, Is.EqualTo(3));
                Check("SELECT * FROM x1 ORDER BY a");
                Both("ROLLBACK TO s;RELEASE s");
                Check("SELECT * FROM x1 ORDER BY a");
            }
            else
            {
                int number = int.Parse(id[(id.LastIndexOf('.') + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                string marker = number is 2 or 4 ? "___update_t1.y___" : "___update_t1.x___";
                bool found = program.Any(r => r.Any(c => c.ToValue() as string == marker));
                Assert.That(found, Is.EqualTo(number is 1 or 4), "Original positive/negative trigger-code golden");
                int selects = 0;
                db.SetAuthorizer(request => { if (request.Action == "SELECT") selects++; return AuthorizationResult.Allow; });
                Run(sql, 0, checkCounters: false);
                db.SetAuthorizer(null);
                Assert.That(selects, Is.EqualTo(number < 5 ? 1 : 0), "Only a matching trigger body is compiled, even for an empty table");

                // An invalid nonmatching program must not bind. Then add
                // observable effects to both bodies to distinguish x from y.
                string unmatched = number < 3 ? "y" : "x";
                Both("DROP TRIGGER r" + (unmatched == "x" ? "1" : "2") + ";CREATE TRIGGER invalid AFTER UPDATE OF " + unmatched + " ON t1 BEGIN SELECT missing_function();END");
                Run(sql, 0);
                Both("DROP TRIGGER invalid;DROP TRIGGER IF EXISTS r1;DROP TRIGGER IF EXISTS r2;CREATE TABLE log(value);" +
                     "CREATE TRIGGER r1 AFTER UPDATE OF x ON t1 BEGIN INSERT INTO log VALUES('x');END;" +
                     "CREATE TRIGGER r2 AFTER UPDATE OF y ON t1 BEGIN INSERT INTO log VALUES('y');END;INSERT INTO t1 VALUES(1,2);SAVEPOINT s");
                // Managed FullScanSteps counts visited rows; SQLite counts Next
                // advances, so this one-row scan has explicit 1/0 controls.
                Run(sql, 1);
                Check("SELECT value FROM log ORDER BY rowid"); Check("SELECT rowid,* FROM t1 ORDER BY rowid");
                Assert.That(db.Query("SELECT value FROM log").Select(r => r[0].GetText()),
                    Is.EqualTo(number < 3 ? new[] { "x" } : number < 5 ? new[] { "y" } : Array.Empty<string>()));
                Both("ROLLBACK TO s;RELEASE s");
                Assert.That(db.Query("SELECT * FROM log"), Is.Empty);
            }
            Check("PRAGMA integrity_check");

            void Both(string command) { db.Execute(command); Execute(native, command); }
            void Check(string query) => Compare.Rows(Query(native, query), db.Query(query).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Run(string command, long scan, string? access = null, bool checkCounters = true)
            {
                using var statement = db.Prepare(command).Statement!;
                if (access is not null) Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain(access));
                int ticks = 0; db.SetProgressHandler(1, () => { ticks++; return false; });
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                db.SetProgressHandler(0, null);
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, command, out var original), Is.Zero);
                using (original)
                {
                    Assert.That(SQLitePCL.raw.sqlite3_step(original), Is.EqualTo(SQLitePCL.raw.SQLITE_DONE));
                    if (id.StartsWith("trigger7-", StringComparison.Ordinal))
                        Assert.That(SQLitePCL.raw.sqlite3_stmt_status(original, SQLitePCL.raw.SQLITE_STMTSTATUS_FULLSCAN_STEP, 0), Is.Zero);
                }
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(scan));
                Assert.That(ticks, Is.LessThan(200), "Bounded candidate and mutation work");
                if (checkCounters) Check("SELECT changes(),total_changes(),last_insert_rowid()");
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    private static void Execute(NativeConnection db, string sql)
    { using var command = db.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery(); }
    private static Cell[][] Query(NativeConnection db, string sql)
    {
        using var command = db.CreateCommand(); command.CommandText = sql; using var reader = command.ExecuteReader();
        var result = new List<Cell[]>(); while (reader.Read()) result.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
        return result.ToArray();
    }
    private static Cell CellValue(SqlValue value) => value.Type switch
    {
        StorageClass.Null => Cell.From(null), StorageClass.Integer => Cell.From(value.Integer), StorageClass.Real => Cell.From(value.Real),
        StorageClass.Blob => Cell.From(value.Bytes.ToArray()), _ => Cell.From(value.GetText())
    };
}
