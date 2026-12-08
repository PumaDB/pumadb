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
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IndexJsonWorkTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var cases = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19IndexJsonWorkTests.cs", StringComparison.Ordinal)).GetProperty("cases");
        foreach (var item in cases.EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), cases[item.GetProperty("id").GetString()!.StartsWith("indexexpr3-1.", StringComparison.Ordinal) ? 0 : 7].GetProperty("sql").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalJsonIndexCasesRetainNativeGoldensAndManagedWork(JsonElement item, string setup, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!, sql = item.GetProperty("sql").GetString()!;
        string golden = item.GetProperty("originalGolden").GetString()!;
        WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            if (id.EndsWith(".0", StringComparison.Ordinal))
            {
                Assert.That(golden, Is.Empty);
                Check("SELECT * FROM t1 ORDER BY rowid");
                Check("SELECT name,type,tbl_name,sql FROM sqlite_schema ORDER BY name");
            }
            else if (id.StartsWith("indexexpr3-1.", StringComparison.Ordinal))
            {
                bool subtype = id is "indexexpr3-1.5" or "indexexpr3-1.6";
                int functions = subtype ? 2 : 0;
                string[] values = id switch
                {
                    "indexexpr3-1.1" => ["one", "three", "two"],
                    "indexexpr3-1.4" => ["two.two"],
                    "indexexpr3-1.5" or "indexexpr3-1.6" => ["{\"y\":\"two\"}"],
                    _ => ["two"]
                };
                Assert.That(golden, Is.EqualTo(functions + " " + string.Join(' ', values.Select(v => v.StartsWith('{') ? "{" + v + "}" : v))));
                Assert.That(Query(native, "EXPLAIN " + sql).Count(r => (string)r[1].ToValue()! == "Function"), Is.EqualTo(functions));
                var expected = values.Select(v => new[] { Cell.From(v) }).ToArray();
                Compare.Rows(expected, Query(native, sql), "ordered");
                using (var statement = db.Prepare(sql).Statement!)
                {
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX")), Is.EqualTo(!subtype));
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    Compare.Rows(expected, Read(statement), "ordered");
                }

                // Preserve the builtin assertion above. A separate deterministic
                // extraction callback makes stored-cell reuse observable without
                // assigning invented native opcode counts to the managed VM.
                int calls = 0;
                using var observed = db.RegisterScalar("json_extract", 2, (context, arguments) =>
                {
                    calls++;
                    Assert.That(arguments[1].GetText(), Is.EqualTo("$.x"));
                    context.SetText(arguments[0].GetText() switch
                    {
                        "{x:\"one\"}" => "one", "{x:\"two\"}" => "two", "{x:\"three\"}" => "three",
                        _ => throw new InvalidOperationException("Unexpected original fixture input")
                    });
                }, FunctionFlags.Deterministic | FunctionFlags.ResultSubtype);
                using var companion = db.Prepare(sql).Statement!;
                for (int run = 0; run != 2; run++)
                {
                    calls = 0;
                    Compare.Rows(expected, Read(companion), "ordered");
                    Assert.That(calls, Is.EqualTo(subtype ? 1 : 0));
                    Assert.That(companion.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            else
            {
                string nativePlan = string.Join('\n', NativeRows(native, "EXPLAIN QUERY PLAN " + sql, null).Rows.Select(r => r[3].ToValue()));
                Assert.That(nativePlan, Does.Contain(golden.Trim('/', '*', ' ')), "Original empty-fixture native EQP pattern");
                bool covering = id is "indexexpr3-2.1" or "indexexpr3-2.4" or "indexexpr3-2.5";
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX")), Is.EqualTo(covering));
                Run(null);
                Both("SAVEPOINT s;INSERT INTO t1 VALUES(1,11,'{x:2}'),(1,12,'{x:3}'),(2,21,'{}'),(3,31,'{x:null}')");
                foreach (long? binding in new long?[] { 1, 2, 3, 99, null, 1 }) Run(binding);
                Both("ROLLBACK TO s;RELEASE s");
                Run(1);

                void Run(long? binding)
                {
                    var original = NativeRows(native, sql, binding);
                    if (binding is { } value) statement.Bind(1, value); else statement.BindNull(1);
                    var rows = new List<Cell[]>(); ResultCode result;
                    while ((result = statement.Step()) == ResultCode.Row)
                        rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
                    Assert.That((int)result, Is.EqualTo(original.Code), "Same execution/error phase");
                    Compare.Rows(original.Rows, rows.ToArray(), "ordered");
                    if (result == ResultCode.Error)
                        Assert.That(db.LastError?.Message, Is.EqualTo(original.Error));
                    statement.Reset();
                }
            }
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Check("PRAGMA integrity_check");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(string text) => Compare.Rows(Query(native, text), db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    private static (Cell[][] Rows, int Code, string Error) NativeRows(NativeConnection db, string sql, long? binding)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.EqualTo(raw.SQLITE_OK));
        using (statement)
        {
            Assert.That(binding is { } value ? raw.sqlite3_bind_int64(statement, 1, value) : raw.sqlite3_bind_null(statement, 1), Is.EqualTo(raw.SQLITE_OK));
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
            return (rows.ToArray(), code, raw.sqlite3_errmsg(db.Handle!).utf8_to_string());
        }
    }
}
