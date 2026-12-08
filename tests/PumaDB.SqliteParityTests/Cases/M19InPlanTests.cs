extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Vm;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19InPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19InPlanTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalInProgramsRetainResultsAndBoundedWork(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-in-plan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            string id = item.GetProperty("id").GetString()!, sql = item.GetProperty("sql").GetString()!;
            Both(item.GetProperty("setupSql").GetString()!);
            if (item.TryGetProperty("nativeGraph", out var graph))
                Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(graph.GetString()!)));
            else
                Assert.That(Query(native, "EXPLAIN " + sql).Any(r => r[1].ToValue() as string == item.GetProperty("nativeOpcode").GetString()),
                    Is.EqualTo(item.GetProperty("nativePresent").GetBoolean()), "Original native positive/negative opcode golden");
            Check();
            if (id.StartsWith("in4-3.", StringComparison.Ordinal))
            {
                Both("INSERT INTO t3 VALUES(NULL,7,7),(10,11,12),(20,NULL,20)");
                Check();
            }
            else if (id == "in4-9.1")
            {
                Both("WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<63) INSERT INTO sub_nodes SELECT x FROM n;" +
                    "INSERT INTO edge SELECT node_id,node_id FROM sub_nodes;INSERT INTO edge SELECT node_id,node_id+2048 FROM sub_nodes");
                Check();
                Assert.That(db.Query(sql)[0][0].Integer, Is.EqualTo(64));
                Both("INSERT INTO edge VALUES(1,1);DELETE FROM sub_nodes WHERE node_id=2");
                Check();
                Assert.That(db.Query(sql)[0][0].Integer, Is.EqualTo(64));
            }
            else
            {
                Both("WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<9191) " +
                    "INSERT INTO t1 SELECT 'tail',x,'tail',7 FROM n");
                Check();
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check")
                .Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");

            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check()
            {
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    int ticks = 0, materialized = 0;
                    db.SetProgressHandler(1, () =>
                    {
                        ticks++;
                        if (db.QueryContext is { } context) materialized = Math.Max(materialized,
                            context.InSources.Count + context.InSets.Values.Count(s => s is ExpressionRuntime.InSet));
                        return false;
                    });
                    Cell[][] actual;
                    try { actual = Read(statement); }
                    finally { db.SetProgressHandler(0, null); }
                    Compare.Rows(Query(native, sql), actual, "multiset");
                    long scans = statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                    if (id == "in4-9.1")
                    {
                        var outer = statement.GetQueryPlan().Single(p => p.Detail.StartsWith("SEARCH edge", StringComparison.Ordinal));
                        Assert.That(outer.Detail, Does.Contain("COVERING INDEX"));
                        Assert.That(outer.Detail.Count(c => c == '='), Is.EqualTo(1), "Do not form two independent IN-key products");
                        Assert.That(materialized, Is.Zero, "Both existing rowid sources remain direct");
                        Assert.That(scans, Is.Zero); Assert.That(ticks, Is.LessThan(500));
                    }
                    else if (id == "in4-11.2")
                    {
                        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.StartsWith("SEARCH t1 USING INDEX t1abc"));
                        Assert.That(scans, Is.LessThanOrEqualTo(2)); Assert.That(ticks, Is.LessThan(30));
                    }
                    else
                    {
                        // The one-/three-element NOT IN controls use a
                        // bounded literal comparison loop. The positive IN
                        // case drives indexed keys and preserves duplicate x.
                        Assert.That(scans, id == "in4-3.42" ? Is.Zero : Is.LessThanOrEqualTo(5));
                        Assert.That(ticks, Is.LessThan(30));
                    }
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                    Assert.That(statement.GetStatus(StatementStatus.SpillBytes, reset: true), Is.Zero);
                    statement.Reset();
                }
            }
        }
        finally { Directory.Delete(folder, recursive: true); }
    }
}
