extern alias Native;

using System.Globalization;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19RowidJoinWorkTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/rowid.test")),
        "native", sourceFileName: "rowid.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19RowidJoinWorkTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(), item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalSearchCountersRetainFullSetupAndBoundedIndexedJoinWork(JsonElement source, JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        var original = Original.Value.Single(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == id);
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            var errors = source.GetProperty("sqlErrors");
            int end = item.GetProperty("endCall").GetInt32();
            for (int i = 0; i < end; i++)
            {
                string sql = source.GetProperty("sqlCalls")[i].GetString()!;
                // Keep the original WAL setup while exercising both durability policies.
                if (i == 0 && mode == Durability.Full)
                    sql = sql.Replace("synchronous=NORMAL", "synchronous=FULL", StringComparison.Ordinal);
                if (errors.TryGetProperty(i.ToString(CultureInfo.InvariantCulture), out var error))
                {
                    Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => M19DeleteLegacyTests.All(native, sql));
                    Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(error.GetString()));
                    Assert.That(Assert.Throws<EngineException>(() => M19DeleteLegacyTests.All(db, sql))!.Message, Is.EqualTo(error.GetString()));
                }
                else
                {
                    var expected = M19DeleteLegacyTests.All(native, sql);
                    var actual = M19DeleteLegacyTests.All(db, sql);
                    if (!sql.TrimStart().StartsWith("EXPLAIN", StringComparison.OrdinalIgnoreCase))
                    {
                        Compare.Rows(ReceiptRows(source.GetProperty("nativeRows")[i]), expected, "ordered", "Original SQL receipt");
                        Compare.Rows(expected, actual, "ordered");
                    }
                }
            }
            const string counters = "SELECT changes(),total_changes(),last_insert_rowid()";
            var exact = new[] { item.GetProperty("expectedCounters").EnumerateArray().Select(v => Cell.From(v.GetInt64())).ToArray() };
            Compare.Rows(exact, Query(native, counters), "ordered");
            Compare.Rows(exact, M19DeleteLegacyTests.All(db, counters), "ordered");
            string tested = item.GetProperty("sql").GetString()!;
            using var statement = db.Prepare(tested).Statement!;
            Run(originalFixture: true);
            Run(originalFixture: true);
            Both("SAVEPOINT s;WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<3047) INSERT INTO t1 SELECT x,x*x FROM n;INSERT INTO t2 SELECT _rowid_,x*y,y*y FROM t1 WHERE x>=1000");
            Run(originalFixture: false);
            Both("ROLLBACK TO s;RELEASE s");
            Run(originalFixture: true);
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            void Run(bool originalFixture)
            {
                int progress = 0;
                db.SetProgressHandler(1, () => { progress++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                var expected = Query(native, tested);
                Compare.Rows(expected, actual, originalFixture ? "ordered" : "multiset");
                if (originalFixture) Compare.Rows(ReceiptRows(item.GetProperty("expectedRows")), actual, "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero, "Original indexed joins retain bounded access");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                Assert.That(progress, Is.LessThanOrEqualTo(200 + 20 * expected.Length), "Actual scan/lookup work, not a fabricated native search counter");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static Cell[][] ReceiptRows(JsonElement rows) =>
        JsonSerializer.Deserialize<Cell[][]>(rows.GetRawText())!.Select(row => row.Select(cell =>
            cell.Type == "text-utf8" ? Cell.From(new UTF8Encoding(false, true).GetString(Convert.FromHexString(cell.Value))) : cell).ToArray()).ToArray();
}
