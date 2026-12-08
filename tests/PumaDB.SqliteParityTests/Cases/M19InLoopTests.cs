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

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19InLoopTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19InLoopTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalInLoopsRetainUniqueAndNullableKeyWork(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-in-loop-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            string setup = item.GetProperty("setupSql").GetString()!;
            string sql = item.GetProperty("sql").GetString()!;
            Both(setup);
            if (item.TryGetProperty("nativeNext", out var next))
            {
                // Reproduce the original root-page/cursor association. A
                // Next on t2 or an ephemeral IN input is not a t1 loop.
                var roots = Query(native, "SELECT rootpage,tbl_name FROM sqlite_schema")
                    .ToDictionary(r => (long)r[0].ToValue()!, r => (string)r[1].ToValue()!);
                var cursors = new Dictionary<long, long>(); int loops = 0;
                foreach (var row in NativeRows(native, "EXPLAIN " + sql, []))
                {
                    string opcode = (string)row[1].ToValue()!;
                    long cursor = (long)row[2].ToValue()!;
                    if (opcode == "OpenRead") cursors[cursor] = (long)row[3].ToValue()!;
                    if (opcode == "Next" && cursors.TryGetValue(cursor, out long root) && roots.GetValueOrDefault(root) == "t1") loops++;
                }
                Assert.That(loops, Is.EqualTo(next.GetInt32()), "Original positive and negative native Next golden");
                Check([]);
                Both("INSERT INTO t1 VALUES(1,1,11),(1,2,12),(1,NULL,13),(1,NULL,14),(NULL,1,15),(NULL,1,16)," +
                    "(2,1,17),(2,2,18),(NULL,NULL,19);" +
                    "INSERT INTO t2 VALUES(1,1,1),(1,2,1),(1,1,1),(NULL,1,NULL),(1,NULL,2),(1,11,11),(1,12,12)");
                // Large irrelevant keys distinguish a bounded index loop
                // from a scan, without reducing the original empty-fixture
                // assertions or the duplicate/NULL companions.
                Both("WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<3047) " +
                    "INSERT INTO t1 SELECT x,x,x FROM n");
                using var prepared = db.Prepare(sql).Statement!;
                for (int variant = 0; variant < 4; variant++)
                {
                    long?[] bindings = Enumerable.Range(0, prepared.ParameterCount)
                        .Select(i => variant == 0 || variant == 3 && i == 0 ? (long?)null : variant == 2 && i != 0 ? 2L : 1L).ToArray();
                    for (int i = 0; i < bindings.Length; i++)
                        if (bindings[i] is { } value) prepared.Bind(i + 1, value); else prepared.BindNull(i + 1);
                    Compare.Rows(NativeRows(native, sql, bindings), Read(prepared), "multiset");
                    bool scan = item.GetProperty("id").GetString() == "in7-1.1.8";
                    long work = prepared.GetStatus(StatementStatus.FullScanSteps, reset: true);
                    Assert.That(work, scan ? Is.GreaterThanOrEqualTo(2057) : Is.LessThan(50), "Actual full-scan work with irrelevant keys");
                    Assert.That(prepared.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                    prepared.Reset();
                }
            }
            else
            {
                string nativePattern = item.GetProperty("nativePlan").GetString()!;
                Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Has.Some.StartsWith(nativePattern));
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "multiset");
                    Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.StartsWith("SEARCH t1 USING INDEX i1"));
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThanOrEqualTo(3));
                    statement.Reset();
                }
            }
            CheckIntegrity();
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(long?[] bindings)
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(NativeRows(native, sql, bindings), Read(statement), "multiset");
            }
            void CheckIntegrity() => Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check")
                .Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static Cell[][] NativeRows(NativeConnection db, string sql, long?[] bindings)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.EqualTo(raw.SQLITE_OK));
        using (statement)
        {
            for (int i = 0; i < bindings.Length; i++)
                Assert.That(bindings[i] is { } value ? raw.sqlite3_bind_int64(statement, i + 1, value)
                    : raw.sqlite3_bind_null(statement, i + 1), Is.EqualTo(raw.SQLITE_OK));
            var rows = new List<Cell[]>(); int code;
            while ((code = raw.sqlite3_step(statement)) == raw.SQLITE_ROW)
            {
                var row = new Cell[raw.sqlite3_column_count(statement)];
                for (int i = 0; i < row.Length; i++) row[i] = Cell.From(raw.sqlite3_column_type(statement, i) switch
                {
                    raw.SQLITE_NULL => null,
                    raw.SQLITE_INTEGER => (object)raw.sqlite3_column_int64(statement, i),
                    raw.SQLITE_FLOAT => raw.sqlite3_column_double(statement, i),
                    raw.SQLITE_TEXT => raw.sqlite3_column_text(statement, i).utf8_to_string(),
                    _ => raw.sqlite3_column_blob(statement, i).ToArray()
                });
                rows.Add(row);
            }
            Assert.That(code, Is.EqualTo(raw.SQLITE_DONE));
            return rows.ToArray();
        }
    }
}
