extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using SQLitePCL;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AutomaticIndexOriginalTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/autoindex1.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalNativeCountersAndGraphsKeepIndependentManagedWorkOwners(JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string id = item.GetProperty("id").GetString()!;
            string setup = item.GetProperty("setupSql").GetString()!;
            string sql = item.GetProperty("sql").GetString()!;
            Both(setup);
            if (item.GetProperty("kind").GetString() == "counter")
            {
                string configure = item.GetProperty("configurationSql").GetString()!;
                // Keep the original native C counter convention. Public
                // managed counters count visited/built rows, including the
                // first row, rather than inventing a native N-1 value.
                M19TclAdapterTests.Run("db eval {PRAGMA journal_mode=WAL;PRAGMA synchronous=" +
                    (mode == Durability.Full ? "FULL" : "NORMAL") + ";}\n" +
                    "db eval {" + setup + "}\ndb eval {" + configure + sql + "}\n" +
                    "do_test original {" + item.GetProperty("originalCommand").GetString() + "} {" +
                    item.GetProperty("originalExpected").GetString() + "}\nfinish_test", "native");
                Both(configure);
                Cell[][] golden = Enumerable.Range(1, 8).Select(i => new[] { Cell.From(i * 11L), Cell.From(900L + i * 11L) }).ToArray();
                Compare.Rows(golden, Query(native, sql), "ordered");
                using var statement = db.Prepare(sql).Statement!;
                var status = Enum.Parse<StatementStatus>(item.GetProperty("status").GetString()!);
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    statement.GetStatus(status, reset: true);
                    Compare.Rows(golden, Read(statement), "ordered");
                    Assert.That(statement.GetStatus(status), Is.EqualTo(item.GetProperty("managedCounter").GetInt64()));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            else
            {
                Assert.That(Words(NativeGraph(NativeRows(native, "EXPLAIN QUERY PLAN " + sql))),
                    Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)), id);
                Check([], null);
                if (id == "autoindex1-600a")
                {
                    Both("INSERT INTO flock_owner(owner_rec_id,flock_no,owner_person_id,owner_change_date,last_changed) VALUES" +
                        "(1,'A',1,'2023-12-01','x'),(2,'A',2,'2024-01-01','x'),(3,'A',3,'2024-02-01','x');" +
                        "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<32) " +
                        "INSERT INTO sheep(Sheep_No,registering_flock,date_of_registration) SELECT printf('s%03d',i),'A','2024-01-01' FROM n;" +
                        "INSERT INTO sheep(Sheep_No,registering_flock,date_of_registration) VALUES('none','B','2024-01-01'),('null',NULL,'2024-01-01'),('date','A',NULL)");
                    Check(null, null);
                }
                else
                {
                    Both("WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<128) INSERT INTO t501 SELECT i,i%16 FROM n;" +
                        "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<256) INSERT INTO t502 SELECT i,i%16 FROM n");
                    foreach (long? value in id.EndsWith("500.1", StringComparison.Ordinal) ? new long?[] { null, 0, 7, 99 } : new long?[] { null })
                        Check(null, value);
                }
            }
            foreach (string check in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");

            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(Cell[][]? original, long? binding)
            {
                var expected = NativeRows(native, sql, id.EndsWith("500.1", StringComparison.Ordinal) ? [binding] : []);
                if (original is not null) Compare.Rows(original, expected, "ordered");
                using var statement = db.Prepare(sql).Statement!;
                if (statement.ParameterCount > 0) statement.BindValue(1, binding.HasValue ? PumaDB.Values.SqlValue.FromInteger(binding.Value) : PumaDB.Values.SqlValue.Null);
                string plan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                bool automatic = id is "autoindex1-501" or "autoindex1-600a";
                Assert.That(plan.Contains("AUTOMATIC COVERING INDEX", StringComparison.Ordinal), Is.EqualTo(automatic), plan);
                if (id == "autoindex1-600a")
                {
                    Assert.That(plan, Does.Contain("SEARCH y USING AUTOMATIC COVERING INDEX (sheep_no=?) LEFT-JOIN"));
                    Assert.That(plan, Does.Contain("SEARCH prev USING INDEX sqlite_autoindex_flock_owner_1 (flock_no=? AND owner_change_date<?)"));
                    Assert.That(plan, Does.Contain("SEARCH later USING COVERING INDEX sqlite_autoindex_flock_owner_1 (flock_no=? AND owner_change_date>? AND owner_change_date<?)"));
                }
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                    statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                    Compare.Rows(expected, Read(statement), "ordered", id, id == "autoindex1-600a" ? [1] : null);
                    long builds = statement.GetStatus(StatementStatus.AutomaticIndexRows);
                    if (original is not null || !automatic) Assert.That(builds, Is.Zero);
                    else Assert.That(builds, id == "autoindex1-501" ? Is.EqualTo(256) : Is.Positive);
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(512));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    private static Cell[][] NativeRows(NativeConnection db, string sql, params long?[] bindings)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.EqualTo(raw.SQLITE_OK));
        using (statement)
        {
            for (int i = 0; i < bindings.Length; i++)
                Assert.That(bindings[i] is { } value ? raw.sqlite3_bind_int64(statement, i + 1, value) : raw.sqlite3_bind_null(statement, i + 1), Is.Zero);
            var rows = new List<Cell[]>();
            int code;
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
