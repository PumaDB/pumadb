extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OuterJoinWorkTests
{
    [TestCase(Durability.Normal, TestName = "M19Equivalent[join8-7020:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[join8-7020:Full]")]
    public void OriginalBloomPlanRetainsIndexedProbesAndOuterJoinRows(Durability durability)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19OuterJoinWorkTests.cs", StringComparison.Ordinal));
        string setup = source.GetProperty("setupSql").GetString()!;
        string sql = source.GetProperty("cases")[0].GetProperty("sql").GetString()!;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-outer-join-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var db = Database.Open(Path.Combine(directory, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(directory, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            Both(setup);
            string nativePlan = string.Join('\n', Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()));
            Assert.That(nativePlan, Does.Match("(?s)BLOOM FILTER ON t2.*BLOOM FILTER ON t3"), "Original native regex golden");
            Cell N = Cell.From(null);
            Cell I(long value) => Cell.From(value);
            Cell[][] expected = [
                [I(6),I(106),I(206),I(306),I(106),I(6),I(206),I(6),N,N],
                [N,N,N,N,N,N,I(200),I(0),N,N], [N,N,N,N,N,N,I(203),I(3),N,N],
                [N,N,N,N,N,N,I(209),I(9),N,N], [N,N,N,N,N,N,N,N,I(300),I(0)],
                [N,N,N,N,N,N,N,N,I(305),I(5)], [N,N,N,N,N,N,N,N,I(310),I(10)]
            ];
            Compare.Rows(expected, Query(native, sql), "ordered");
            Run(sql, verifyAccess: true);

            // These rows miss t2. Indexed probes must avoid repeatedly
            // scanning its input; Bloom filters are a separate native strategy.
            Both("WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<2023) " +
                "INSERT INTO t1 SELECT x,x+100,x+200,x+300 FROM n");
            long indexed = Run(sql, verifyAccess: true);
            Both("PRAGMA automatic_index=OFF");
            long scanned = Run(sql.Replace("INNER JOIN t2 ON", "INNER JOIN t2 NOT INDEXED ON", StringComparison.Ordinal), verifyAccess: false);
            Assert.That(indexed, Is.InRange(1024, 1200), "One outer population plus bounded unmatched-right passes");
            Assert.That(scanned, Is.GreaterThan(indexed * 3), "The nonindexed control must expose repeated child scans");

            void Both(string command) { Execute(native, command); db.Execute(command); }
            long Run(string query, bool verifyAccess)
            {
                using var statement = db.Prepare(query).Statement!;
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                if (verifyAccess)
                {
                    Assert.That(plan, Does.Contain("MATERIALIZE t0"));
                    Assert.That(plan, Does.Contain("SEARCH t2 USING INDEX t2b (b=?)"));
                    Assert.That(plan, Does.Contain("SEARCH t3 USING INDEX t3c (c=?)"));
                    Assert.That(plan, Does.Contain("SEARCH t4 USING INDEX t4d (d=?)"));
                }
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    if (repeat != 0) { Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok)); statement.GetStatus(StatementStatus.FullScanSteps, true); }
                    Compare.Rows(expected, Read(statement), "ordered");
                    Compare.Rows(expected, Query(native, query), "ordered");
                }
                return statement.GetStatus(StatementStatus.FullScanSteps);
            }
        }
        finally { Directory.Delete(directory, true); }
    }
}
