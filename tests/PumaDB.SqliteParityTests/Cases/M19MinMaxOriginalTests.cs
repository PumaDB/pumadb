extern alias Native;

using System.Security.Cryptography;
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
internal sealed class M19MinMaxOriginalTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/minmax.test")),
        "native", sourceFileName: "minmax.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        var source = Source();
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source, item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    private static JsonElement Source()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19MinMaxOriginalTests.cs", StringComparison.Ordinal)).Clone();
    }

    [Test]
    public void CompleteOriginalPopulationAndSqlTimelineRemainOwned()
    {
        var source = Source();
        var originals = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        var cases = source.GetProperty("cases").EnumerateArray().ToArray();
        Assert.That(originals, Has.Length.EqualTo(109));
        Assert.That(cases, Has.Length.EqualTo(originals.Length));
        for (int i = 0; i < cases.Length; i++) CheckOriginal(cases[i], originals[i]);
        var sql = Original.Value.Where(e => e.GetProperty("kind").GetString() == "sql-start").ToArray();
        Assert.That(source.GetProperty("sqlCalls").GetArrayLength(), Is.EqualTo(sql.Length));
        for (int i = 0; i < sql.Length; i++)
        {
            using var detail = JsonDocument.Parse(sql[i].GetProperty("detail").GetString()!);
            Assert.That(source.GetProperty("sqlCalls")[i].GetString(), Is.EqualTo(detail.RootElement.GetProperty("sql").GetString()));
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void CompleteOriginalMinMaxCaseRetainsItsFixtureResultsAndWork(JsonElement source, JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        int occurrence = item.GetProperty("occurrence").GetInt32();
        var original = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == id)
            .ElementAt(occurrence - 1);
        CheckOriginal(item, original);
        WithDatabases(mode, (db, native) =>
        {
            int end = item.GetProperty("endCall").GetInt32();
            // reset_db starts a new, independently owned fixture at calls
            // 1, 83 and 100. Never replay later schemas over earlier tables.
            for (int i = item.GetProperty("startCall").GetInt32() - 1; i < end; i++)
            {
                string sql = source.GetProperty("sqlCalls")[i].GetString()!;
                if (mode == Durability.Full) sql = sql.Replace("synchronous=NORMAL", "synchronous=FULL", StringComparison.Ordinal);
                var expected = ReceiptRows(source.GetProperty("nativeRows")[i]);
                Compare.Rows(expected, M19DeleteLegacyTests.All(native, sql), "ordered", "Original native call " + (i + 1));
                Compare.Rows(expected, M19DeleteLegacyTests.All(db, sql), "ordered", "Managed call " + (i + 1));
                var counters = source.GetProperty("nativeCounters")[i];
                Assert.That(new[] { db.Changes, db.TotalChanges, db.LastInsertRowId },
                    Is.EqualTo(counters.EnumerateArray().Select(v => v.GetInt64())));
            }
            if (item.TryGetProperty("counter", out var counter))
            {
                string sql = source.GetProperty("sqlCalls")[end - 1].GetString()!;
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.EqualTo(counter.GetProperty("managedFullScanSteps").GetInt64()));
                    Assert.That(NativeWork(sql), Is.EqualTo(counter.GetProperty("nativeFullScanSteps").GetInt32()));
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            if (item.TryGetProperty("workComparison", out var comparison))
            {
                string left = source.GetProperty("sqlCalls")[end - 2].GetString()!;
                string right = source.GetProperty("sqlCalls")[end - 1].GetString()!;
                bool optimized = comparison.GetString() == "<";
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    long first = Work(left), second = Work(right);
                    Assert.That(first, optimized ? Is.LessThan(second) : Is.EqualTo(second),
                        "Actual progress work must retain the original endpoint-versus-scan distinction");
                    Assert.That(first, Is.Positive);
                }
                if (optimized)
                {
                    Both("SAVEPOINT unindexed;DROP INDEX i1");
                    long first = Work(left), second = Work(right);
                    Assert.That(first, Is.EqualTo(second), "Removing the index must remove the endpoint advantage");
                    Both("ROLLBACK TO unindexed;RELEASE unindexed");
                    Assert.That(Work(left), Is.LessThan(Work(right)));
                }
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            long Work(string sql)
            {
                using var statement = db.Prepare(sql).Statement!;
                long work = 0;
                var expected = Query(native, sql);
                db.SetProgressHandler(1, () => { work++; return false; });
                try { Compare.Rows(expected, Read(statement), "ordered"); }
                finally { db.SetProgressHandler(0, null); }
                Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
                return work;
            }
            int NativeWork(string sql)
            {
                Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var statement), Is.Zero);
                using (statement)
                {
                    int code; do { code = raw.sqlite3_step(statement); } while (code == raw.SQLITE_ROW);
                    Assert.That(code, Is.EqualTo(raw.SQLITE_DONE));
                    return raw.sqlite3_stmt_status(statement, raw.SQLITE_STMTSTATUS_FULLSCAN_STEP, 0);
                }
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static void CheckOriginal(JsonElement item, JsonElement original)
    {
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        Assert.That(original.GetProperty("id").GetString(), Is.EqualTo(item.GetProperty("id").GetString()));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        string command = detail.RootElement.GetProperty("command").GetString()!;
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(command))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
    }

    private static Cell[][] ReceiptRows(JsonElement rows) =>
        JsonSerializer.Deserialize<Cell[][]>(rows.GetRawText())!.Select(row => row.Select(cell =>
            cell.Type == "text-utf8" ? Cell.From(new UTF8Encoding(false, true).GetString(Convert.FromHexString(cell.Value))) : cell).ToArray()).ToArray();
}
