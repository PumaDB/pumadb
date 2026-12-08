using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19WhereCounterTests
{
    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19WhereCounterTests.cs", StringComparison.Ordinal)).Clone();
    });
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/where.test")),
        "native", sourceFileName: "where.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalSearchesRetainBoundedWorkAndFullScanControls(JsonElement item, Durability mode)
    {
        var original = Original.Value.Single(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            int end = item.GetProperty("endCall").GetInt32();
            for (int i = 0; i < end; i++)
            {
                string sql = Source.Value.GetProperty("sqlCalls")[i].GetString()!
                    .Replace("synchronous=NORMAL", "synchronous=" + mode, StringComparison.Ordinal);
                var expected = M19DeleteLegacyTests.All(native, sql);
                var actual = M19DeleteLegacyTests.All(db, sql);
                if (!sql.TrimStart().StartsWith("EXPLAIN", StringComparison.OrdinalIgnoreCase))
                {
                    Compare.Rows(Rows(Source.Value.GetProperty("nativeRows")[i]), expected, "ordered");
                    Compare.Rows(expected, actual, sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) ? "ordered" : "multiset");
                }
            }
            string tested = item.GetProperty("sql").GetString()!;
            using var statement = db.Prepare(tested).Statement!;
            Check(false); Check(false);
            Both("SAVEPOINT growth;WITH RECURSIVE n(x) AS(VALUES(1001) UNION ALL SELECT x+1 FROM n WHERE x<5096) INSERT INTO t1 SELECT x,NULL,NULL FROM n");
            Check(true);
            Both("ROLLBACK TO growth;RELEASE growth");
            Check(false);
            foreach (string sql in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");

            void Check(bool grown)
            {
                var expected = Query(native, tested);
                string order = tested.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase) ? "ordered" : "multiset";
                if (!grown) Compare.Rows(Rows(item.GetProperty("expectedRows")), expected, order, "Original typed rows");
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, actual, order);
                long scans = statement.GetStatus(StatementStatus.FullScanSteps, true);
                long nativeSearch = item.GetProperty("nativeSearchCount").GetInt64();
                bool fullScan = item.GetProperty("scanControl").GetBoolean();
                Assert.That(work, Is.LessThanOrEqualTo(fullScan ? 32 + 6 * (grown ? 4196 : 100) : 32 + 4 * (nativeSearch + expected.Length)),
                    "Actual loop/lookup progress must retain the original bounded access or linear scan");
                if (!fullScan) Assert.That(scans, Is.LessThanOrEqualTo(nativeSearch == 0 ? 1 : 0));
                if (item.GetProperty("id").GetString() == "where-1.1.5")
                {
                    Assert.That(scans, Is.EqualTo(grown ? 4196 : 100));
                    Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, tested, out var ns), Is.Zero);
                    using (ns)
                    {
                        int rc; while ((rc = SQLitePCL.raw.sqlite3_step(ns)) == 100) { }
                        Assert.That(rc, Is.EqualTo(101));
                        Assert.That(SQLitePCL.raw.sqlite3_stmt_status(ns, 1, 0), Is.EqualTo(grown ? 4195 : 99));
                    }
                }
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static Cell[][] Rows(JsonElement rows) => JsonSerializer.Deserialize<Cell[][]>(rows.GetRawText())!
        .Select(row => row.Select(c => c.Type == "text-utf8" ? Cell.From(Encoding.UTF8.GetString(Convert.FromHexString(c.Value))) : c).ToArray()).ToArray();
}
