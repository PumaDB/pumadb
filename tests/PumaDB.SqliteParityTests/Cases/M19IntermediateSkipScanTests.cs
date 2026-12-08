extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IntermediateSkipScanTests
{
    [TestCase(false, Durability.Normal), TestCase(true, Durability.Normal)]
    [TestCase(false, Durability.Full), TestCase(true, Durability.Full)]
    public void FixedLeadingKeyCanSkipAnUnconstrainedMiddleKey(bool withoutRowid, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            // Keep the complete original skipscan3 population, then add distinct
            // leading/middle prefixes to check filtering of enumerated keys.
            Both("CREATE TABLE t(a,b,c,d,PRIMARY KEY(a,b,c))" + (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) " +
                "INSERT INTO t SELECT 1,1,x,printf('x%04d',x) FROM n;ANALYZE");
            Check();
            Both("SAVEPOINT s;INSERT INTO t SELECT 2,1,c,d FROM t;INSERT INTO t SELECT a,2,c,d FROM t;ANALYZE");
            Check();
            Both("WITH RECURSIVE n(x) AS(VALUES(3) UNION ALL SELECT x+1 FROM n WHERE x<50) " +
                "INSERT INTO t SELECT x,1,c,d FROM n CROSS JOIN t WHERE a=1 AND b=1;ANALYZE");
            Check();
            Both("ROLLBACK TO s;RELEASE s;ANALYZE");
            Check();
            void Check()
            {
                const string sql = "SELECT d FROM t WHERE a=?1 AND c=?2";
                using var statement = db.Prepare(sql).Statement!;
                foreach (var (a, c) in new (int? A, int C)[] { (1, 32), (1, 1000), (1, 1001), (99, 32), (2, 32), (null, 32), (1, 32) })
                {
                    if (a is { } key) statement.Bind(1, key); else statement.BindNull(1);
                    statement.Bind(2, c);
                    var expected = Query(native, sql, new Dictionary<string, object> { ["?1"] = (object?)a ?? DBNull.Value, ["?2"] = c });
                    int work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                    Cell[][] actual;
                    try { actual = Read(statement); }
                    finally { db.SetProgressHandler(0, null); }
                    Compare.Rows(expected, actual, "multiset");
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                    Assert.That(work, Is.LessThan(40), "Bound prefix enumeration by the fixed leading key, including absent keys");
                    Assert.That(statement.GetQueryPlan().Single().Detail, Does.Contain("ANY(b)").And.Contain("c=?"));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }
}
