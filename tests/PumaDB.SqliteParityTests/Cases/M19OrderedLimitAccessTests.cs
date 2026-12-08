using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OrderedLimitAccessTests
{
    [TestCase(Durability.Normal, 100)]
    [TestCase(Durability.Full, 100)]
    [TestCase(Durability.Normal, 4096)]
    [TestCase(Durability.Full, 4096)]
    public void SmallOrderedLimitPricesOnlyRequiredRowsWithoutDiscountingFilters(Durability mode, int rows)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            // Original where-6.14: the smaller covering (a,c,b) scan competes
            // with three noncovering (b,c) visits in final output order.
            Both("CREATE TABLE t3(a,b,c);CREATE INDEX i3a ON t3(a);CREATE INDEX i3bc ON t3(b,c);CREATE INDEX i3acb ON t3(a,c,b);" +
                $"WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<{rows}) INSERT INTO t3 SELECT x,{rows}+1-x,(x+1)*(x+1) FROM n;ANALYZE");
            foreach (string suffix in new[] { "ORDER BY b LIMIT 3", "ORDER BY b,c LIMIT 3 OFFSET 2", "ORDER BY b DESC,c DESC LIMIT 3" })
            {
                string sql = "SELECT * FROM t3 " + suffix;
                using var statement = db.Prepare(sql).Statement!;
                Check(); Check();
                Both("SAVEPOINT mutation;UPDATE t3 SET c=-1 WHERE b=2"); Check();
                Both("ROLLBACK TO mutation;RELEASE mutation"); Check();
                void Check()
                {
                    long work = 0;
                    db.SetProgressHandler(1, () => { work++; return false; });
                    Cell[][] result;
                    try { result = Read(statement); }
                    finally { db.SetProgressHandler(0, null); }
                    Compare.Rows(Query(native, sql), result, "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero, sql);
                    Assert.That(work, Is.LessThan(40));
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("INDEX i3bc", StringComparison.Ordinal)), Is.True);
                    Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Any(r => ((string)r[3].ToValue()!).Contains("INDEX i3bc", StringComparison.Ordinal)), Is.True);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            // DISTINCT and residual rejection can consume many input rows
            // before the requested output exists. Unknown/negative limits
            // keep the full-input estimate and still return exact SQL rows.
            foreach (string sql in new[] {
                "SELECT * FROM t3 WHERE a=1 ORDER BY b LIMIT 3",
                "SELECT * FROM t3 WHERE a%97=0 ORDER BY b LIMIT 3",
                "SELECT DISTINCT b%2 FROM t3 ORDER BY b%2 LIMIT 3",
                "SELECT * FROM t3 ORDER BY b LIMIT -1 OFFSET 2",
                "SELECT * FROM t3 ORDER BY b LIMIT 0",
                "SELECT * FROM t3 ORDER BY b LIMIT 3 OFFSET 9223372036854775807" })
                Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
