extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19LegacyIndexFixtureTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19LegacyIndexFixtureTests.cs", StringComparison.Ordinal));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalQuotedExpressionIndexesKeepAllMutationsWithStrictSpelling(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, original) =>
        {
            using var strict = new NativeConnection("Data Source=" + Path.Combine(Path.GetDirectoryName(original.DataSource)!, "strict.db") + ";Pooling=False");
            strict.Open(); Execute(strict, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            foreach (int option in new[] { SQLitePCL.raw.SQLITE_DBCONFIG_DQS_DML, SQLitePCL.raw.SQLITE_DBCONFIG_DQS_DDL })
            {
                Assert.That(SQLitePCL.raw.sqlite3_db_config(original.Handle!, option, 1, out int enabled), Is.Zero);
                Assert.That(enabled, Is.EqualTo(1), $"Original native option {option}");
                Assert.That(SQLitePCL.raw.sqlite3_db_config(strict.Handle!, option, 0, out int disabled), Is.Zero);
                Assert.That(disabled, Is.Zero, $"Strict native option {option}");
            }
            foreach (var step in item.GetProperty("steps").EnumerateArray())
            {
                string sql = step.GetProperty("sql").GetString()!;
                string retained = sql.Replace("\"y\"", "+'y'", StringComparison.Ordinal).Replace("\"y*\"", "+'y*'", StringComparison.Ordinal);
                Cell[][] expected = step.GetProperty("value").ValueKind == JsonValueKind.Null ? [] : [[Cell.From(step.GetProperty("value").GetInt64())]];
                Compare.Rows(expected, Query(original, sql), "ordered", "Unchanged original golden");
                Compare.Rows(expected, Query(strict, retained), "ordered");
                db.Execute(retained);
                if (expected.Length != 0)
                    Compare.Rows(expected, db.Query("SELECT b FROM t1").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                Check();
            }
            const string mutation = "SAVEPOINT s;UPDATE t1 SET b=b+1 WHERE (SELECT 'y') GLOB 'y*'";
            Execute(original, mutation); Execute(strict, mutation); db.Execute(mutation); Check();
            const string rollback = "ROLLBACK TO s;RELEASE s";
            Execute(original, rollback); Execute(strict, rollback); db.Execute(rollback); Check();

            void Check()
            {
                foreach (string sql in new[] { "SELECT a,b FROM t1 ORDER BY a", "SELECT changes(),total_changes(),last_insert_rowid()",
                    "SELECT type,name,tbl_name FROM sqlite_schema ORDER BY name", "PRAGMA integrity_check" })
                {
                    var expected = Query(original, sql);
                    Compare.Rows(expected, Query(strict, sql), "ordered");
                    Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                }
            }
        });
    }
}
