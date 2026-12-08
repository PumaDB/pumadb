extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CheckLegacyFixtureTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(mode).SetName($"M19Equivalent[check-2.1:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalCheckFixtureRetainsItsConstraintsWithStrictStringSpelling(Durability durability)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        string originalSql = ledger.RootElement.GetProperty("files").EnumerateArray()
            .Single(f => f.GetProperty("owner").GetString()!.EndsWith("/M19CheckLegacyFixtureTests.cs"))
            .GetProperty("cases")[0].GetProperty("sql").GetString()!;
        string strictSql = originalSql.Replace("\"integer\"", "'integer'", StringComparison.Ordinal);
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            for (int phase = 0; phase < 2; phase++)
            {
                using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
                using var original = Open("original", true);
                using var retained = Open("retained", false);
                if (phase == 0)
                {
                    Execute(original, originalSql); Execute(retained, strictSql); db.Execute(strictSql);
                    Both("INSERT INTO t2 VALUES(1,2.2,'three');INSERT INTO t2n VALUES(2,3.3,'four')");
                }
                else Both("INSERT INTO t2 VALUES(NULL,NULL,NULL);INSERT INTO t2 VALUES(NULL,5,3.14159)");
                foreach (var (sql, message) in new[]
                {
                    ("INSERT INTO t2 VALUES(1.1,NULL,NULL)", "CHECK constraint failed: one"),
                    ("INSERT INTO t2n VALUES(NULL,5,NULL)", "CHECK constraint failed: two")
                })
                {
                    Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(original, sql));
                    Assert.That(SQLitePCL.raw.sqlite3_errmsg(original.Handle!).utf8_to_string(), Is.EqualTo(message));
                    Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(retained, sql));
                    Assert.That(SQLitePCL.raw.sqlite3_errmsg(retained.Handle!).utf8_to_string(), Is.EqualTo(message));
                    var error = Assert.Throws<EngineException>(() => db.Execute(sql));
                    Assert.That(error!.Code, Is.EqualTo(ResultCode.ConstraintCheck));
                    Assert.That(error.Message, Is.EqualTo(message));
                }
                foreach (string sql in new[]
                {
                    "SELECT rowid,x,y,z,typeof(x),typeof(y),typeof(z) FROM t2 ORDER BY rowid",
                    "SELECT rowid,x,y,z FROM t2n ORDER BY rowid", "PRAGMA table_xinfo(t2)",
                    "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check"
                })
                {
                    var expected = Query(original, sql);
                    Compare.Rows(expected, Query(retained, sql), "ordered");
                    Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                }
                void Both(string sql) { Execute(original, sql); Execute(retained, sql); db.Execute(sql); }
            }
            NativeConnection Open(string name, bool dqs)
            {
                var native = new NativeConnection("Data Source=" + Path.Combine(folder, name + ".db") + ";Pooling=False");
                native.Open();
                foreach (int option in new[] { 1013, 1014 })
                    Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!, option, dqs ? 1 : 0, out _), Is.Zero);
                Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
                return native;
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
