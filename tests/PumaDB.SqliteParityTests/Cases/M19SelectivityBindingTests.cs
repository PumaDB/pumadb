extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SelectivityBindingTests
{
    // eqp2-2.0's complete population and ANALYZE schedule. Both candidate
    // join orders are correct, but a bound zero must get the literal's estimate.
    private const string Setup = """
        CREATE TABLE t1(a INT, b INT);
        CREATE TABLE t2(x INT, y INT);
        CREATE INDEX t1_a ON t1(a);
        CREATE INDEX t1_b ON t1(b);
        CREATE INDEX t2_x ON t2(x);
        WITH s(i) AS (SELECT 0 UNION ALL SELECT i+1 FROM s WHERE i<999)
        INSERT INTO t1 SELECT i%33,i FROM s;
        WITH s(i) AS (SELECT 0 UNION ALL SELECT i+1 FROM s WHERE i<59)
        INSERT INTO t2 SELECT i,i%3 FROM s;
        ANALYZE;
        """;

    [Test]
    public void IdenticalIntegerBindingRetainsTheCompiledPlan(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool valueApi)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            const string sql = "SELECT * FROM t1 JOIN t2 ON t1.b=t2.x WHERE t1.a=5 AND t2.y=?1";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long binding in new long[] { 0, 0, 0, 2, 2, 0, 0 })
            {
                Assert.That(valueApi ? statement.BindValue(1, SqlValue.FromInteger(binding)) : statement.Bind(1, binding),
                    Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = binding }),
                    Read(statement), "multiset");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                // Rebinding the identical integer is also exempt from expiry in
                // sqlite3_bind_int64; a different integer may change our proof.
                Assert.That(valueApi ? statement.BindValue(1, SqlValue.FromInteger(binding)) : statement.Bind(1, binding),
                    Is.EqualTo(ResultCode.Ok));
                statement.GetStatus(StatementStatus.Reprepares, reset: true);
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = binding }),
                    Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [Test]
    public void ResidualBooleanEstimateUsesTypedBindingsAndReprepares(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool stable,
        [Values("?1", "+?1", "-?1")] string operand)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!, 1007, stable ? 1 : 0, out _), Is.Zero);
            db.QueryPlannerStability = stable;
            string sql = "SELECT * FROM t1 JOIN t2 ON t1.b=t2.x WHERE t1.a=5 AND t2.y=" + operand;
            using var statement = db.Prepare(sql).Statement!;
            using var explain = db.Prepare("EXPLAIN QUERY PLAN " + sql).Statement!;
            SqlValue[] bindings = [SqlValue.FromInteger(0), SqlValue.FromInteger(2), SqlValue.FromInteger(1),
                SqlValue.FromInteger(-1), SqlValue.FromReal(0), SqlValue.FromText("0"), SqlValue.Null,
                SqlValue.FromInteger(int.MaxValue), SqlValue.FromInteger((long)int.MaxValue + 1), SqlValue.FromInteger(0)];
            foreach (var binding in bindings)
            {
                var parameters = new Dictionary<string, object> { ["?1"] = CellValue(binding).ToValue()! };
                string expected = NativeGraph(native, sql, parameters);
                bool indexed = expected.Contains("SEARCH t1 USING INDEX t1_a", StringComparison.Ordinal);
                if (binding.Type == StorageClass.Integer && binding.Integer == 0 && !stable && operand == "?1")
                    Assert.That(indexed, Is.True, expected);
                Assert.That(statement.BindValue(1, binding), Is.EqualTo(ResultCode.Ok));
                Assert.That(explain.BindValue(1, binding), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql, parameters), Read(statement), "multiset", operand + "/" + binding.Type);
                string actual = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                Assert.That(actual.Contains("SEARCH t1 USING INDEX t1_a", StringComparison.Ordinal), Is.EqualTo(indexed),
                    operand + "/" + binding.Type + ": " + actual + "\n" + expected);
                string explained = string.Join('\n', Read(explain).Select(r => r[3].ToValue()));
                Assert.That(explained.Contains("SEARCH t1 USING INDEX t1_a", StringComparison.Ordinal), Is.EqualTo(indexed), explained);
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.LessThan(100));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Assert.That(explain.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Assert.That(statement.GetStatus(StatementStatus.Reprepares), !stable && operand == "?1" ? Is.Positive : Is.Zero);
            Assert.That(statement.ClearBindings(), Is.EqualTo(ResultCode.Ok));
            Assert.That(Read(statement), Is.Empty);
        });
    }
}
