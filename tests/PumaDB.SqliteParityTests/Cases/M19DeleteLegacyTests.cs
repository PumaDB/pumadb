extern alias Native;

using System.Globalization;
using System.Text;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19DeleteLegacyTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/delete.test");
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(), item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalDeleteScheduleKeepsModernRowsAndCounters(JsonElement source, JsonElement item, Durability mode)
        => ReplayPrefix(source,item,mode);

    internal static void ReplayPrefix(JsonElement source, JsonElement item, Durability mode)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-delete-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var original = Open("original"); using var retained = Open("retained");
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode, PageSize = 1024 } });
            var calls = source.GetProperty("sqlCalls"); var errors = source.GetProperty("sqlErrors");
            int end = item.GetProperty("endCall").GetInt32();
            Cell[][] last = [];
            // Replay the complete expanded prefix, including every original
            // autocommit/transaction boundary and all 200/3000-row loops.
            for (int i = 0; i < end; i++)
            {
                string sql = calls[i].GetString()!, modern = Retained(sql);
                if (errors.TryGetProperty(i.ToString(CultureInfo.InvariantCulture), out var error))
                {
                    foreach (var connection in new[] { original, retained })
                    {
                        Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => All(connection, sql));
                        Assert.That(SQLitePCL.raw.sqlite3_errmsg(connection.Handle!).utf8_to_string(), Is.EqualTo(error.GetString()));
                    }
                    var failure = Assert.Throws<EngineException>(() => All(db, modern));
                    Assert.That(failure!.Message, Is.EqualTo(error.GetString()));
                    continue;
                }
                last = All(original, sql);
                if(source.TryGetProperty("nativeRows",out var recorded) &&
                    !sql.TrimStart().StartsWith("EXPLAIN ",StringComparison.OrdinalIgnoreCase))
                    Compare.Rows(JsonSerializer.Deserialize<Cell[][]>(recorded[i].GetRawText())!,last,"ordered","Immutable original native trace");
                var expected = All(retained, modern); var actual = All(db, modern);
                // EXPLAIN is an unused setup observation in delete-3.1.4;
                // both architectures execute it, but their programs differ.
                if (!sql.TrimStart().StartsWith("EXPLAIN ", StringComparison.OrdinalIgnoreCase))
                    Compare.Rows(expected, actual, "ordered", $"Expanded original call {i}");
            }
            string golden = string.Join(' ', last.SelectMany(r => r).Select(c => Convert.ToString(c.ToValue(), CultureInfo.InvariantCulture)));
            Assert.That(golden, Is.EqualTo(item.GetProperty("originalExpected").GetString()), "Original legacy golden");
            const string counters = "SELECT changes(),total_changes(),last_insert_rowid()";
            Cell[][] exact = [item.GetProperty("expectedCounters").EnumerateArray().Select(v => Cell.From(v.GetInt64())).ToArray()];
            Compare.Rows(exact, All(original, counters), "ordered", "Original receipt counters");
            Compare.Rows(exact, All(retained, counters), "ordered");
            Compare.Rows(exact, All(db, counters), "ordered");
            foreach (string table in All(original, "SELECT name FROM sqlite_schema WHERE type='table' ORDER BY name").Select(r => (string)r[0].ToValue()!))
                Check("SELECT rowid,* FROM \"" + table.Replace("\"", "\"\"") + "\" ORDER BY rowid");
            Check("PRAGMA integrity_check");

            void Check(string sql)
            {
                var expected = All(original, sql); Compare.Rows(expected, All(retained, sql), "ordered");
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(expected, M19CteMaterializationPlanTests.Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(expected, M19CteMaterializationPlanTests.Read(statement), "ordered");
            }
            NativeConnection Open(string name)
            {
                var connection = new NativeConnection("Data Source=" + Path.Combine(folder, name + ".db") + ";Pooling=False"); connection.Open();
                Execute(connection, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
                return connection;
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string Retained(string sql) => sql.Replace("PRAGMA count_changes=ON;", "").Replace("PRAGMA count_changes=OFF;", "")
        .Replace("PRAGMA count_changes=on;", "").Replace("PRAGMA count_changes=off;", "")
        .Replace("PRAGMA count_changes=on", "").Replace("PRAGMA count_changes=off", "");

    internal static Cell[][] All(NativeConnection db, string sql)
    {
        if (string.IsNullOrWhiteSpace(sql)) return [];
        using var command = db.CreateCommand(); command.CommandText = sql;
        using var reader = command.ExecuteReader(); var rows = new List<Cell[]>();
        do { while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray()); }
        while (reader.NextResult());
        return rows.ToArray();
    }

    internal static Cell[][] All(Database db, string sql)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(sql); var rows = new List<Cell[]>(); int offset = 0;
        while (offset < bytes.Length)
        {
            var prepared = db.Prepare(bytes.AsSpan(offset)); using var statement = prepared.Statement;
            if (prepared.Code != ResultCode.Ok) throw new EngineException(prepared.Code, db.LastError?.Message ?? "Preparation failed");
            Assert.That(prepared.ConsumedUtf8Bytes, Is.Positive); offset += prepared.ConsumedUtf8Bytes;
            if (statement is null) continue;
            ResultCode code;
            while ((code = statement.Step()) == ResultCode.Row)
                rows.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
            if (code != ResultCode.Done) throw new EngineException(code, db.LastError?.Message ?? "Execution failed");
        }
        return rows.ToArray();
    }
}
