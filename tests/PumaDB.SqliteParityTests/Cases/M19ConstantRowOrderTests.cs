using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ConstantRowOrderTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Sql, bool Sort)[] cases =
        [
            ("SELECT 5 ORDER BY 1", false),
            ("SELECT 5 ORDER BY random()", false),
            ("SELECT 5 WHERE 0 ORDER BY abs(-9223372036854775808)", false),
            ("SELECT 5 UNION ALL SELECT 3 ORDER BY 1", false),
            ("SELECT 5 UNION ALL SELECT 3 ORDER BY 1 DESC LIMIT 1", false),
            ("SELECT 'a' UNION ALL SELECT 'A' ORDER BY 1 COLLATE nocase", false),
            ("SELECT 5 EXCEPT SELECT 3 ORDER BY 1", false),
            ("SELECT 5 INTERSECT SELECT 5 ORDER BY 1", false),
            ("SELECT 5 AS x UNION ALL SELECT a FROM t ORDER BY x", true),
            ("SELECT * FROM (VALUES(5),(3)) ORDER BY 1", true)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        for (int i = 0; i < cases.Length; i++)
            yield return new TestCaseData(cases[i].Sql, cases[i].Sort, mode).SetName($"M19ConstantRowOrder[{i}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void ConstantRowsNeedNoSorterAndGeneralArmsKeepTheirSort(string sql, bool sort, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a);INSERT INTO t VALUES(4),(2),(3)";
            Execute(native, setup); db.Execute(setup);
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), sort ? Is.GreaterThan(0) : Is.Zero, sql);
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.Zero);
                using (original)
                {
                    int code;
                    while ((code = SQLitePCL.raw.sqlite3_step(original)) == 100) { }
                    Assert.That(code, Is.EqualTo(101));
                    Assert.That(SQLitePCL.raw.sqlite3_stmt_status(original, 2, 0), sort ? Is.GreaterThan(0) : Is.Zero, sql);
                }
                if (!sort) Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("ORDER BY", StringComparison.Ordinal)), Is.False);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }
}
