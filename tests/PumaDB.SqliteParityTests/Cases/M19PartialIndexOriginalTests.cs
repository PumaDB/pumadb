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

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19PartialIndexOriginalTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("path").GetString() == "test/index9.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalPartialIndexRootsKeepTypedBindingsAndManagedWork(JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(item.GetProperty("setupSql").GetString()!);
            string sql = item.GetProperty("sql").GetString()!;
            var binding = item.GetProperty("binding").Deserialize<Cell>()!;
            bool stable = item.GetProperty("stable").GetBoolean();
            Assert.That(raw.sqlite3_db_config(native.Handle!, 1007, stable ? 1 : 0, out _), Is.Zero);
            db.QueryPlannerStability = stable;
            string[] objects = item.GetProperty("originalExpected").GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var roots = Query(native, "SELECT rootpage,name FROM sqlite_schema WHERE rootpage>0")
                .ToDictionary(r => (long)r[0].ToValue()!, r => (string)r[1].ToValue()!);
            string[] opened = NativeRows(native, "EXPLAIN " + sql, binding)
                .Where(r => (string)r[1].ToValue()! == "OpenRead")
                .Select(r => (long)r[3].ToValue()!).Where(roots.ContainsKey).Select(root => roots[root])
                .Distinct().Order(StringComparer.Ordinal).ToArray();
            Assert.That(opened, Is.EqualTo(objects), "Original native sqluses/OpenRead object golden");

            using var statement = db.Prepare(sql).Statement!;
            int y = statement.FindParameter("$y"u8);
            var value = binding.ToValue() switch
            {
                long integer => SqlValue.FromInteger(integer), double real => SqlValue.FromReal(real),
                string text => SqlValue.FromText(text), _ => SqlValue.Null
            };
            Assert.That(statement.BindValue(y, value), Is.EqualTo(ResultCode.Ok));
            Check(original: true, probe: null);
            Both("INSERT INTO t1 VALUES(1,45),(2,45.0),(3,'45'),(4,45.1),(5,NULL)," +
                "(6,-20111000111),(7,-20111000110),(8,-20111000112)," +
                "(9,9223372036854775807),(10,9223372036854775806),(11,9223372036854775808)," +
                "(12,-9223372036854775808),(13,-9223372036854775807),(14,-9223372036854775809)," +
                "(15,'9223372036854775808'),(16,'-9223372036854775809')");
            foreach (long? probe in statement.ParameterCount == 2 ? new long?[] { null, 1, 3, 99, 1 } : new long?[] { null, null })
                Check(original: false, probe);
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");

            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(bool original, long? probe)
            {
                if (statement.ParameterCount == 2)
                    Assert.That(statement.BindValue(1, probe is { } value ? PumaDB.Values.SqlValue.FromInteger(value) : PumaDB.Values.SqlValue.Null), Is.EqualTo(ResultCode.Ok));
                Cell[][] expected = NativeRows(native, sql, binding, probe);
                if (original) Assert.That(expected, Is.Empty);
                Compare.Rows(expected, Read(statement), "ordered");
                string plan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                bool indexed = objects.Length == 2;
                if (indexed) Assert.That(plan, Does.Contain("INDEX " + objects[1]), plan);
                else Assert.That(plan, Does.Not.Contain("INDEX t1x"), plan);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(!indexed && sql.Contains("ORDER BY", StringComparison.Ordinal) ? 1 : 0));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(16));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    private static Cell[][] NativeRows(NativeConnection db, string sql, Cell binding, long? probe = null)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.Zero);
        using (statement)
        {
            int index = raw.sqlite3_bind_parameter_index(statement, "$y");
            Assert.That(index, Is.Positive);
            object? value = binding.ToValue();
            int code = value switch
            {
                long integer => raw.sqlite3_bind_int64(statement, index, integer),
                double real => raw.sqlite3_bind_double(statement, index, real),
                string text => raw.sqlite3_bind_text(statement, index, text),
                _ => raw.sqlite3_bind_null(statement, index)
            };
            Assert.That(code, Is.Zero);
            if (index == 2 && probe is { } x) Assert.That(raw.sqlite3_bind_int64(statement, 1, x), Is.Zero);
            var rows = new List<Cell[]>();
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
