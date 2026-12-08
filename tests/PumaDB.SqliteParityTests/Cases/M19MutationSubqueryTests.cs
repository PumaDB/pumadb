extern alias Native;
using PumaDB.Core;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19MutationSubqueryTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void ReturningTargetSubqueriesObserveEveryMutationWhileUnrelatedQueriesRemainOnce(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a INTEGER PRIMARY KEY,b);" +
                "INSERT INTO t VALUES(1,10),(2,20),(3,30),(4,40),(6,60),(8,80); CREATE TABLE u(v);INSERT INTO u VALUES(100)";
            Execute(native, setup); db.Execute(setup);
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction<long, long>("unrelated", value => value + ++nativeCalls, isDeterministic: false);
            using var callback = db.RegisterScalar("unrelated", 1, (context, args) => context.SetResult(args[0].ToInteger() + ++managedCalls));
            const string returning = " RETURNING a,(SELECT min(a) FROM t),(SELECT max(a) FROM t)," +
                "(SELECT round(avg(a),2) FROM t),EXISTS(SELECT 1 FROM t WHERE a=2),a IN(SELECT a FROM t)," +
                "(SELECT c FROM (SELECT count(*) AS c FROM t)),(SELECT unrelated(v) FROM u)";
            foreach (string mutation in new[]
            {
                "DELETE FROM t WHERE a<>3", "DELETE FROM t", "UPDATE t SET b=b+1", "INSERT INTO t VALUES(10,100),(11,110)"
            })
            {
                string sql = mutation + returning;
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Execute(native, "SAVEPOINT s"); db.Execute("SAVEPOINT s");
                    nativeCalls = managedCalls = 0;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered", sql);
                    Assert.That(nativeCalls, Is.EqualTo(1));
                    Assert.That(managedCalls, Is.EqualTo(1), "Only the mutation target disables statement-wide reuse");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    Execute(native, "ROLLBACK TO s;RELEASE s"); db.Execute("ROLLBACK TO s;RELEASE s");
                    Compare.Rows(Query(native, "SELECT * FROM t ORDER BY a"), OwnedQuery(db, "SELECT * FROM t ORDER BY a"), "ordered");
                }
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void RandomScalarDeleteSelectsExactlyOneRowPerExecution(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(x);WITH c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<32) INSERT INTO t SELECT x FROM c";
            Execute(native, setup); db.Execute(setup);
            long managedState = 1, nativeState = 1;
            static long Next(ref long state) => state = unchecked(state * 6364136223846793005L + 1442695040888963407L);
            native.CreateFunction("pick", () => Next(ref nativeState), isDeterministic: false);
            using var callback = db.RegisterScalar("pick", 0, (context, _) => context.SetResult(Next(ref managedState)));
            const string sql = "DELETE FROM t WHERE x=(SELECT x FROM t ORDER BY pick() LIMIT 1)";
            using var statement = db.Prepare(sql).Statement!;
            for (int remaining = 31; remaining >= 0; remaining--)
            {
                Execute(native, sql);
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
                Assert.That(db.Changes, Is.EqualTo(1));
                Compare.Rows(Query(native, "SELECT x FROM t ORDER BY x"), OwnedQuery(db, "SELECT x FROM t ORDER BY x"), "ordered");
                Assert.That(managedState, Is.EqualTo(nativeState), "Exactly one complete random ordering per DELETE");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void MutationCachesRespectCorrelationResetAndTriggerInvocations(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a PRIMARY KEY,b);INSERT INTO t VALUES(1,0),(2,0),(3,0);CREATE TABLE log(x)";
            Execute(native, setup); db.Execute(setup);
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction<long, long>("pulse", value => value + ++nativeCalls, isDeterministic: false);
            using var callback = db.RegisterScalar("pulse", 1, (context, args) => context.SetResult(args[0].ToInteger() + ++managedCalls));
            foreach (string sql in new[]
            {
                "UPDATE t SET b=(SELECT pulse(10))",
                "UPDATE t SET b=(SELECT pulse(t.a))",
                "UPDATE t SET b=(SELECT pulse(10)) WHERE EXISTS(SELECT 1 WHERE pulse(0)>0)",
                "INSERT INTO t VALUES(1,0),(2,0),(3,0) ON CONFLICT(a) DO UPDATE SET b=(SELECT pulse(20))",
                "INSERT INTO log VALUES((SELECT pulse(30))),((SELECT pulse(40)))",
                "INSERT INTO log SELECT (SELECT pulse(50)) FROM t",
                "WITH c(x) AS (SELECT pulse(60)) UPDATE t SET b=(SELECT x FROM c)"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(statement, Is.Not.Null, sql);
                for (int run = 0; run < 2; run++)
                {
                    nativeCalls = managedCalls = 0;
                    Execute(native, sql);
                    Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), sql);
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls), sql);
                    Compare.Rows(Query(native, "SELECT * FROM t ORDER BY a"), OwnedQuery(db, "SELECT * FROM t ORDER BY a"), "ordered", sql);
                    Compare.Rows(Query(native, "SELECT * FROM log ORDER BY rowid"), OwnedQuery(db, "SELECT * FROM log ORDER BY rowid"), "ordered", sql);
                    statement.Reset();
                }
            }
            const string trigger = "CREATE TRIGGER capture AFTER UPDATE ON t BEGIN INSERT INTO log SELECT (SELECT pulse(new.a)) FROM t; END";
            Execute(native, trigger); db.Execute(trigger);
            nativeCalls = managedCalls = 0;
            Execute(native, "UPDATE t SET b=b+1"); db.Execute("UPDATE t SET b=b+1");
            Assert.That(nativeCalls, Is.EqualTo(3));
            Assert.That(managedCalls, Is.EqualTo(3), "Each trigger invocation owns its own OP_Once equivalent");
            Compare.Rows(Query(native, "SELECT * FROM log ORDER BY rowid"), OwnedQuery(db, "SELECT * FROM log ORDER BY rowid"), "ordered");

            const string conditional = "DROP TRIGGER capture;CREATE TRIGGER capture AFTER UPDATE ON t " +
                "WHEN (SELECT pulse(new.a))>0 BEGIN " +
                "INSERT INTO log SELECT (SELECT pulse(new.a+t.a)) FROM t; END";
            Execute(native, conditional); db.Execute(conditional);
            nativeCalls = managedCalls = 0;
            Execute(native, "UPDATE t SET b=(SELECT 7)"); db.Execute("UPDATE t SET b=(SELECT 7)");
            Assert.That(nativeCalls, Is.EqualTo(12));
            Assert.That(managedCalls, Is.EqualTo(12), "WHEN runs per firing row; true SELECT correlation still runs per inner row");
            Compare.Rows(Query(native, "SELECT * FROM log ORDER BY rowid"), OwnedQuery(db, "SELECT * FROM log ORDER BY rowid"), "ordered");
        });
    }

    private static Cell[][] OwnedQuery(Database database, string sql)
    {
        using var statement = database.Prepare(sql).Statement!;
        return Read(statement);
    }
}
