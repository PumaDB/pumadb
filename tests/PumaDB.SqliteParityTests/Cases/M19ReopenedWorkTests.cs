extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ReopenedWorkTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ExistsLookupPreservesNullsBindingsResetAndRollbackWithLinearWork(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("""
                CREATE TABLE outer_rows(a);
                CREATE TABLE inner_rows(b);
                WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1000)
                  INSERT INTO outer_rows SELECT x FROM n;
                INSERT INTO outer_rows VALUES(NULL);
                WITH RECURSIVE n(x) AS(VALUES(10) UNION ALL SELECT x+10 FROM n WHERE x<1000)
                  INSERT INTO inner_rows SELECT x FROM n;
                INSERT INTO inner_rows VALUES(NULL),(NULL);
                """);
            foreach (string equality in new[] { "=", "IS" })
            {
                string sql = $"SELECT count(*) FROM outer_rows WHERE EXISTS(SELECT 1 FROM inner_rows WHERE b {equality} a AND b IS NOT ?1)";
                using var statement = db.Prepare(sql).Statement!;
                foreach (long omitted in new[] { 10L, 20L, 2000L })
                {
                    statement.Bind(1, omitted);
                    Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = omitted }), Read(statement), "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(1104));
                    Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows, true), Is.EqualTo(omitted==20?103:102));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    Both(omitted == 10 ? "SAVEPOINT s;INSERT INTO inner_rows VALUES(1)" :
                        omitted == 20 ? "ROLLBACK TO s;RELEASE s" : "SELECT 1");
                }
            }
            const string unindexed = "SELECT count(*) FROM outer_rows WHERE EXISTS(SELECT 1 FROM inner_rows WHERE b=a)";
            Both("PRAGMA automatic_index=OFF");
            using var fallback = db.Prepare(unindexed).Statement!;
            Compare.Rows(Query(native, unindexed), Read(fallback), "ordered");
            Assert.That(fallback.GetStatus(StatementStatus.FullScanSteps), Is.GreaterThan(90000),
                "The negative control must detect the repeated inner scans that the lookup removes.");
            void Both(string sql) { db.Execute(sql); Execute(native, sql); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void InQueryUsesDeclaredIndexAsItsInputGrows(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = """
                CREATE TABLE t1(x INTEGER,y INTEGER,z TEXT);
                CREATE INDEX t1i1 ON t1(y,z);
                INSERT INTO t1 VALUES(1,2,'three');
                WITH RECURSIVE n(x) AS(VALUES(2) UNION ALL SELECT x+1 FROM n WHERE x<4096)
                  INSERT INTO t1 SELECT x,x+10000,'other' FROM n;
                CREATE TABLE t2(a INTEGER,b TEXT);
                INSERT INTO t2 VALUES(2,'two');
                ANALYZE;
                UPDATE sqlite_stat1 SET stat='250000 50000 30' WHERE idx='t1i1';
                ANALYZE sqlite_schema;
                """;
            db.Execute(setup); Execute(native, setup);
            const string sql = "SELECT * FROM t1 WHERE y IN(SELECT a FROM t2)";
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)),
                Does.Contain("SEARCH t1 USING INDEX t1i1"));
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(1));
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
        });
    }

    [TestCase(Durability.Normal, 2097152), TestCase(Durability.Full, 2097152)]
    [TestCase(Durability.Normal, 1024), TestCase(Durability.Full, 1024)]
    public void OriginalGroupedIndexExpressionsAreNotReevaluated(Durability mode, int memoryBytes)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedCalls = 0, nativeCalls = 0;
            static long Extract(string json) { using var value = JsonDocument.Parse(json); return value.RootElement.GetProperty("x").GetInt64(); }
            native.CreateFunction("observed_extract", (string json, string path) => { nativeCalls++; return Extract(json); }, isDeterministic: true);
            using var registration = db.RegisterScalar("observed_extract", 2, (context, args) =>
            { managedCalls++; context.SetResult(Extract(args[0].GetText())); }, FunctionFlags.Deterministic);
            Both("""
                CREATE TABLE t1(a INT,b TEXT,c INT,d INT);
                INSERT INTO t1 VALUES
                  (1,'{"x":1}',12,3),(1,'{"x":2}',4,5),(1,'{"x":1}',6,11),
                  (2,'{"x":1}',22,3),(2,'{"x":2}',4,5),(3,'{"x":1}',6,7);
                CREATE TABLE t2(y);INSERT INTO t2 VALUES(9);
                """);
            foreach (string keys in new[] { "d,a,observed_extract(b,'x'),c", "a,d,observed_extract(b,'x'),c" })
            {
                Both("CREATE INDEX t1x ON t1(" + keys + ")");
                foreach (string shape in keys.StartsWith("d", StringComparison.Ordinal)
                             ? new[] { "ordinary", "cross", "unary-group" } : new[] { "ordinary", "repeat" })
                {
                    string sql = "SELECT " + (shape == "cross" ? "if(a,a,y)" : "a") +
                        ",sum(1),sum(CASE WHEN observed_extract(b,'x')=1 THEN 1 END),sum(c)," +
                        "sum(CASE WHEN observed_extract(b,'x')=1 THEN c END) FROM " +
                        (shape == "cross" ? "t2 CROSS JOIN t1" : "t1") +
                        " WHERE d BETWEEN 0 AND 10 GROUP BY " + (shape == "unary-group" ? "+a" : "a");
                    nativeCalls = managedCalls = 0;
                    using var statement = db.Prepare(sql).Statement!;
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That((managedCalls, nativeCalls), Is.EqualTo((0, 0)), shape);
                }
                Both("DROP INDEX t1x");
            }
            nativeCalls = managedCalls = 0;
            const string control = "SELECT observed_extract(b,'x') FROM t1 NOT INDEXED";
            Compare.Rows(Query(native, control), db.Query(control).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Assert.That((managedCalls, nativeCalls), Is.EqualTo((6, 6)), "The callback instrumentation must observe real recomputation.");
            void Both(string sql) { db.Execute(sql); Execute(native, sql); }
        }, queryMemoryBytes: memoryBytes);
    }

    [TestCase(Durability.Normal, 2097152), TestCase(Durability.Full, 2097152)]
    [TestCase(Durability.Normal, 1024), TestCase(Durability.Full, 1024)]
    public void StoredExpressionSorterKeepsDenseCellsAcrossMemoryAndSpill(Durability mode, int memoryBytes)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedCalls = 0, nativeCalls = 0;
            static long Extract(string json, string path)
            {
                using var value = JsonDocument.Parse(json);
                return value.RootElement.GetProperty(path).GetInt64();
            }
            native.CreateFunction("observed_extract", (string json, string path) =>
            { nativeCalls++; return Extract(json, path); }, isDeterministic: true);
            using var registration = db.RegisterScalar("observed_extract", 2, (context, args) =>
            { managedCalls++; context.SetResult(Extract(args[0].GetText(), args[1].GetText())); }, FunctionFlags.Deterministic);
            const string setup = """
                CREATE TABLE t(a,b,c,d);
                WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<6000)
                  INSERT INTO t SELECT x%100,json_object('x',x%2+1,'y',x%7),x%23,x%13 FROM n;
                CREATE INDEX ix ON t(a,d,observed_extract(b,'x'),c,observed_extract(b,'y'));
                ANALYZE;
                """;
            db.Execute(setup); Execute(native, setup);
            // Unary grouping retains the sorter even if ordered-group planning improves.
            // Two distinct stored expressions and repeated x uses exercise slot reuse.
            const string sql = """
                SELECT a,sum(CASE WHEN observed_extract(b,'x')=1 THEN 1 END),
                  sum(CASE WHEN observed_extract(b,'x')=1 THEN c END),sum(observed_extract(b,'y'))
                FROM t WHERE d BETWEEN 0 AND 10 GROUP BY +a
                """;
            managedCalls = nativeCalls = 0;
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That((managedCalls, nativeCalls), Is.EqualTo((0, 0)));
            Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)),
                Does.Contain("COVERING INDEX ix").And.Contain("SKIP-SCAN"));
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.EqualTo(1));
            Assert.That(statement.GetStatus(StatementStatus.SpillBytes),
                memoryBytes == 1024 ? Is.GreaterThan(0) : Is.Zero,
                "Only the deliberately small budget should spill these dense stored-expression rows.");
        }, queryMemoryBytes: memoryBytes);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void GroupedJsonIndexRetainsTheOriginalSearchAndSorterWork(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = """
                CREATE TABLE t3(x);
                CREATE INDEX i3 ON t3(json_extract(x,'$.a'),json_extract(x,'$.b'));
                INSERT INTO t3 VALUES('{"b":"alpha"}'),('{"b":"beta"}'),('{"b":"gamma"}'),
                  ('{"a":null,"b":"alpha"}'),('{"a":1,"b":"excluded"}'),('{"a":null,"b":null}');
                """;
            db.Execute(setup); Execute(native, setup);
            const string sql = """
                SELECT json_extract(x,'$.b') FROM t3
                WHERE json_extract(x,'$.b') IS NOT NULL AND json_extract(x,'$.a') IS NULL
                GROUP BY json_extract(x,'$.b') COLLATE nocase
                ORDER BY json_extract(x,'$.b') COLLATE nocase
                """;
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)),
                Does.Contain("SEARCH t3 USING COVERING INDEX i3 (<expr>=?)"));
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.EqualTo(1));
            // The companion must detect the table scan if indexed access is removed.
            string unindexed = sql.Replace("FROM t3", "FROM t3 NOT INDEXED", StringComparison.Ordinal);
            using var fallback = db.Prepare(unindexed).Statement!;
            Compare.Rows(Query(native, unindexed), Read(fallback), "ordered");
            Assert.That(fallback.GetStatus(StatementStatus.FullScanSteps), Is.GreaterThanOrEqualTo(5));
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PreparationAndSavepointDoNotAcquireUnreferencedSnapshots(Durability mode)
    {
        const string fixture = """
            db eval {CREATE TABLE t(x);INSERT INTO t VALUES(1);ATTACH 'aux.db' AS aux;
                     CREATE TABLE aux.u(x);INSERT INTO aux.u VALUES(10);PRAGMA aux.journal_mode=WAL}
            sqlite3 observer test.db
            sqlite3 auxiliary aux.db
            do_test lazy_savepoint {
              db eval {SAVEPOINT s}
              list [sqlite3_txn_state db main] [sqlite3_txn_state db aux]
            } {0 0}
            do_test fresh_main {
              observer eval {INSERT INTO t VALUES(2)}
              db eval {SELECT * FROM t ORDER BY x}
            } {1 2}
            do_test fresh_aux {
              auxiliary eval {INSERT INTO u VALUES(20)}
              db eval {SELECT * FROM aux.u ORDER BY x}
            } {10 20}
            do_test held_snapshots {
              observer eval {INSERT INTO t VALUES(3)}
              auxiliary eval {INSERT INTO u VALUES(30)}
              db eval {SELECT * FROM t ORDER BY x;SELECT * FROM aux.u ORDER BY x}
            } {1 2 10 20}
            do_execsql_test released {RELEASE s;SELECT * FROM t ORDER BY x;SELECT * FROM aux.u ORDER BY x} {1 2 3 10 20 30}
            observer close
            auxiliary close
            finish_test
            """;
        var expected = Run(fixture, "native", durability: mode.ToString());
        Assert.That(Run(fixture, "puma", durability: mode.ToString()).Select(Observation), Is.EqualTo(expected.Select(Observation)));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void DurabilityPersistsAcrossResetReopenAndNewConnections(Durability mode)
    {
        int value = mode == Durability.Full ? 2 : 1;
        string fixture = """
            do_execsql_test first {PRAGMA synchronous} MODE
            db close
            sqlite3 db test.db
            do_execsql_test reopened {PRAGMA synchronous} MODE
            reset_db
            do_execsql_test reset {PRAGMA synchronous} MODE
            sqlite3 db2 another.db
            do_test second {db2 one {PRAGMA synchronous}} MODE
            db2 close
            finish_test
            """.Replace("MODE", value.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        var expected = Run(fixture, "native", durability: mode.ToString());
        Assert.That(Run(fixture, "puma", durability: mode.ToString()).Select(Observation), Is.EqualTo(expected.Select(Observation)));
    }
}
