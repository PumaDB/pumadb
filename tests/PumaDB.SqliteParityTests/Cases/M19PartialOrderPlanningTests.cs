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
internal sealed class M19PartialOrderPlanningTests
{
    [Test]
    public void UnforcedOrderPrefixUsesRealBlocksAndStopsAfterTheRequiredGroups(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(1024L, 2097152L)] long budget,
        [Values("a,b,+c", "a,+b,+c")] string order,
        [Values(false, true)] bool analyze)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a,b,c,d);CREATE INDEX i1 ON t1(a,b,c)";
            Both(setup);
            string sql = "SELECT * FROM t1 ORDER BY " + order;
            string expectedPlan = NativeGraph(native, sql);
            Assert.That(expectedPlan, Does.Contain("SCAN t1 USING INDEX i1"));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN t1 USING INDEX i1"));
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            statement.Reset();
            Both("WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<512) " +
                "INSERT INTO t1 SELECT CASE WHEN i%31=0 THEN NULL ELSE (i-1)/16 END," +
                "(i-1)%4,512-i,printf('%080d',i) FROM n");
            if (analyze) Both("ANALYZE");
            for (int pass = 0; pass < 3; pass++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                // ANALYZE can prove the whole input fits the managed resident
                // sort budget. Its cheaper comparisons then beat noncovering
                // table lookups; the small-budget case must keep real blocks.
                bool blocks=statement.GetQueryPlan().Any(p=>p.Detail.Contains("LAST TERM",StringComparison.Ordinal) ||
                    p.Detail.Contains("LAST 2 TERMS",StringComparison.Ordinal));
                Assert.That(blocks,Is.EqualTo(!analyze || budget==1024));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), blocks ? Is.GreaterThan(1) : Is.EqualTo(1));
                if (budget == 1024) Assert.That(statement.GetStatus(StatementStatus.SpillBytes), Is.Positive);
                statement.Reset();
                if (pass == 0) Both("SAVEPOINT s;INSERT INTO t1 VALUES(NULL,0,-1,'new'),(0,0,-2,'first')");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            foreach (string suffix in new[] { " LIMIT 3 OFFSET 1", " LIMIT 3" })
            {
                // SQLite itself prefers a full top-K sort for the one-of-three
                // prefix here. Only its two-of-three prefix avoids the scan.
                bool blocks=NativeGraph(native,sql+suffix).Contains("LAST TERM",StringComparison.Ordinal);
                using var limited = db.Prepare(sql + suffix).Statement!;
                Assert.That(limited.GetQueryPlan().Any(p=>p.Detail.Contains("LAST TERM",StringComparison.Ordinal)),Is.EqualTo(blocks));
                Assert.That(limited.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(limited.Reset(), Is.EqualTo(ResultCode.Ok));
                limited.GetStatus(StatementStatus.FullScanSteps, reset: true);
                Compare.Rows(Query(native, sql + suffix), Read(limited), "ordered");
                Assert.That(limited.GetStatus(StatementStatus.FullScanSteps), blocks ? Is.LessThan(128) : Is.EqualTo(512));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        }, budget);
    }
}
