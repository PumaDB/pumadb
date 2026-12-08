extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SubqueryPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/subquery.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalSubqueryPlansKeepSelectiveAndRecursiveIndexWork(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-subquery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            void Both(string text) { db.Execute(text); Execute(native, text); }
            Both(item.GetProperty("setupSql").GetString()!);
            string sql = item.GetProperty("sql").GetString()!;
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            bool recursive = item.GetProperty("id").GetString() == "subquery-10.4";
            string populate = recursive
                ? "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2112) " +
                  "INSERT INTO blob SELECT 125020+x,x,'uuid'||x FROM n;" +
                  "INSERT INTO delta SELECT rid,CASE WHEN size<=64 THEN rid-1 ELSE 0 END FROM blob"
                : "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                  "INSERT INTO t1 SELECT 'key'||x,CASE WHEN x%64=0 THEN 12345 ELSE 0 END,'value'||x FROM n;" +
                  "INSERT INTO t2 SELECT aa,1 FROM t1;INSERT INTO t2 SELECT aa,2 FROM t1";
            Both("SAVEPOINT populated;" + populate);
            var expected = Query(native, sql);
            Assert.That(expected, Has.Length.EqualTo(recursive ? 64 : 32));
            for (int pass = 0; pass < 2; pass++)
            {
                statement.Reset(); statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                Compare.Rows(expected, Read(statement), "ordered");
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                if (recursive)
                {
                    Assert.That(plan.Any(p => p.Contains("SEARCH blob") && p.Contains("PRIMARY KEY")), Is.True, string.Join("; ", plan));
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(130), "Recursive steps must seek delta_i1, not scan 2112 rows per frontier");
                }
                else
                {
                    Assert.That(plan.Any(p => p.Contains("SEARCH t1") && p.Contains("INDEX x11")), Is.True, string.Join("; ", plan));
                    Assert.That(plan.Any(p => p.Contains("AUTOMATIC COVERING INDEX")), Is.True, string.Join("; ", plan));
                    Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(2048), "Materialize and index v2 once");
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(6000), "Scan grouped input once, never once per outer row");
                }
            }
            Both("ROLLBACK TO populated;RELEASE populated"); statement.Reset();
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            foreach (string check in new[] { "PRAGMA integrity_check", "SELECT changes(),total_changes(),last_insert_rowid()" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }
}
