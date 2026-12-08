using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SortLookupTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ScalarRowidEqualityDoesNotRepeatTheEarlierInList(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            // sort-18.1's complete 50/500-row population and deliberate STAT1
            // estimates. Deterministic payloads make every output comparable.
            Both("CREATE TABLE t1(a INTEGER PRIMARY KEY,b,c);CREATE TABLE t2(d,e,f);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<50) " +
                "INSERT INTO t1 SELECT x,x%7,x%13 FROM n;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<500) " +
                "INSERT INTO t2 SELECT NULLIF(0,x%2),x%50,(x*7)%50 FROM n;" +
                "ANALYZE;UPDATE sqlite_stat1 SET stat='50000' WHERE tbl='t2';" +
                "UPDATE sqlite_stat1 SET stat='5000' WHERE tbl='t1';ANALYZE sqlite_schema;");
            const string membership = "a IN (1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20)";
            foreach (string equality in new[] { "a=CASE WHEN d IS NOT NULL THEN e ELSE f END", "a IS CASE WHEN d IS NOT NULL THEN e ELSE f END" })
            foreach (bool listFirst in new[] { true, false })
            {
                string sql = "SELECT a FROM t1 JOIN t2 WHERE " +
                    (listFirst ? membership + " AND " + equality : equality + " AND " + membership) + " ORDER BY a";
                using var statement = db.Prepare(sql).Statement!;
                Check(500);
                Both("SAVEPOINT change;UPDATE t2 SET e=NULL,f=0 WHERE rowid%3=0"); Check(500);
                Both("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000) " +
                    "INSERT INTO t2 SELECT NULL,NULL,9000+x FROM n"); Check(1500);
                Both("ROLLBACK TO change;RELEASE change"); Check(500);
                void Check(long rows)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered", sql);
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(rows),
                        "The outer input is scanned once; each row uses one scalar rowid lookup, not twenty IN probes.");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(1));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            foreach (string sql in new[] { "SELECT a FROM t1 WHERE a IN(1,2,NULL,2) AND a=2", "SELECT a FROM t1 WHERE a IN(1,2) AND a IS NULL", "SELECT a FROM t1 WHERE a IN(1,2) AND a=3" })
                Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }
}
