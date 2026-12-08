extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19CompoundJoinPlanTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("path").GetString() is "test/selectA.test" or "test/join5.test"))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalGraphsRetainTheirResultsAndWork(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!, sql = item.GetProperty("sql").GetString()!;
        WithDatabases(mode, (db, native) =>
        {
            if (id.StartsWith("selectA", StringComparison.Ordinal))
            {
                string setup = item.GetProperty("setupSql").GetString()!;
                Execute(native, setup); db.Execute(setup);
                int nativeCalls = 0, managedCalls = 0;
                native.CreateFunction("f", () => { nativeCalls++; return 1L; });
                using var function = db.RegisterScalar("f", 0, (context, _) => { managedCalls++; context.SetResult(1L); });
                Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
                Cell[][] golden = Enumerable.Range(1, 4).Select(i => new[] { Cell.From((long)i), Cell.From("x") }).ToArray();
                using var statement = db.Prepare(sql).Statement!;
                for (int pass = 0; pass < 2; pass++)
                {
                    nativeCalls = managedCalls = 0;
                    Compare.Rows(golden, Query(native, sql), "ordered", "Original selectA-4.1.3 result golden");
                    Compare.Rows(golden, Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.EqualTo(4));
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(statement.GetQueryPlan().Select(p => p.Detail),
                        Does.Contain("USE TEMP B-TREE FOR LAST TERM OF ORDER BY"));
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(3),
                        "Preparing the actual ordered arms enables two prefix blocks on the left; the volatile right arm retains one complete sort");
                    // The original native plan uses prefix sorting on both
                    // arms. Observe its actual work as a separate control.
                    Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.Zero);
                    using (original)
                    {
                        int rows = 0, code;
                        while ((code = raw.sqlite3_step(original)) == raw.SQLITE_ROW) rows++;
                        Assert.That(code, Is.EqualTo(raw.SQLITE_DONE));
                        Assert.That(rows, Is.EqualTo(4));
                        Assert.That(raw.sqlite3_stmt_status(original, raw.SQLITE_STMTSTATUS_SORT, 0), Is.EqualTo(4));
                        Assert.That(nativeCalls, Is.EqualTo(8), "Exactly four calls per complete native execution");
                    }
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            else
            {
                var setups = item.GetProperty("setupSql").EnumerateArray().Select(s => s.GetString()!).ToArray();
                // Keep both original 50,000-row populations for 7.4. Do not
                // replace them with a small fixture that merely gives the same plan.
                foreach (string setup in setups.Take(id == "join5-7.2" ? 2 : 3))
                { Execute(native, setup); db.Execute(setup); }
                Assert.That(Words(NativeGraph(NativeRows(native, "EXPLAIN QUERY PLAN " + sql))),
                    Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                Run(null, null); // The original assertion leaves both parameters unbound.
                foreach (var bindings in new (long?, long?)[] { (10, 11), (10, 10), (null, 1), (1, null), (999999, 999999) })
                    Run(bindings.Item1, bindings.Item2);
                string mutation = id == "join5-7.2"
                    ? "SAVEPOINT s;UPDATE t2 SET z=1 WHERE y IN(10,11);INSERT INTO t1 VALUES(999999),(NULL);INSERT INTO t2 VALUES(1,10,1)"
                    : "SAVEPOINT s;INSERT INTO t3 VALUES(999999),(NULL);INSERT INTO t4 VALUES(1,10,10),(NULL,10,10)";
                Execute(native, mutation); db.Execute(mutation);
                Run(10, 10); Run(999999, 999999); Run(null, 1); Run(1, null);
                Execute(native, "ROLLBACK TO s;RELEASE s"); db.Execute("ROLLBACK TO s;RELEASE s");
                Run(10, 10);

                void Run(long? first, long? second)
                {
                    statement.BindValue(1, first is { } a ? SqlValue.FromInteger(a) : SqlValue.Null);
                    statement.BindValue(2, second is { } b ? SqlValue.FromInteger(b) : SqlValue.Null);
                    Compare.Rows(NativeRows(native, sql, first, second), Read(statement), "multiset");
                    string[] plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                    TestContext.Out.WriteLine(id + ": " + string.Join(" / ", plan));
                    if (id == "join5-7.2")
                    {
                        Assert.That(plan, Does.Contain("MULTI-INDEX OR LEFT-JOIN"));
                        Assert.That(plan.Count(p => p.Contains("SEARCH t2 USING INDEX t2xy (x=? AND y=?)", StringComparison.Ordinal)), Is.EqualTo(2));
                    }
                    else
                    {
                        Assert.That(plan[0], Is.EqualTo("SCAN t3"));
                        Assert.That(plan.Count(p => p.StartsWith("SEARCH t4 USING INDEX ", StringComparison.Ordinal) && p.Contains("(x=?)", StringComparison.Ordinal)), Is.EqualTo(1));
                        Assert.That(plan.Any(p => p.EndsWith("LEFT-JOIN", StringComparison.Ordinal)), Is.EqualTo(id != "join5-7.4d"));
                    }
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThan(40),
                        "Only the small outer input and bounded matching rows may be visited");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                    Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true), Is.Zero);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            foreach (string check in new[] { "PRAGMA integrity_check", "SELECT changes(),total_changes(),last_insert_rowid()" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase(1024, Durability.Normal), TestCase(1024, Durability.Full)]
    [TestCase(2097152, Durability.Normal), TestCase(2097152, Durability.Full)]
    public void SortedCompoundValuesRemainOwnedAcrossCallbacksResetAndSpill(long budget, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-compound-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { QueryMemoryBytes = budget, Storage = new() { Durability = mode } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            const string setup = "CREATE TABLE t4(a,b);CREATE TABLE t5(c,d);CREATE INDEX i1 ON t4(a);CREATE INDEX i2 ON t5(c);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<512) " +
                "INSERT INTO t4 SELECT x%17,CASE x%3 WHEN 0 THEN NULL WHEN 1 THEN printf('%0200d',x) ELSE CAST(printf('%0200d',x) AS BLOB) END FROM n;" +
                "INSERT INTO t5 SELECT a,b FROM t4";
            Execute(native, setup); db.Execute(setup);
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("f", () => { nativeCalls++; return 1L; });
            using var function = db.RegisterScalar("f", 0, (context, _) => { managedCalls++; context.SetResult(1L); });
            const string sql = "SELECT c,d FROM t5 UNION ALL SELECT a,b FROM t4 WHERE f()==f() ORDER BY 1,2 LIMIT ?1 OFFSET ?2";
            using var statement = db.Prepare(sql).Statement!;
            foreach (var limits in new (long Limit, long Offset)[] { (-1, 0), (17, 3), (0, 0), (-1, 0) })
            {
                nativeCalls = managedCalls = 0;
                var expected = Query(native, sql, new Dictionary<string, object> { ["?1"] = limits.Limit, ["?2"] = limits.Offset });
                statement.Bind(1, limits.Limit); statement.Bind(2, limits.Offset);
                var held = new List<SqlValue[]>(); ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                    held.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
                Assert.That(code, Is.EqualTo(ResultCode.Done));
                // LIMIT can change callback demand between merge and full-sort
                // strategies. The unlimited original keeps identical demand.
                if (limits.Limit == -1) Assert.That(managedCalls, Is.EqualTo(nativeCalls).And.EqualTo(1024));
                if (limits.Limit == 0) Assert.That(managedCalls, Is.Zero);
                Compare.Rows(expected, held.Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                if (budget == 1024 && limits.Limit == -1)
                    Assert.That(statement.GetStatus(StatementStatus.SpillBytes, reset: true), Is.Positive);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Execute(native, "SAVEPOINT s;DELETE FROM t4;DELETE FROM t5");
                db.Execute("SAVEPOINT s;DELETE FROM t4;DELETE FROM t5");
                Compare.Rows(expected, held.Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", "Copied values survive reset and mutation");
                Execute(native, "ROLLBACK TO s;RELEASE s"); db.Execute("ROLLBACK TO s;RELEASE s");
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }

    private static Cell[][] NativeRows(NativeConnection db, string sql, params long?[] bindings)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.EqualTo(raw.SQLITE_OK));
        using (statement)
        {
            for (int i = 0; i < bindings.Length; i++)
                Assert.That(bindings[i] is { } number ? raw.sqlite3_bind_int64(statement, i + 1, number) : raw.sqlite3_bind_null(statement, i + 1), Is.Zero);
            var rows = new List<Cell[]>(); int code;
            while ((code = raw.sqlite3_step(statement)) == raw.SQLITE_ROW)
            {
                var row = new Cell[raw.sqlite3_column_count(statement)];
                for (int i = 0; i < row.Length; i++) row[i] = Cell.From(raw.sqlite3_column_type(statement, i) switch
                {
                    raw.SQLITE_NULL => null, raw.SQLITE_INTEGER => (object)raw.sqlite3_column_int64(statement, i),
                    raw.SQLITE_FLOAT => raw.sqlite3_column_double(statement, i),
                    raw.SQLITE_TEXT => raw.sqlite3_column_text(statement, i).utf8_to_string(),
                    _ => raw.sqlite3_column_blob(statement, i).ToArray()
                });
                rows.Add(row);
            }
            Assert.That(code, Is.EqualTo(raw.SQLITE_DONE), raw.sqlite3_errmsg(db.Handle!).utf8_to_string());
            return rows.ToArray();
        }
    }
}
