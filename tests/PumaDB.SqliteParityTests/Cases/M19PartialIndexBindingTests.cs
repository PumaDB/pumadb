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
internal sealed class M19PartialIndexBindingTests
{
    [Test]
    public void RejectedOversizedBindingClearsTheOldPartialIndexProof(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool blob)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(x,y);CREATE INDEX partial ON t(x) WHERE y=45;" +
                "INSERT INTO t VALUES(1,45),(2,0),(3,45)";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT x FROM t WHERE y=?1 ORDER BY x";
            db.Limits.Set(LimitCategory.Length,100);
            SQLitePCL.raw.sqlite3_limit(native.Handle!,SQLitePCL.raw.SQLITE_LIMIT_LENGTH,100);
            using var managed = db.Prepare(sql).Statement!;
            Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var original), Is.Zero);
            using (original)
            {
                Assert.That(SQLitePCL.raw.sqlite3_bind_int64(original, 1, 45), Is.Zero);
                managed.Bind(1,45L);
                Compare.Rows(NativeRows(),Read(managed),"ordered");
                Assert.That(managed.GetQueryPlan().Any(p=>p.Detail.Contains("INDEX partial",StringComparison.Ordinal)),Is.True);
                Assert.That(managed.Reset(),Is.EqualTo(ResultCode.Ok));
                Assert.That(SQLitePCL.raw.sqlite3_reset(original),Is.Zero);
                int rejected=blob?SQLitePCL.raw.sqlite3_bind_blob(original,1,new byte[256]):
                    SQLitePCL.raw.sqlite3_bind_text(original,1,new string('x',256));
                Assert.That(rejected,Is.EqualTo(SQLitePCL.raw.SQLITE_TOOBIG));
                Assert.That(blob?managed.BindBlob(1,new byte[256]):managed.BindText(1,new string('x',256)),Is.EqualTo(ResultCode.TooBig));
                var expected=NativeRows();
                Assert.That(expected,Is.Empty,"sqlite3Unbind clears the old value even when the replacement fails");
                Compare.Rows(expected,Read(managed),"ordered");
                Assert.That(managed.GetQueryPlan().Any(p=>p.Detail.Contains("INDEX partial",StringComparison.Ordinal)),Is.False);

                Cell[][] NativeRows()
                {
                    List<Cell[]> rows=[];int code;
                    while((code=SQLitePCL.raw.sqlite3_step(original))==SQLitePCL.raw.SQLITE_ROW)
                        rows.Add([Cell.From(SQLitePCL.raw.sqlite3_column_int64(original,0))]);
                    Assert.That(code,Is.EqualTo(SQLitePCL.raw.SQLITE_DONE));
                    return rows.ToArray();
                }
            }
        });
    }

    [Test]
    public void PartialMembershipReplansForTypedBindingsAndHonorsStability(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("45", "-20111000111", "9223372036854775807", "-9223372036854775808")] string literal,
        [Values(false, true)] bool commuted,
        [Values(false, true)] bool stable)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            string setup = "CREATE TABLE t(x,y);CREATE INDEX partial ON t(x) WHERE y=" + literal + ";" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<64) " +
                "INSERT INTO t SELECT i,CASE WHEN i%8=0 THEN " + literal + " ELSE i END FROM n;" +
                "INSERT INTO t VALUES(65,NULL),(66,'" + literal + "'),(67,45.1),(68,45.0)";
            Execute(native, setup); db.Execute(setup);
            Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!, 1007, stable ? 1 : 0, out _), Is.Zero);
            db.QueryPlannerStability = stable;
            string sql = "SELECT x,y,typeof(y) FROM t WHERE " + (commuted ? "?1=y" : "y=?1") + " ORDER BY x";
            using var statement = db.Prepare(sql).Statement!;
            using var explain = db.Prepare("EXPLAIN QUERY PLAN " + sql).Statement!;
            long integer = long.Parse(literal, System.Globalization.CultureInfo.InvariantCulture);
            SqlValue[] bindings = [SqlValue.FromInteger(integer), SqlValue.FromText(literal), SqlValue.Null,
                SqlValue.FromReal(integer), SqlValue.FromReal(45.1), SqlValue.FromInteger(integer)];
            for (int run = 0; run < bindings.Length; run++)
            {
                var value = bindings[run];
                var parameters = new Dictionary<string, object> { ["?1"] = CellValue(value).ToValue()! };
                string expectedPlan = NativeGraph(native, sql, parameters);
                bool indexed = expectedPlan.Contains("INDEX partial", StringComparison.Ordinal);
                if (run == 0) Assert.That(indexed, Is.EqualTo(!stable), expectedPlan);
                Assert.That(statement.BindValue(1, value), Is.EqualTo(ResultCode.Ok));
                Assert.That(explain.BindValue(1, value), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered", literal + "/" + value.Type);
                string actualPlan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                Assert.That(actualPlan.Contains("INDEX partial", StringComparison.Ordinal), Is.EqualTo(indexed), actualPlan);
                string explained = string.Join('\n', Read(explain).Select(r => r[3].ToValue()));
                Assert.That(explained.Contains("INDEX partial", StringComparison.Ordinal), Is.EqualTo(indexed), explained);
                Assert.That(explain.Reset(), Is.EqualTo(ResultCode.Ok));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(indexed ? 0 : 1));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Assert.That(statement.GetStatus(StatementStatus.Reprepares), stable ? Is.Zero : Is.Positive);
            Assert.That(statement.ClearBindings(), Is.EqualTo(ResultCode.Ok));
            Assert.That(Read(statement), Is.Empty);
            Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)), Does.Not.Contain("INDEX partial"));
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }
}
