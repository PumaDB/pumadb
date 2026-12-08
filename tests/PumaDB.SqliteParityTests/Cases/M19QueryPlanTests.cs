extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19QueryPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19QueryPlanTests.cs", StringComparison.Ordinal)))
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!, item.GetProperty("sql").GetString()!,
                item.GetProperty("originalPlan").GetString()!, item.GetProperty("setupSql").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalQueryPlansRetainResultsAndBoundedWork(string id, string sql, string originalPlan, string setup, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-query-plan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            void Both(string text) { db.Execute(text); Execute(native, text); }
            if (setup.Length != 0) Both(setup);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(originalPlan)), id + " original native golden");

            // Every original query executes, including the million-row CTE.
            // Populated companions below expose work that an empty fixture
            // cannot distinguish; they never replace the original schedule.
            Run(sql, id switch { "with3-3.1.2" => 100, "with3-3.1.3" => 900, "with3-5.1" => 16, _ => 0 });
            switch (id)
            {
                case "with3-3.2.2":
                    Both("BEGIN;WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) INSERT INTO w1 SELECT x,x+1 FROM n;INSERT INTO w2 SELECT pk FROM w1;COMMIT");
                    Run(sql, 1);
                    break;
                case "with3-5.1":
                    int managedCalls = 0, nativeCalls = 0;
                    using (db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); }))
                    {
                        native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
                        Run(sql.Replace("VALUES(0)", "VALUES(observe(0))").Replace("SELECT x+1", "SELECT observe(x+1)"), 16);
                        Assert.That(managedCalls, Is.EqualTo(2), "One materialization shared by all four aliases");
                        Assert.That(nativeCalls, Is.EqualTo(managedCalls));
                    }
                    break;
                case "unionall2-3.6":
                    Both("BEGIN;INSERT INTO t4 VALUES('a',1),('b',2),('duplicate',1),('missing',3);" +
                        "INSERT INTO t2 VALUES(1,5),(1,5),(2,5),(2,6),(NULL,5);INSERT INTO t3 VALUES(1,5),(2,5),(NULL,5);" +
                        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t2 SELECT x,7 FROM n;" +
                        "INSERT INTO t3 SELECT a,x FROM t2 WHERE x=7;COMMIT");
                    Run(sql, 8);
                    break;
                case "widetab1-110":
                    Both("BEGIN;INSERT INTO a(pd,bn,vb,bc,cn) VALUES(0,1,'v','left',7),(10,2,NULL,'unmatched',8),(5,1,'v','left',NULL),(11,1,'v','excluded',9);" +
                        "INSERT INTO b(bg,bn,iv) VALUES('match',1,1),('match',1,1),('wrong',1,0);" +
                        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO a(pd,bn,vb,bc,cn) SELECT 100+x,x,'v','outside',x FROM n;" +
                        "INSERT INTO b(bg,bn,iv) SELECT 'outside',bn+10,0 FROM a WHERE pd>100;COMMIT");
                    Run(sql, 2);
                    break;
                case "indexedby-4.2":
                    Both("BEGIN;WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) INSERT INTO t1 SELECT x,'first' FROM n;" +
                        "INSERT INTO t1 VALUES(NULL,'null'),(1,'duplicate');INSERT INTO t2 SELECT a,b FROM t1;COMMIT");
                    Run(sql, 1003);
                    break;
            }
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                db.Query("SELECT changes(),total_changes(),last_insert_rowid()").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));

            void Run(string query, int count)
            {
                var prepared = db.Prepare(query);
                Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok), db.LastError?.Message);
                using var statement = prepared.Statement!;
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                var actual = new List<Cell[]>();
                ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                    actual.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
                Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                Assert.That(actual, Has.Count.EqualTo(count));
                Compare.Rows(Query(native, query), actual.ToArray(), id == "with3-5.1" ? "ordered" : "multiset");
                long scans = statement.GetStatus(StatementStatus.FullScanSteps);
                if (id == "with3-3.1.3")
                {
                    Assert.That(plan, Does.Contain("SEARCH cnt USING AUTOMATIC COVERING INDEX (i=?)"));
                    Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(1_000_000));
                    // Automatic lookup matches are searches; only the 1,000
                    // outer rows contribute to FullScanSteps.
                    Assert.That(scans, Is.EqualTo(1000));
                    Assert.That(statement.GetStatus(StatementStatus.SpillBytes), Is.GreaterThan(0));
                }
                else
                {
                    // The unflattened UNION builds one lookup from the seven
                    // selectively indexed rows, instead of probing both arms
                    // four times. The 4,096 rejected base rows are never read.
                    Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows),
                        Is.EqualTo(id == "unionall2-3.6" && count != 0 ? 7 : 0));
                    switch (id)
                    {
                        case "with3-3.1.2":
                            Assert.That(plan, Does.Contain("SEARCH y1 USING INDEX y1a (a=?)"));
                            Assert.That(scans, Is.LessThanOrEqualTo(1));
                            break;
                        case "with3-3.2.2":
                            Assert.That(plan, Does.Contain("SEARCH w1 USING INTEGER PRIMARY KEY (rowid=?)"));
                            Assert.That(plan, Does.Contain("SEARCH w2 USING INTEGER PRIMARY KEY (rowid=?)"));
                            Assert.That(scans, Is.LessThanOrEqualTo(2));
                            break;
                        // 2+4+8+16 alias visits, plus at most two recursive
                        // input-frame visits in the observer companion.
                        case "with3-5.1": Assert.That(scans, Is.LessThanOrEqualTo(32)); break;
                        case "unionall2-3.6":
                            Assert.That(plan, Does.Contain("SEARCH t2 USING INDEX t2x (x=?)"));
                            Assert.That(plan, Does.Contain("SEARCH t3 USING INDEX t3y (y=?)"));
                            // Only the four outer rows scan. The eight lookup
                            // matches are searches, not full-scan visits.
                            Assert.That(scans, Is.EqualTo(count == 0 ? 0 : 4));
                            break;
                        case "widetab1-110":
                            Assert.That(plan, Does.Contain("SEARCH a USING COVERING INDEX a1 (pd>? AND pd<?)"));
                            Assert.That(plan, Does.Contain("SEARCH b USING COVERING INDEX b1 (bn=? AND iv=?) LEFT-JOIN"));
                            // Only the five derived output rows are scanned
                            // by GROUP BY. Both base-table reads are bounded.
                            Assert.That(scans, Is.EqualTo(count == 0 ? 0 : 5));
                            break;
                        case "indexedby-4.2":
                            Assert.That(plan.Any(p => p.Contains("t1 USING INDEX i1", StringComparison.Ordinal)), Is.True);
                            Assert.That(plan.Count(p => p.StartsWith("SCAN ", StringComparison.Ordinal)), Is.EqualTo(1));
                            Assert.That(plan.Count(p => p.StartsWith("SEARCH ", StringComparison.Ordinal)), Is.EqualTo(1));
                            Assert.That(scans, Is.LessThanOrEqualTo(1002));
                            break;
                    }
                }
                if (id is not ("with3-5.1" or "widetab1-110"))
                    Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
