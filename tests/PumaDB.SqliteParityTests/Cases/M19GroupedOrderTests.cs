extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19GroupedOrderTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Name, string Sql, bool ExtraSort)[] cases =
        [
            ("table", "SELECT a,count(*),sum(v) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a ORDER BY a", false),
            ("prefix", "SELECT a,b,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a,b ORDER BY a", true),
            ("nonprojected", "SELECT sum(v) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a ORDER BY a", false),
            ("json", "SELECT json_extract(j,'$.x'),count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY json_extract(j,'$.x') ORDER BY json_extract(j,'$.x')", false),
            ("nocase", "SELECT b,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY b COLLATE nocase ORDER BY b COLLATE nocase", false),
            ("index", "SELECT a,count(*) FROM t INDEXED BY ia WHERE id>=?1 GROUP BY a ORDER BY a", false),
            ("descending-index", "SELECT a,count(*) FROM t INDEXED BY iad WHERE id>=?1 GROUP BY a ORDER BY a DESC", false),
            ("reverse-index", "SELECT a,count(*) FROM t INDEXED BY ia WHERE id>=?1 GROUP BY a ORDER BY a DESC", false),
            ("reverse-descending-index", "SELECT a,count(*) FROM t INDEXED BY iad WHERE id>=?1 GROUP BY a ORDER BY a", false),
            ("reverse-noncovering", "SELECT a,sum(v) FROM t INDEXED BY ia WHERE id>=?1 GROUP BY a ORDER BY a DESC", false),
            ("reverse-mixed", "SELECT a,b,sum(v) FROM t INDEXED BY iab WHERE id>=?1 GROUP BY a,b ORDER BY a DESC,b", false),
            ("reverse-percentile", "SELECT a,median(v) FROM t INDEXED BY iav WHERE id>=?1 GROUP BY a ORDER BY a DESC", false),
            ("reverse-percentile-specialized", "SELECT a,median(v) FROM t INDEXED BY iav GROUP BY a ORDER BY a DESC LIMIT ?1", false),
            ("reverse-covering-range", "SELECT a,sum(v) FROM t INDEXED BY iav WHERE a>=?1 AND a<512 GROUP BY a ORDER BY a DESC", false),
            ("reverse-table-range", "SELECT id,count(*) FROM t NOT INDEXED WHERE id>=?1 AND id<2050 GROUP BY id ORDER BY id DESC", false),
            ("reverse-index-limit", "SELECT a,count(*) FROM t INDEXED BY ia WHERE id>=?1 GROUP BY a ORDER BY a DESC LIMIT 3 OFFSET 1", false),
            ("limit", "SELECT a,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a ORDER BY a LIMIT 3 OFFSET 1", false),
            ("direction", "SELECT a,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a ORDER BY a DESC", false),
            ("mixed-direction", "SELECT a,b,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a,b ORDER BY a DESC,b", false),
            ("null-order", "SELECT a,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a ORDER BY a NULLS LAST", true),
            ("collation", "SELECT b,count(*) FROM t NOT INDEXED WHERE id>=?1 GROUP BY b COLLATE nocase ORDER BY b COLLATE binary", true),
            ("aggregate", "SELECT a,sum(v) FROM t NOT INDEXED WHERE id>=?1 GROUP BY a ORDER BY sum(v),a", true)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var item in cases)
            yield return new TestCaseData(item.Sql, item.ExtraSort, mode).SetName($"M19GroupOrder[{item.Name}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void GroupOutputReusesOnlyItsProvenOrder(string sql, bool extraSort, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,a,b TEXT COLLATE nocase,v,j);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                "INSERT INTO t SELECT x,x%512,CASE WHEN x%2=0 THEN 'A' ELSE 'a' END||(x%31),x*0.5,json_object('x',x%512) FROM n;" +
                "INSERT INTO t VALUES(2049,NULL,NULL,NULL,'{}');CREATE INDEX ia ON t(a);CREATE INDEX iad ON t(a DESC);CREATE INDEX iab ON t(a,b DESC);CREATE INDEX iav ON t(a,v)";
            Execute(native, setup); db.Execute(setup);
            using var statement = db.Prepare(sql).Statement!;
            foreach (long bound in new long[] { 1, 2030, 3000, 1 })
            {
                var parameters = new Dictionary<string, object> { ["?1"] = bound };
                statement.Bind(1, bound);
                string[] nativePlan = Query(native, "EXPLAIN QUERY PLAN " + sql, parameters).Select(r => (string)r[3].ToValue()!).ToArray();
                string[] managedPlan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                Assert.That(nativePlan.Any(p => p.Contains("FOR ORDER BY")), Is.EqualTo(extraSort), string.Join('\n', nativePlan));
                Assert.That(managedPlan.Any(p => p.Contains("FOR ORDER BY")), Is.EqualTo(extraSort), string.Join('\n', managedPlan));
                statement.GetStatus(StatementStatus.Sorts, reset: true);
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
                long sorts = statement.GetStatus(StatementStatus.Sorts);
                Assert.That(sorts, Is.LessThanOrEqualTo(nativePlan.Count(p => p.Contains("TEMP B-TREE"))), "Actual group and result sorter work");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void GroupOrderControlAffectsNewPlansAndActualSorterWork(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(2),(1),(2),(NULL);CREATE INDEX ia ON t(a)";
            const string sql = "SELECT a,count(*) FROM t INDEXED BY ia GROUP BY a ORDER BY a";
            Execute(native, setup); db.Execute(setup);
            var expected = Query(native, sql);
            using var prepared = db.Prepare(sql).Statement!;
            db.DisableTestOptimizations(Database.TestOptimizations.GroupByOrder);
            using var disabled = db.Prepare(sql).Statement!;
            Check(prepared, 0);
            Check(disabled, 1);
            db.DisableTestOptimizations(Database.TestOptimizations.None);
            using var enabled = db.Prepare(sql).Statement!;
            Check(enabled, 0);
            Check(disabled, 1);

            void Check(Statement statement, long sorts)
            {
                for (int run = 0; run != 2; run++)
                {
                    statement.GetStatus(StatementStatus.Sorts, reset: true);
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.EqualTo(sorts));
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("FOR ORDER BY")), Is.EqualTo(sorts != 0));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    [Test]
    public void ReverseGroupsRestoreTheirCursorAfterWritesBetweenResults(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values] bool withoutRowid,
        [Values("sum(v)", "median(v)", "group_concat(id)")] string aggregate)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,g,v REAL)" + (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<96) " +
                "INSERT INTO t SELECT x,x%8,x*0.5 FROM n;INSERT INTO t VALUES(200,NULL,NULL);" +
                "CREATE INDEX igv ON t(g,v);CREATE INDEX ig ON t(g)");
            string index = aggregate.StartsWith("group_concat", StringComparison.Ordinal) ? "ig" : "igv";
            string sql = $"SELECT g,{aggregate} FROM t INDEXED BY {index} GROUP BY g ORDER BY g DESC";
            const string mutation = "UPDATE t SET v=v+100 WHERE g=2;DELETE FROM t WHERE g=1;INSERT INTO t VALUES(300,0,1000)";
            for (int run = 0; run < 2; run++)
            {
                Both("SAVEPOINT s");
                var expected = new List<Cell[]>(); var actual = new List<Cell[]>();
                using (var command = native.CreateCommand())
                {
                    command.CommandText = sql;
                    using var reader = command.ExecuteReader();
                    while (reader.Read())
                    {
                        expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                        if (expected.Count == 1) Execute(native, mutation);
                    }
                }
                using var statement = db.Prepare(sql).Statement!;
                ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                {
                    actual.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
                    if (actual.Count == 1) db.Execute(mutation);
                }
                Assert.That(code, Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                Compare.Rows(expected.ToArray(), actual.ToArray(), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Both("ROLLBACK TO s;RELEASE s");
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

}
