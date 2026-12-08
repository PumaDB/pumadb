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
internal sealed class M19WindowRangeBoundaryTests
{
    private static readonly string[] Frames =
    [
        "ORDER BY a RANGE BETWEEN 0.3 PRECEDING AND 10 FOLLOWING",
        "ORDER BY a RANGE BETWEEN 0.3 PRECEDING AND 0.1 PRECEDING",
        "ORDER BY a RANGE BETWEEN 0.3 FOLLOWING AND 10 FOLLOWING",
        "ORDER BY a DESC RANGE BETWEEN 0.3 PRECEDING AND 10 FOLLOWING",
        "ORDER BY a NULLS LAST RANGE BETWEEN 0.3 PRECEDING AND 10 FOLLOWING",
        "ORDER BY a RANGE BETWEEN 1.0 PRECEDING AND 2.0 PRECEDING"
    ];

    private static IEnumerable<TestCaseData> RangeCases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (string values in new[]
        {
            "(3578824042033200656),(3029012920382354029)", "(45),(30)",
            "(-3578824042033200656),(-3029012920382354029)",
            "(9007199254740991),(9007199254740992),(9007199254740993),(9007199254740994)",
            "(9223372036854775807),(9223372036854775806),(-9223372036854775808)",
            "(NULL),(NULL),('a'),('A'),(X'0102'),(0),(0.2),(0.3),(1),(1),(2)"
        })
        for (int frame = 0; frame < Frames.Length; frame++)
            yield return new TestCaseData(mode, values, frame);
    }

    [TestCaseSource(nameof(RangeCases))]
    public void RangeOffsetsRetainNativeArithmeticAtIntegerRoundingBoundaries(Durability mode, string values, int frame)
    {
        WithDatabases(mode, (db, native) =>
        {
            string setup = "CREATE TABLE t(a);INSERT INTO t VALUES" + values;
            Execute(native, setup); db.Execute(setup);
            string sql = $"SELECT a,total(a) OVER({Frames[frame]}),count(*) OVER({Frames[frame]}) FROM t ORDER BY a,rowid";
            var expected = Query(native, sql);
            // window1-66 retains both duplicate-ID populations. Large INTEGER
            // values include their own row even with a fractional PRECEDING end.
            if (values.StartsWith("(357882", StringComparison.Ordinal))
                Assert.That(expected.Select(r => r[2].ToValue()), Is.EqualTo(new object[] { 1L, 1L }));
            if (values == "(45),(30)")
                Assert.That(expected.Select(r => r[2].ToValue()), Is.EqualTo(new object[]
                    { frame is 1 or 2 or 5 ? 0L : 1L, frame is 1 or 2 or 5 ? 0L : 1L }));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void WindowOrderingOwnsItsNestedAggregatesOnEmptyAndPopulatedInputs(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(b,x);CREATE TABLE t2(c,d)");
            string[] queries =
            [
                "SELECT max(b) OVER(ORDER BY SUM((SELECT c FROM t2 UNION SELECT x ORDER BY c))) FROM t1",
                "SELECT count(*) OVER(ORDER BY sum(x)) FROM t1",
                "SELECT count(*) OVER(PARTITION BY sum(x)) FROM t1",
                "SELECT COUNT() OVER() LIKE lead(102030) OVER(ORDER BY sum('abcdef' COLLATE nocase) IN(SELECT 54321)) FROM t1",
                "SELECT sum(b) OVER(ORDER BY (SELECT max(b) OVER(ORDER BY sum((SELECT x AS c UNION SELECT 1234 ORDER BY c))) AS e ORDER BY e)) FROM t1"
            ];
            foreach (bool populated in new[] { false, true })
            {
                if (populated) Both("INSERT INTO t1 VALUES(10,1),(20,2)");
                foreach (string sql in queries)
                {
                    var expected = Query(native, sql);
                    Assert.That(expected, Has.Length.EqualTo(1), sql);
                    using var statement = db.Prepare(sql).Statement!;
                    Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    Compare.Rows(expected, Read(statement), "ordered");
                }
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void ExplicitArgumentCollationReachesAggregateAndWindowOutputOrdering(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a INTEGER PRIMARY KEY,b TEXT COLLATE nocase);" +
                "INSERT INTO t VALUES(1,'abcd'),(2,'BCDE'),(3,'cdef'),(4,'DEFG')";
            Execute(native, setup); db.Execute(setup);
            foreach (string expression in new[]
            {
                "max(b COLLATE nocase)||''", "max(b COLLATE nocase)",
                "max(b)||''", "max(b)", "(max(b COLLATE binary)||'') COLLATE nocase",
                "max(b COLLATE nocase)||('' COLLATE binary)",
                "('' COLLATE binary)||max(b COLLATE nocase)",
                "CASE WHEN 1 THEN max(b COLLATE nocase) END", "lower(b COLLATE nocase)"
            })
            foreach (bool window in new[] { false, true })
            {
                string sql = $"SELECT {(window ? "count(*) OVER()," : "")}rowid,{expression} FROM t GROUP BY rowid ORDER BY {expression}";
                var expected = Query(native, sql);
                if (expression is "max(b COLLATE nocase)||''" or "max(b COLLATE nocase)")
                    Assert.That(expected.Select(r => r[window ? 1 : 0].ToValue()), Is.EqualTo(new object[] { 1L, 2L, 3L, 4L }));
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                Compare.Rows(expected, Read(statement), "ordered");
            }
        });
    }
}
