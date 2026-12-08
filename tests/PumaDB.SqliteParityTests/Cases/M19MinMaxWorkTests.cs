extern alias Native;

using System.Text;
using System.Text.Json;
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
internal sealed class M19MinMaxWorkTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/minmax2.test")),
        "native", sourceFileName: "minmax2.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19MinMaxWorkTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(), item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalExtremaCountersRetainFullFixturesAndActualScanWork(JsonElement source, JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        var original = Original.Value.Single(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == id);
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        WithDatabases(mode, (db, native) =>
        {
            int queryCall = item.GetProperty("queryCall").GetInt32();
            for (int i = 0; i < queryCall - 1; i++)
            {
                string sql = source.GetProperty("sqlCalls")[i].GetString()!;
                if (i == 0 && mode == Durability.Full)
                    sql = sql.Replace("synchronous=NORMAL", "synchronous=FULL", StringComparison.Ordinal);
                var expected = M19DeleteLegacyTests.All(native, sql);
                Compare.Rows(ReceiptRows(source.GetProperty("nativeRows")[i]), expected, "ordered", "Original setup call " + (i + 1));
                Compare.Rows(expected, M19DeleteLegacyTests.All(db, sql), "ordered");
            }
            string query = item.GetProperty("sql").GetString()!;
            using var statement = db.Prepare(query).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(ReceiptRows(item.GetProperty("expectedRows")), Query(native, query), "ordered");
                Compare.Rows(ReceiptRows(item.GetProperty("expectedRows")), Read(statement), "ordered");
                int nativeWork = NativeWork();
                Assert.That(nativeWork, Is.EqualTo(item.GetProperty("nativeFullScanSteps").GetInt32()));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true),
                    Is.EqualTo(item.GetProperty("managedFullScanSteps").GetInt64()));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            if (item.GetProperty("indexControl").GetString() is { } index)
            {
                Both("DROP INDEX " + index);
                Compare.Rows(Query(native, query), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.GreaterThan(1));
                Assert.That(NativeWork(), Is.GreaterThan(1));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            string insert = query.Contains("t11", StringComparison.Ordinal) ? "INSERT INTO t11 VALUES(99,1000,1000)" :
                query.Contains("t2", StringComparison.Ordinal) ? "INSERT INTO t2 VALUES(999,999)" : "INSERT INTO t1 VALUES(999,999)";
            Both("SAVEPOINT s;" + insert);
            Compare.Rows(Query(native, query), Read(statement), "ordered"); statement.Reset();
            Both("ROLLBACK TO s;RELEASE s");
            Compare.Rows(ReceiptRows(item.GetProperty("expectedRows")), Read(statement), "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            int NativeWork()
            {
                Assert.That(raw.sqlite3_prepare_v2(native.Handle!, query, out var prepared), Is.Zero);
                using (prepared)
                {
                    int code; do { code = raw.sqlite3_step(prepared); } while (code == raw.SQLITE_ROW);
                    Assert.That(code, Is.EqualTo(raw.SQLITE_DONE));
                    return raw.sqlite3_stmt_status(prepared, raw.SQLITE_STMTSTATUS_FULLSCAN_STEP, 0);
                }
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static Cell[][] ReceiptRows(JsonElement rows) =>
        JsonSerializer.Deserialize<Cell[][]>(rows.GetRawText())!.Select(row => row.Select(cell =>
            cell.Type == "text-utf8" ? Cell.From(new UTF8Encoding(false, true).GetString(Convert.FromHexString(cell.Value))) : cell).ToArray()).ToArray();
}
