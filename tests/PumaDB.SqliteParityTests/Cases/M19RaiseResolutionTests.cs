extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19RaiseResolutionTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (string context in new[] { "SELECT {0}", "VALUES({0})", "CREATE TABLE t5 AS SELECT {0}" })
        foreach (string expression in new[]
        {
            "RAISE(ABORT,a)", "RAISE(FAIL,no_such_function())", "RAISE(ROLLBACK,abs(1,2))",
            "RAISE(ABORT,(SELECT x FROM missing))", "RAISE(ABORT,spy())", "RAISE(IGNORE)"
        }) yield return new TestCaseData(string.Format(context, expression), mode);
    }

    [TestCaseSource(nameof(Cases))]
    public void RaiseMessageNamesAreResolvedBeforeTriggerContextIsChecked(string sql, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            int nativeCalls = 0, managedCalls = 0;
            native.CreateFunction("spy", () => { nativeCalls++; return "message"; });
            using var function = db.RegisterScalar("spy", 0, (context, _) => { managedCalls++; context.SetResult(SqlValue.FromText("message")); });
            int nativeCode = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
            using (ns)
            {
                string expected = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
                Assert.That(nativeCode, Is.EqualTo(1));
                if (sql == "CREATE TABLE t5 AS SELECT RAISE(ABORT,a)")
                    Assert.That(expected, Is.EqualTo("no such column: a"), "Original colname-9.410 golden");
                var result = db.Prepare(sql); using var statement = result.Statement;
                if (sql.StartsWith("CREATE", StringComparison.Ordinal))
                {
                    // ControlCommand binds CTAS input at Step. Keep this
                    // existing API-phase difference explicit, before any row
                    // or catalog publication, rather than changing native's golden.
                    Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
                    Assert.That(statement!.Step(), Is.EqualTo(ResultCode.Error));
                }
                else Assert.That(result.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo(expected));
                Assert.That(managedCalls, Is.EqualTo(nativeCalls).And.Zero);
            }
            Compare.Rows(Query(native, "SELECT name FROM sqlite_schema"), db.Query("SELECT name FROM sqlite_schema").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void TriggerRaiseStillEvaluatesItsMessageAtExecutionAndRollsBackTheStatement(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(x);CREATE TRIGGER tr AFTER INSERT ON t BEGIN SELECT RAISE(ABORT,'value='||NEW.x);END;BEGIN";
            Execute(native, setup); db.Execute(setup);
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Execute(native, "INSERT INTO t VALUES(17)"));
            string error = SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string();
            var actual = Assert.Throws<EngineException>(() => db.Execute("INSERT INTO t VALUES(17)"));
            Assert.That(actual!.Code, Is.EqualTo(ResultCode.ConstraintTrigger));
            Assert.That(actual.Message, Is.EqualTo(error).And.EqualTo("value=17"));
            Compare.Rows(Query(native, "SELECT x FROM t"), db.Query("SELECT x FROM t").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Assert.That(db.AutoCommit, Is.False);
            Execute(native, "ROLLBACK"); db.Execute("ROLLBACK");
        });
    }
}
