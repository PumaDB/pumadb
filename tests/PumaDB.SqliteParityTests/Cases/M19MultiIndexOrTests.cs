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
internal sealed class M19MultiIndexOrTests
{
    [Test]
    public void EveryOrArmKeepsItsIndexResidualAndDuplicateIdentity(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool withoutRowid,
        [Values("b IS NULL OR c IS NULL OR d IS NULL", "d IS NULL OR b IS NULL OR c IS NULL",
            "(b IS NULL OR c IS NULL) OR (d IS NULL OR e IS NULL)",
            "(b IS NULL OR c IS NULL OR d IS NULL) AND g<>99")] string predicate)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t5(a INTEGER PRIMARY KEY,b,c,d,e,f,g)" + (withoutRowid ? " WITHOUT ROWID" : ""));
            foreach (char column in "bcdefg") Both($"CREATE INDEX t5{column} ON t5({column})");
            string sql = "SELECT a FROM t5 WHERE " + predicate + " ORDER BY a";
            Assert.That(NativeGraph(native, sql), Does.Contain("MULTI-INDEX OR"));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("MULTI-INDEX OR"));
            Both("WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<128) " +
                "INSERT INTO t5 SELECT i,CASE WHEN i%11=0 THEN NULL ELSE i END," +
                "CASE WHEN i%13=0 THEN NULL ELSE i END,CASE WHEN i%17=0 THEN NULL ELSE i END," +
                "CASE WHEN i%19=0 THEN NULL ELSE i END,i,CASE WHEN i%7=0 THEN 99 ELSE 1 END FROM n;" +
                "INSERT INTO t5 VALUES(1000,NULL,NULL,NULL,NULL,0,1),(1001,NULL,NULL,NULL,NULL,0,99)");
            for (int pass = 0; pass < 3; pass++)
            {
                var expected = Query(native, sql);
                Assert.That(expected.Select(r => r[0]).Distinct().Count(), Is.EqualTo(expected.Length));
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(1));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (pass == 0) Both("SAVEPOINT s;UPDATE t5 SET b=NULL,c=NULL WHERE a IN(1,2,3);DELETE FROM t5 WHERE a=1000");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            const string fallback = "SELECT a FROM t5 WHERE b IS NULL OR +c IS NULL OR d IS NULL ORDER BY a";
            using var scan = db.Prepare(fallback).Statement!;
            Assert.That(NativeGraph(native, fallback), Does.Not.Contain("MULTI-INDEX OR"));
            Assert.That(scan.GetQueryPlan().Select(p => p.Detail), Does.Not.Contain("MULTI-INDEX OR"));
            Compare.Rows(Query(native, fallback), Read(scan), "ordered");
            Assert.That(scan.GetStatus(StatementStatus.FullScanSteps), Is.Positive);
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
