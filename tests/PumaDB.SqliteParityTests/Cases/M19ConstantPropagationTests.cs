extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using System.Text.Json;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ConstantPropagationTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19ConstantPropagationTests.cs", StringComparison.Ordinal));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalGraphsRetainExactNativePlansAndActualManagedWork(JsonElement item, Durability mode)
    {
        bool union = item.GetProperty("id").GetString() == "whereL-110";
        WithDatabases(mode, (db, native) =>
        {
            string sql = item.GetProperty("sql").GetString()!;
            Both(item.GetProperty("setupSql").GetString()!);
            var parameters = union ? new Dictionary<string, object> { ["?1"] = DBNull.Value } : null;
            Assert.That(Words(NativeGraph(native, sql, parameters)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            if (union) statement.BindNull(1);
            Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            if (union) return; // Its full populated/rebinding companion follows below.
            Both("WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t1 SELECT x,x,x,x,x FROM n;" +
                "INSERT INTO t2 SELECT * FROM t1;INSERT INTO t3 SELECT * FROM t1");
            for (int repeat = 0; repeat < 2; repeat++) Run();
            Both("SAVEPOINT s;DELETE FROM t1 WHERE a=5"); Run();
            Both("ROLLBACK TO s;RELEASE s"); Run();
            void Run()
            {
                statement.GetStatus(StatementStatus.Sorts, true);
                statement.GetStatus(StatementStatus.FullScanSteps, true);
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.EqualTo(2048));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(1));
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                Assert.That(plan[0], Does.StartWith("SCAN t3"));
                Assert.That(plan.Count(p => p.StartsWith("SEARCH t", StringComparison.Ordinal) && p.Contains("(a=?)", StringComparison.Ordinal)), Is.EqualTo(2));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
        if (union) BoundEqualityPushesIntoBothUnionArmsBeforeIteration(mode);
    }

    [TestCase("5", Durability.Normal), TestCase("5", Durability.Full)]
    [TestCase("abs(5)", Durability.Normal), TestCase("abs(5)", Durability.Full)]
    [TestCase("?1", Durability.Normal), TestCase("?1", Durability.Full)]
    public void ConstantChainsSeekBeforeTheUnindexedInputAndAvoidSorting(string value, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INT PRIMARY KEY,b,c,d,e);CREATE TABLE t2(a INT PRIMARY KEY,f,g,h,i);" +
                "CREATE TABLE t3(a INT PRIMARY KEY,j,k,l,m);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024) INSERT INTO t1 SELECT x,x,x,x,x FROM n;" +
                "INSERT INTO t2 SELECT * FROM t1;INSERT INTO t3 SELECT * FROM t1");
            string sql = "SELECT * FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=" + value + " ORDER BY t1.a";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long? key in value == "?1" ? new long?[] { 5, 0, 1024, 9999, null, 5 } : new long?[] { 5, 5 })
            {
                if (value == "?1") statement.BindValue(1, key is { } integer ? SqlValue.FromInteger(integer) : SqlValue.Null);
                var parameters = value == "?1" ? new Dictionary<string, object> { ["?1"] = (object?)key ?? DBNull.Value } : null;
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero, "whereL-120/121 constant chains prove the output order");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.EqualTo(key is >= 1 and <= 1024 ? 1024 : 0),
                    "An absent first indexed key must not scan the 1,024-row unindexed input");
                var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                Assert.That(plan[0], Does.StartWith("SEARCH t1 USING INDEX sqlite_autoindex_t1_1 (a=?)"));
                Assert.That(plan[1], Does.StartWith("SEARCH t2 USING INDEX sqlite_autoindex_t2_1 (a=?)"));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("SAVEPOINT s;DELETE FROM t1 WHERE a=5");
            if (value == "?1") statement.Bind(1, 5L);
            Compare.Rows(Query(native, sql, value == "?1" ? new Dictionary<string, object> { ["?1"] = 5L } : null), Read(statement), "ordered");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
            Both("ROLLBACK TO s;RELEASE s");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ConstantBuiltinJoinPredicatesReuseRowsAndResetTheirCache(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a INT PRIMARY KEY,b,c);CREATE TABLE t2(a INT PRIMARY KEY,b,c);" +
                "CREATE TABLE t3(a INT PRIMARY KEY,j,k);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t1 SELECT x,x,x FROM n;" +
                "INSERT INTO t2 SELECT * FROM t1;INSERT INTO t3 SELECT * FROM t1";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT * FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=abs(?1) ORDER BY t1.a";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long key in new long[] { -5, -2048, -5 })
            {
                statement.Bind(1, key);
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = key }), Read(statement), "ordered");
                statement.Reset();
                long before = GC.GetAllocatedBytesForCurrentThread();
                int rows = 0; ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                {
                    rows++;
                    Assert.That(statement.GetInt64(0), Is.EqualTo(-key));
                }
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(code, Is.EqualTo(ResultCode.Done));
                Assert.That(rows, Is.EqualTo(1));
                // A private scan buffer must not become 2,048 owned join rows.
                Assert.That(allocated, Is.LessThan(64_000), "Constant builtins retain lazy per-execution caching, not per-row ownership");
                statement.Reset();
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void BoundEqualityPushesIntoBothUnionArmsBeforeIteration(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INT PRIMARY KEY,b,c,d,e);CREATE TABLE t2(a INT PRIMARY KEY,f,g,h,i);" +
                "CREATE TABLE t3(a INT PRIMARY KEY,j,k,l,m);" +
                "CREATE VIEW v4 AS SELECT * FROM t2 UNION ALL SELECT * FROM t3;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<2048) INSERT INTO t1 SELECT x,x,x,x,x FROM n;" +
                "INSERT INTO t2 SELECT * FROM t1;INSERT INTO t3 SELECT * FROM t1");
            const string sql = "SELECT * FROM t1,v4 WHERE t1.a=?1 AND v4.a=t1.a";
            using var statement = db.Prepare(sql).Statement!;
            foreach (long? key in new long?[] { 5, 2048, 9999, null, 5 })
            {
                statement.BindValue(1, key is { } integer ? SqlValue.FromInteger(integer) : SqlValue.Null);
                Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = (object?)key ?? DBNull.Value }), Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(2),
                    "Only matching derived rows may be visited; neither 2,048-row UNION arm may be scanned");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                var plan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                Assert.That(plan, Does.Contain("SEARCH t2 USING INDEX sqlite_autoindex_t2_1 (a=?)"));
                Assert.That(plan, Does.Contain("SEARCH t3 USING INDEX sqlite_autoindex_t3_1 (a=?)"));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("SAVEPOINT s;DELETE FROM t2 WHERE a=5");
            statement.Bind(1, 5L);
            Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = 5L }), Read(statement), "multiset");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(1));
            Both("ROLLBACK TO s;RELEASE s");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void VolatileAndApplicationCallsRetainTheirEvaluationBoundary(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INT PRIMARY KEY);CREATE TABLE t2(a INT PRIMARY KEY);CREATE TABLE t3(j);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<16) INSERT INTO t1 SELECT x FROM n;" +
                "INSERT INTO t2 SELECT * FROM t1;INSERT INTO t3 SELECT * FROM t1");
            int nativeCalls = 0, managedCalls = 0;
            using var callback = db.RegisterScalar("fixed", 0, (context, _) => { managedCalls++; context.SetResult(5L); }, FunctionFlags.Deterministic);
            native.CreateFunction("fixed", () => { nativeCalls++; return 5L; }, isDeterministic: true);
            using var volatileCallback = db.RegisterScalar("tick", 0, (context, _) => { managedCalls++; context.SetResult(5L); });
            native.CreateFunction("tick", () => { nativeCalls++; return 5L; });
            foreach (string value in new[] { "fixed()", "tick()", "coalesce(5,tick())" })
            {
                string sql = "SELECT t1.a,t2.a,t3.j FROM t1,t2,t3 WHERE t1.a=t2.a AND t2.a=t3.j AND t3.j=" + value + " ORDER BY t1.a";
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    if (value == "fixed()")
                    {
                        // SQLite duplicates deterministic constant calls for
                        // its three propagated terms. PumaDB shares its existing
                        // per-execution constant cache and does not duplicate
                        // application callbacks in this optimization.
                        Assert.That(nativeCalls, Is.EqualTo(3));
                        Assert.That(managedCalls, Is.EqualTo(1));
                    }
                    else Assert.That(managedCalls, Is.EqualTo(nativeCalls), value);
                    if (value == "coalesce(5,tick())")
                    {
                        Assert.That(managedCalls, Is.Zero);
                        Assert.That(statement.GetQueryPlan().First().Detail, Does.StartWith("SCAN t3"));
                        Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(1));
                    }
                    statement.Reset();
                }
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PropagatedValuesPreserveAffinityCollationAndDuplicateBoundaries(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string values = "(1,NULL),(2,5),(3,5.0),(4,'5'),(5,'5.0'),(6,'005'),(7,'5e0'),(8,'abc'),(9,'ABC')," +
                "(10,X'35'),(11,9223372036854775807),(12,'9223372036854775807'),(13,9007199254740993),(14,9007199254740992.0)";
            foreach (string left in new[] { "BLOB", "TEXT", "NUMERIC", "INTEGER", "REAL" })
            foreach (string right in new[] { "BLOB", "TEXT", "NUMERIC", "INTEGER", "REAL" })
            {
                Both("CREATE TABLE a(id,v " + left + ");CREATE TABLE b(id,v " + right + ");INSERT INTO a VALUES" + values +
                    ";INSERT INTO b VALUES" + values + ";CREATE INDEX av ON a(v);CREATE INDEX bv ON b(v)");
                foreach (string value in new[] { "NULL", "5", "5.0", "'005'", "abs(5)", "'abc' COLLATE NOCASE", "X'35'", "9223372036854775807", "9007199254740992.0" })
                foreach (bool reverse in new[] { false, true })
                {
                    string sql = "SELECT a.id,b.id,a.v,b.v FROM a,b WHERE " + (reverse ? "b.v=a.v AND " + value + "=b.v" : "a.v=b.v AND b.v=" + value) + " ORDER BY a.id,b.id";
                    Compare.Rows(Query(native, sql), db.Query(sql).Select(row => row.Select(CellValue).ToArray()).ToArray(), "ordered", left + "/" + right + "/" + value);
                }
                Both("DROP TABLE a;DROP TABLE b");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
