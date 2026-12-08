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

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19SearchCounterTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19SearchCounterTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalThirtyThousandRowSearchesKeepBoundedIndexAndFullScanWork(JsonElement item, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-search-counter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode, PageSize = 1024 } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            Both("CREATE TABLE tbl2(f1 int,f2 int,f3 int);BEGIN");
            // Keep every original (i,2*i,3*i), including the 30,000th row.
            // The Tcl replay separately retains both original insertion loops.
            using (var insert = db.Prepare("INSERT INTO tbl2 VALUES(?1,?2,?3)").Statement!)
            {
                Assert.That(raw.sqlite3_prepare_v2(native.Handle!, "INSERT INTO tbl2 VALUES(?1,?2,?3)", out var ns), Is.Zero);
                using (ns)
                for (long i = 1; i <= 30000; i++)
                {
                    insert.Bind(1, i); insert.Bind(2, i * 2); insert.Bind(3, i * 3);
                    Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset();
                    raw.sqlite3_bind_int64(ns, 1, i); raw.sqlite3_bind_int64(ns, 2, i * 2); raw.sqlite3_bind_int64(ns, 3, i * 3);
                    Assert.That(raw.sqlite3_step(ns), Is.EqualTo(raw.SQLITE_DONE)); raw.sqlite3_reset(ns);
                }
            }
            Both("COMMIT;CREATE INDEX idx1 ON tbl2(f2)");
            bool indexed = item.GetProperty("id").GetString() != "select2-3.3";
            if (!indexed) Both("DROP INDEX idx1");
            string sql = item.GetProperty("sql").GetString()!;
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                var expected = Query(native, sql);
                Assert.That(expected.Length, Is.EqualTo(1));
                Assert.That(expected[0][0].ToValue(), Is.EqualTo(indexed ? 500L : 1000L));
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.EqualTo(indexed ? 0 : 30000));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.SpillBytes, reset: true), Is.Zero);
                // sqlite_search_count includes seek/next VM operations. The
                // public scan counter instead counts advances (native N-1)
                // or visits (managed N); preserve that documented difference.
                Assert.That(raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns), Is.Zero);
                using (ns)
                {
                    Assert.That(raw.sqlite3_step(ns), Is.EqualTo(raw.SQLITE_ROW));
                    Assert.That(raw.sqlite3_step(ns), Is.EqualTo(raw.SQLITE_DONE));
                    Assert.That(raw.sqlite3_stmt_status(ns, raw.SQLITE_STMTSTATUS_FULLSCAN_STEP, 0), Is.EqualTo(indexed ? 0 : 29999));
                    Assert.That(raw.sqlite3_stmt_status(ns, raw.SQLITE_STMTSTATUS_SORT, 0), Is.Zero);
                }
                statement.Reset();
            }
            // Reprepare the same SQL after its access path changes. Neither
            // an empty result nor a stale reported plan can certify the work.
            Both(indexed ? "DROP INDEX idx1" : "CREATE INDEX idx1 ON tbl2(f2)");
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(indexed ? 30000 : 0));
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        }
        finally { Directory.Delete(folder, true); }
    }
}
