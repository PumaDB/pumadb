extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19FtsJoinFixtureTests
{
    [TestCase("orderby7-1.0", Durability.Normal, TestName = "M19Equivalent[orderby7-1.0:Normal]")]
    [TestCase("orderby7-1.0", Durability.Full, TestName = "M19Equivalent[orderby7-1.0:Full]")]
    [TestCase("orderby7-1.1", Durability.Normal, TestName = "M19Equivalent[orderby7-1.1:Normal]")]
    [TestCase("orderby7-1.1", Durability.Full, TestName = "M19Equivalent[orderby7-1.1:Full]")]
    [TestCase("orderby7-1.2", Durability.Normal, TestName = "M19Equivalent[orderby7-1.2:Normal]")]
    [TestCase("orderby7-1.2", Durability.Full, TestName = "M19Equivalent[orderby7-1.2:Full]")]
    [TestCase("orderby7-1.3", Durability.Normal, TestName = "M19Equivalent[orderby7-1.3:Normal]")]
    [TestCase("orderby7-1.3", Durability.Full, TestName = "M19Equivalent[orderby7-1.3:Full]")]
    [TestCase("orderby7-1.4", Durability.Normal, TestName = "M19Equivalent[orderby7-1.4:Normal]")]
    [TestCase("orderby7-1.4", Durability.Full, TestName = "M19Equivalent[orderby7-1.4:Full]")]
    [TestCase("orderby7-1.5", Durability.Normal, TestName = "M19Equivalent[orderby7-1.5:Normal]")]
    [TestCase("orderby7-1.5", Durability.Full, TestName = "M19Equivalent[orderby7-1.5:Full]")]
    [TestCase("orderby7-1.6", Durability.Normal, TestName = "M19Equivalent[orderby7-1.6:Normal]")]
    [TestCase("orderby7-1.6", Durability.Full, TestName = "M19Equivalent[orderby7-1.6:Full]")]
    [TestCase("orderby7-2.1", Durability.Normal, TestName = "M19Equivalent[orderby7-2.1:Normal]")]
    [TestCase("orderby7-2.1", Durability.Full, TestName = "M19Equivalent[orderby7-2.1:Full]")]
    [TestCase("orderby7-2.2", Durability.Normal, TestName = "M19Equivalent[orderby7-2.2:Normal]")]
    [TestCase("orderby7-2.2", Durability.Full, TestName = "M19Equivalent[orderby7-2.2:Full]")]
    [TestCase("orderby7-2.3", Durability.Normal, TestName = "M19Equivalent[orderby7-2.3:Normal]")]
    [TestCase("orderby7-2.3", Durability.Full, TestName = "M19Equivalent[orderby7-2.3:Full]")]
    public void RetainedFts4FixturePreservesEveryOriginalJoinAndDistinctResult(string assertion, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-fts-join-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
                "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
            var source = ledger.RootElement.GetProperty("files").EnumerateArray()
                .Single(f => f.GetProperty("path").GetString() == "test/orderby7.test");
            var schedule = source.GetProperty("schedule").EnumerateArray().ToArray();
            Assert.That(schedule.Any(item => item.GetProperty("id").GetString() == assertion), Is.True);
            using var original = Open("original");
            using var native = Open("retained");
            using var db = Database.Open(Path.Combine(folder, "managed.db"),
                new() { Storage = new() { Durability = durability, PageSize = 1024 } });
            string setup = schedule[0].GetProperty("sql").GetString()!;
            Execute(original, setup);
            string retained = setup.Replace("USING fts3(content TEXT)", "USING fts4(content TEXT)", StringComparison.Ordinal);
            Assert.That(retained, Is.Not.EqualTo(setup));
            Execute(native, retained); db.Execute(retained);
            CheckOriginalCounters(schedule[0]);
            CheckCounters();
            foreach (var item in schedule.Skip(1))
            {
                string sql = item.GetProperty("sql").GetString()!;
                var golden = item.GetProperty("rows").Deserialize<Cell[][]>()!;
                Compare.Rows(golden, Query(original, sql), "ordered", "Original native golden: " + item.GetProperty("id").GetString());
                CheckOriginalCounters(item);
                Compare.Rows(golden, Query(native, sql), "ordered", "Retained native FTS4 golden");
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(golden, M19CteMaterializationPlanTests.Read(statement), "ordered");
                statement.Reset();
                Compare.Rows(golden, M19CteMaterializationPlanTests.Read(statement), "ordered");
                CheckCounters();
            }
            foreach (string sql in new[] { "SELECT rowid,content FROM fts ORDER BY rowid", "SELECT x,y FROM t1 ORDER BY x", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");

            void CheckCounters()
            {
                const string sql = "SELECT changes(),total_changes(),last_insert_rowid()";
                // Physical shadow-write counts reflect each module's storage work.
                // Preserve both exact histories and the common public counters.
                Compare.Rows([[Cell.From(6L), Cell.From(35L), Cell.From(6L)]], Query(native, sql), "ordered");
                Compare.Rows([[Cell.From(6L), Cell.From(29L), Cell.From(6L)]], db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            void CheckOriginalCounters(JsonElement item)
            {
                Cell[][] expected = [item.GetProperty("counters").EnumerateArray().Select(v => Cell.From(v.GetInt64())).ToArray()];
                Compare.Rows(expected, Query(original, "SELECT changes(),total_changes(),last_insert_rowid()"), "ordered", "Original FTS3 counters");
            }
            NativeConnection Open(string name)
            {
                var connection = new NativeConnection("Data Source=" + Path.Combine(folder, name + ".db") + ";Pooling=False");
                connection.Open();
                Execute(connection, "PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
                return connection;
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
