extern alias Native;

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ColumnNameLegacyTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("path").GetString() is "test/select1.test" or "test/colname.test"))
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void LegacyNamingKeepsOriginalRowsAndDefaultManagedMetadata(JsonElement item, Durability mode)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-column-names-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var original = Open("original"); using var retained = Open("retained");
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode } });
            // Exact rows/types in the two tables referenced by this source
            // section; unrelated earlier error fixtures cannot supply rows.
            const string setup = "CREATE TABLE test1(f1 int,f2 int);INSERT INTO test1 VALUES(11,22),(33,44);" +
                "CREATE TABLE test2(t1 text,t2 text);INSERT INTO test2 VALUES('abc','xyz')";
            if (item.TryGetProperty("setupCalls", out var setupCalls))
            {
                foreach (var call in setupCalls.EnumerateArray())
                {
                    string sql = call.GetString()!;
                    Read(original, sql);
                    CompareDefault(Read(retained, Modern(sql)), Read(db, Modern(sql)));
                }
            }
            else { Execute(original, setup); Execute(retained, setup); db.Execute(setup); }
            Execute(original, "PRAGMA full_column_names=" + (item.GetProperty("initialFull").GetBoolean() ? "ON" : "OFF") +
                ";PRAGMA short_column_names=" + (item.GetProperty("initialShort").GetBoolean() ? "ON" : "OFF"));
            var originalResults = new List<RowSet>();
            foreach (var call in item.GetProperty("sqlCalls").EnumerateArray())
            {
                string sql = call.GetString()!;
                originalResults.AddRange(Read(original, sql));
                string modern = Modern(sql);
                var expected = Read(retained, modern); var actual = Read(db, modern);
                CompareDefault(expected, actual);
            }
            Assert.That(originalResults, Has.Count.EqualTo(1));
            Assert.That(originalResults[0].Columns.Select(Normalize),
                Is.EqualTo(item.GetProperty("originalColumns").EnumerateArray().Select(v => v.GetString())));
            var rows = item.GetProperty("originalRows").EnumerateArray().Select(row => row.EnumerateArray()
                .Select(c => new Cell(c.GetProperty("Type").GetString()!, c.GetProperty("Value").GetString()!)).ToArray()).ToArray();
            Compare.Rows(rows, originalResults[0].Rows, "ordered", "Original native typed golden");
            foreach (string sql in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check", "SELECT type,name,tbl_name,sql FROM sqlite_schema ORDER BY type,name" })
            {
                var expected = Query(original, sql); Compare.Rows(expected, Query(retained, sql), "ordered");
                Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            NativeConnection Open(string name)
            {
                var connection = new NativeConnection("Data Source=" + Path.Combine(folder, name + ".db") + ";Pooling=False"); connection.Open();
                Execute(connection, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
                return connection;
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    private static string Normalize(string name) => Regex.Replace(name, @"subquery-\d+", "subquery-0");
    private static string Modern(string sql) => Regex.Replace(sql,
        @"PRAGMA (?:empty_result_callbacks=(?:on|off)|(?:short|full)_column_names(?:=(?:on|off))?);?", "", RegexOptions.IgnoreCase);

    private static void CompareDefault(List<RowSet> expected, List<RowSet> actual)
    {
        Assert.That(actual.Count, Is.EqualTo(expected.Count));
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.That(actual[i].Columns, Is.EqualTo(expected[i].Columns), "Default result labels");
            Compare.Rows(expected[i].Rows, actual[i].Rows, "ordered");
        }
    }

    private static List<RowSet> Read(NativeConnection db, string sql)
    {
        List<RowSet> results = [];
        if (string.IsNullOrWhiteSpace(sql)) return results;
        using var command = db.CreateCommand(); command.CommandText = sql; using var reader = command.ExecuteReader();
        do
        {
            if (reader.FieldCount == 0) continue;
            string[] columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToArray();
            var rows = new List<Cell[]>();
            while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
            results.Add(new(columns, rows.ToArray()));
        } while (reader.NextResult());
        return results;
    }

    private static List<RowSet> Read(Database db, string sql)
    {
        List<RowSet> results = []; byte[] bytes = Encoding.UTF8.GetBytes(sql); int offset = 0;
        while (offset < bytes.Length)
        {
            var prepared = db.Prepare(bytes.AsSpan(offset)); using var statement = prepared.Statement;
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
            Assert.That(prepared.ConsumedUtf8Bytes, Is.Positive); offset += prepared.ConsumedUtf8Bytes;
            if (statement is null) continue;
            var columns = Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName).ToArray();
            var rows = M19CteMaterializationPlanTests.Read(statement);
            if (columns.Length != 0)
            {
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(rows, M19CteMaterializationPlanTests.Read(statement), "ordered", "Reset metadata owner");
                Assert.That(Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName), Is.EqualTo(columns));
                results.Add(new(columns!, rows));
            }
        }
        return results;
    }
}
