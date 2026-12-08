extern alias Native;

using System.Text;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AutomaticIndexControlTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("path").GetString() == "test/autoindex4.test"))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalPartialIndexControlsRetainNullExtensionAndPredicates(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string[] setup = item.GetProperty("setupSql").EnumerateArray().Select(s => s.GetString()!).ToArray();
            string sql = item.GetProperty("sql").GetString()!;
            bool allOff = item.GetProperty("allOff").GetBoolean();
            foreach (string text in setup) { Execute(native, text); db.Execute(text); }
            if (allOff)
            {
                // SQLite's private all-bits mask includes transformations that
                // this engine does not have. Execute that original native
                // configuration, then test all available managed controls.
                string script = "db eval {PRAGMA journal_mode=WAL;PRAGMA synchronous=" +
                    (mode == Durability.Full ? "FULL" : "NORMAL") + ";}\n" +
                    string.Join('\n', setup.Select(s => "db eval {" + s + "}")) +
                    "\noptimization_control db all 0\ndo_execsql_test original {" + sql + "} {" +
                    item.GetProperty("originalExpected").GetString() + "}\nfinish_test";
                M19TclAdapterTests.Run(script, "native");
                db.DisableTestOptimizations(Database.TestOptimizations.Supported);
            }
            Cell[][] golden = item.GetProperty("rows").Deserialize<Cell[][]>()!;
            Compare.Rows(golden, ReadBatch(native, sql), "ordered", "Unchanged original native result");
            // ORDER BY +b in 1.0 leaves each pair's y order unspecified. Keep
            // b's exact order and every typed duplicate within each tied group.
            Compare.Rows(golden, ReadBatch(db, sql), "ordered", "Managed SQL semantics", allOff ? null : [1]);
            foreach (string check in new[] { "SELECT rowid,* FROM t1 ORDER BY rowid", "SELECT rowid,* FROM t2 ORDER BY rowid",
                "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            if (allOff)
            {
                db.DisableTestOptimizations(Database.TestOptimizations.None);
                Compare.Rows(golden, ReadBatch(db, sql), "ordered", "Reenabled managed controls");
            }
        });
    }

    private static Cell[][] ReadBatch(NativeConnection db, string sql)
    {
        using var command = db.CreateCommand(); command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new List<Cell[]>();
        do
        {
            while (reader.Read()) rows.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
        } while (reader.NextResult());
        return rows.ToArray();
    }

    private static Cell[][] ReadBatch(Database db, string sql)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(sql); int offset = 0;
        var rows = new List<Cell[]>();
        while (offset < bytes.Length)
        {
            var prepared = db.Prepare(bytes.AsSpan(offset)); using var statement = prepared.Statement;
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
            Assert.That(prepared.ConsumedUtf8Bytes, Is.Positive); offset += prepared.ConsumedUtf8Bytes;
            if (statement is not null) rows.AddRange(M19CteMaterializationPlanTests.Read(statement));
        }
        return rows.ToArray();
    }
}
