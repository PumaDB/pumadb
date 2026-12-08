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
internal sealed class M19ScalarSeekTests
{
    [Test]
    public void ScalarSeekBoundsRetainNullFirstRowRebindingAndCorrelation(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("extremum", "indexed", "empty", "null", "first", "correlated")] string shape)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,v TEXT);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) " +
                "INSERT INTO t SELECT x,x%8,printf('v%d',x) FROM n;CREATE INDEX ik ON t(k);" +
                "CREATE TABLE empty(id INTEGER PRIMARY KEY,k);CREATE TABLE r(id INTEGER PRIMARY KEY,k);" +
                "INSERT INTO r VALUES(1,3),(2,5),(3,NULL)";
            Both(setup);
            string sql = shape switch
            {
                "extremum" => "SELECT id,v FROM t WHERE id=(SELECT max(id) FROM t WHERE id>=?1)",
                "indexed" => "SELECT id,v FROM t WHERE k=(SELECT k FROM r WHERE id=?1) ORDER BY id",
                "empty" => "SELECT id,v FROM t WHERE id=(SELECT id FROM empty)",
                "null" => "SELECT id,v FROM t WHERE id=(SELECT NULL)",
                "first" => "SELECT id,v FROM t WHERE id=(SELECT id FROM r ORDER BY id DESC)",
                _ => "SELECT id,v FROM t WHERE k=(SELECT r.k FROM r WHERE r.id=t.id) ORDER BY id"
            };
            using var statement = db.Prepare(sql).Statement!;
            foreach (long key in new long[] { 1, 2, 3, 9999 })
            {
                var parameters = new Dictionary<string, object>();
                if (sql.Contains("?1", StringComparison.Ordinal)) { statement.Bind(1, key); parameters["?1"] = key; }
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
                if (shape != "correlated")
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(3));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("SAVEPOINT s;INSERT INTO t VALUES(4096,3,'new');INSERT INTO empty VALUES(4096,3);DELETE FROM r WHERE id=3");
            Check(); Both("ROLLBACK TO s;RELEASE s"); Check();
            void Check()
            {
                var parameters = new Dictionary<string, object>();
                if (sql.Contains("?1", StringComparison.Ordinal)) { statement.Bind(1, 1L); parameters["?1"] = 1L; }
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered"); statement.Reset();
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void UncorrelatedCallbackBoundExecutesAtNativePhaseOnEmptyAndPopulatedTables(
        [Values(false, true)] bool empty, [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,v)" +
                (empty ? "" : ";INSERT INTO t VALUES(1,'one'),(2,'two')");
            Execute(native, setup); db.Execute(setup);
            int managedCalls = 0, nativeCalls = 0; long? bound = 1;
            using var registration = db.RegisterScalar("seek_bound", 0, (context, args) =>
            { managedCalls++; if (bound is { } value) context.SetResult(value); else context.SetNull(); });
            native.CreateFunction("seek_bound", () => { nativeCalls++; return bound; });
            const string sql = "SELECT v FROM t WHERE id=(SELECT seek_bound())";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long? value in new long?[] { 1, 2, null, 3 })
            {
                bound = value; managedCalls = nativeCalls = 0;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [Test]
    public void StoredExpressionExtremaDoNotReinvokeTheirDeterministicCallback(
        [Values(false, true)] bool descending, [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedCalls = 0, nativeCalls = 0;
            using var registration = db.RegisterScalar("twice", 1, (context, args) =>
            { managedCalls++; if (args[0].Type == PumaDB.Values.StorageClass.Null) context.SetNull(); else context.SetResult(args[0].ToInteger() * 2); }, FunctionFlags.Deterministic);
            native.CreateFunction("twice", (long? value) => { nativeCalls++; return value * 2; }, isDeterministic: true);
            string setup = "CREATE TABLE t(x);INSERT INTO t VALUES(3),(NULL),(1),(2);" +
                "CREATE INDEX ix ON t(twice(x)" + (descending ? " DESC" : "") + ")";
            Execute(native, setup); db.Execute(setup);
            foreach (string aggregate in new[] { "min", "max" })
            {
                string sql = "SELECT " + aggregate + "(twice(x)) FROM t";
                using var statement = db.Prepare(sql).Statement!;
                managedCalls = nativeCalls = 0;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That((managedCalls, nativeCalls), Is.EqualTo((0, 0)));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(1));
                statement.Reset();
            }
        });
    }
}
