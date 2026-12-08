extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19EqpOriginalTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/eqp.test")), "native", sourceFileName: "eqp.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19EqpOriginalTests.cs", StringComparison.Ordinal));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalGraphsKeepCompleteSqlRowsOrderingAndActualWork(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        string sql = item.GetProperty("sql").GetString()!;
        var originals = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(originals, Has.Length.EqualTo(64));
        Assert.That(originals.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        Assert.That(originals.Count(e => e.GetProperty("id").GetString() == id), Is.EqualTo(1));

        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            foreach (var call in item.GetProperty("setupSqlCalls").EnumerateArray())
                Both(call.GetString()!.Replace("synchronous=NORMAL", "synchronous=" + mode, StringComparison.Ordinal));
            if (id == "eqp-9.1") db.DisableTestOptimizations(Database.TestOptimizations.OrderBySubquery);
            // The original native Tcl schedule independently checks the exact
            // optimizer-off graph, then re-enables it and closes/reopens where
            // specified. Other graphs also verify the captured setup here.
            if (id != "eqp-9.1")
                Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            Check(populated: false);

            using var clock = db.RegisterScalar("julianday", 1, (context, arguments) =>
            {
                Assert.That(arguments[0].GetText(), Is.EqualTo("now"));
                context.SetResult(SqlValue.FromReal(2451545));
            });
            native.CreateFunction("julianday", (string value) =>
            {
                Assert.That(value, Is.EqualTo("now"));
                return 2451545.0;
            });
            Both("SAVEPOINT populated");
            Populate();
            Check(populated: true);
            Both("ROLLBACK TO populated;RELEASE populated");
            Check(populated: false);
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                M19DeleteLegacyTests.All(db, "SELECT changes(),total_changes(),last_insert_rowid()"), "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            void Both(string text) { Execute(native, text); db.Execute(text); }

            void Populate()
            {
                const string rows = "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<64) ";
                if (id.StartsWith("eqp-9.", StringComparison.Ordinal))
                {
                    Both("WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<132) " +
                        "INSERT INTO forumpost SELECT i,(i-1)/3+1,CASE WHEN i%3=1 THEN NULL ELSE i-1 END,0,2451000.0+i FROM n;" +
                        "INSERT INTO private SELECT fpid FROM forumpost WHERE fpid%13=0;" +
                        "INSERT INTO blob(rid,size,uuid) SELECT fpid,0,printf('%040d',fpid) FROM forumpost;" +
                        "INSERT INTO event(objid,mtime,comment) SELECT fpid,fmtime,'row:payload-'||fpid FROM forumpost");
                }
                else if (id.StartsWith("eqp-8.", StringComparison.Ordinal))
                {
                    Both(rows + "INSERT INTO t1 SELECT i,i,i%5 FROM n;" +
                        rows + "INSERT INTO t2 SELECT i,i,i%5 FROM n");
                }
                else
                {
                    // Distinct x/a and y/b keep LIMIT boundary membership
                    // deterministic. NULL and duplicate projections are added
                    // without making the ordered LIMIT boundary ambiguous.
                    Both(rows + "INSERT INTO t1 SELECT i,65-i,printf('r%03d',i) FROM n;" +
                        rows + "INSERT INTO t2 SELECT i,65-i,printf('r%03d',i) FROM n");
                    if (id.StartsWith("eqp-1.", StringComparison.Ordinal))
                    {
                        Both(rows + "INSERT INTO t3 SELECT i,65-i,printf('r%03d',i) FROM n;INSERT INTO t3 VALUES(NULL,NULL,NULL),(1,64,'r001')");
                        if (id == "eqp-1.9") Both("DELETE FROM t3 WHERE a=1");
                    }
                    else if (!id.StartsWith("eqp-3.2.", StringComparison.Ordinal))
                    {
                        Both("INSERT INTO t1 VALUES(NULL,NULL,NULL),(1,64,'r001');INSERT INTO t2 VALUES(NULL,NULL,NULL),(1,64,'r001')");
                        if (id == "eqp-3.1.3") Both("DELETE FROM t1 WHERE x IS NULL");
                        if (id == "eqp-3.1.4") Both("DELETE FROM t2 WHERE x IS NULL");
                        if (id == "eqp-3.3.2") Both("INSERT INTO t2 VALUES(1000,64,'correlated-match')");
                        if (id.StartsWith("eqp-4.", StringComparison.Ordinal))
                            Both("INSERT INTO t1 VALUES(1001,-1,'left');INSERT INTO t2 VALUES(1002,-2,'right')");
                    }
                }
            }

            void Check(bool populated)
            {
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                Assert.That(statement.GetQueryPlan(), Is.Not.Empty, "The original query must expose its actual access plan");
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    long work = 0;
                    db.SetProgressHandler(1, () => { work++; return false; });
                    Cell[][] actual;
                    try { actual = Read(statement); }
                    finally { db.SetProgressHandler(0, null); }
                    var expected = Query(native, sql);
                    CompareOrderGroups(expected, actual, OrderColumn(id, sql));
                    long scans = statement.GetStatus(StatementStatus.FullScanSteps, true);
                    long sorts = statement.GetStatus(StatementStatus.Sorts, true);
                    if (populated)
                    {
                        Assert.That(actual, Is.Not.Empty, "A populated execution must expose the query's real work");
                        if (id.StartsWith("eqp-7.", StringComparison.Ordinal) || id is "eqp-8.1.3" or "eqp-8.2.4")
                        {
                            Assert.That(scans, Is.Zero, "Fast count must not visit every row");
                            Assert.That(work, Is.LessThan(16));
                        }
                        else if (id is "eqp-2.3.1" or "eqp-2.3.2")
                        {
                            // A global endpoint counts its one visited entry;
                            // native FULLSCAN_STEP counts advances after it.
                            Assert.That(scans, Is.LessThanOrEqualTo(1), "MIN/MAX must use the index endpoint");
                            Assert.That(work, Is.LessThan(32));
                        }
                        else if (id is "eqp-3.1.1" or "eqp-3.1.2" or "eqp-3.1.3" or "eqp-3.1.4" or "eqp-3.3.1" or "eqp-3.3.3")
                            Assert.That(work, Is.LessThan(66*12), "Uncorrelated inputs must be shared and EXISTS must stop at its first match");
                        else if (id.StartsWith("eqp-4.", StringComparison.Ordinal))
                            Assert.That(work, Is.LessThan(66*20), "Compound arms must be traversed linearly");
                        else if (id.StartsWith("eqp-9.", StringComparison.Ordinal))
                        {
                            Assert.That(actual, Has.Length.EqualTo(26), "Retain the original LIMIT 26 OFFSET 5 population");
                            Assert.That(work, Is.LessThan(132*30), "Grouped indexed correlation must not scan all posts for each thread");
                            Assert.That(sorts, Is.LessThanOrEqualTo(id == "eqp-9.1" ? 2 : 1));
                        }
                        else Assert.That(work, Is.LessThan(66*66*4));
                        if (id.StartsWith("eqp-3.2.", StringComparison.Ordinal))
                            Assert.That(sorts, Is.LessThanOrEqualTo(id == "eqp-3.2.3" ? 1 : 2));
                        if (id == "eqp-2.2.6") Assert.That(sorts, Is.Zero, "Ordered DISTINCT join must reuse the index order: " +
                            string.Join(" | ", statement.GetQueryPlan().Select(p => p.Detail)));
                    }
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    private static int OrderColumn(string id, string sql)
    {
        if (id == "eqp-3.2.2") return 4;
        if (id == "eqp-3.2.1") return 1;
        if (id == "eqp-3.2.3" || id == "eqp-2.2.6" || id.StartsWith("eqp-9.", StringComparison.Ordinal)) return 0;
        if (id.StartsWith("eqp-4.", StringComparison.Ordinal) && sql.Contains("ORDER BY", StringComparison.Ordinal))
            return id.StartsWith("eqp-4.1.", StringComparison.Ordinal) ? 1 : 0;
        return -1;
    }

    private static void CompareOrderGroups(Cell[][] expected, Cell[][] actual, int column)
    {
        if (column < 0) { Compare.Rows(expected, actual, "multiset"); return; }
        static List<(Cell Key, Cell[][] Rows)> Groups(Cell[][] rows, int index)
        {
            var result = new List<(Cell, Cell[][])>();
            for (int first = 0; first < rows.Length;)
            {
                int end = first + 1;
                while (end < rows.Length && rows[end][index] == rows[first][index]) end++;
                result.Add((rows[first][index], rows[first..end])); first = end;
            }
            return result;
        }
        var left = Groups(expected, column); var right = Groups(actual, column);
        Assert.That(right.Select(g => g.Key), Is.EqualTo(left.Select(g => g.Key)), "ORDER BY groups");
        for (int i = 0; i < left.Count; i++) Compare.Rows(left[i].Rows, right[i].Rows, "multiset", "Rows within an unspecified tie");
    }
}
