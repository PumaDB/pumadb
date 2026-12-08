using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ConstantOrderTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void VolatileOverridesInvalidateConstantOrderProofs(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a INTEGER PRIMARY KEY);WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<50) INSERT INTO t SELECT x FROM n";
            Execute(native, setup); db.Execute(setup);
            foreach (string name in new[] { "abs", "current_date" })
            {
                string sql = "SELECT a FROM t ORDER BY " + (name == "abs" ? "abs(5)" : "current_date");
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "multiset");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                long managedCalls = 0, nativeCalls = 0;
                using var function = db.RegisterScalar(name, name == "abs" ? 1 : 0,
                    (context, _) => context.SetResult(SqlValue.FromInteger(--managedCalls)));
                if (name == "abs") native.CreateFunction(name, (long _) => --nativeCalls, isDeterministic: false);
                else native.CreateFunction(name, () => --nativeCalls, isDeterministic: false);
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    managedCalls = nativeCalls = 0;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.EqualTo(-50));
                    Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(1));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void ConstantOrderTermsDoNotSortButRowDependentTermsStillDo(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE x1(a INTEGER PRIMARY KEY,b DEFAULT 1);" +
                "WITH RECURSIVE cnt(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM cnt WHERE x<50) INSERT INTO x1 SELECT x,1 FROM cnt;" +
                "CREATE TABLE x2(x INTEGER PRIMARY KEY);INSERT INTO x2 VALUES(1)";
            Execute(native, setup); db.Execute(setup);
            foreach (string expression in new[] { "abs(5)", "2+3", "coalesce(NULL,5)", "CAST(5 AS TEXT)", "abs(-9223372036854775808)", "abs(a)", "random()" })
            {
                string sql = "SELECT a,b,x FROM x1,x2 WHERE x=1 ORDER BY " + expression;
                bool constant = expression is not ("abs(a)" or "random()");
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), constant || expression == "random()" ? "multiset" : "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, true), constant ? Is.Zero : Is.EqualTo(1), expression);
                    Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.Zero);
                    using (original)
                    {
                        int code;
                        while ((code = SQLitePCL.raw.sqlite3_step(original)) == 100) { }
                        Assert.That(code, Is.EqualTo(101));
                        Assert.That(SQLitePCL.raw.sqlite3_stmt_status(original, 2, 0), constant ? Is.Zero : Is.EqualTo(1), expression);
                    }
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
        });
    }
}
