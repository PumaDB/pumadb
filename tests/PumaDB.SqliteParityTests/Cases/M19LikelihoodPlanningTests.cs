extern alias Native;

using System.Globalization;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19LikelihoodPlanningTests
{
    [Test]
    public void AnalyzedBalancedIndexRetainsScarceKeySeeksWithoutStat4(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("a=?1", "likelihood(a=?1,0.9)", "likely(a=?1)")] string predicate)
    {
        WithDatabases(mode, (db, native) =>
        {
            // whereG-5.2/5.3: retain all 100 original inserts, then duplicate
            // the population under a second key before collecting STAT1.
            Both("CREATE TABLE t1(a,b,c);CREATE INDEX i1 ON t1(a,b)");
            for (int i = 0; i < 100; i++) Both($"INSERT INTO t1 VALUES('abc',{i},{i})");
            Both("INSERT INTO t1 SELECT 'def',b,c FROM t1;ANALYZE");
            long ticks = 0;
            db.SetProgressHandler(1, () => { ticks++; return false; });
            string sql = "SELECT * FROM t1 WHERE " + predicate;
            using var statement = db.Prepare(sql).Statement!;
            bool seek = predicate == "a=?1";
            foreach (var key in new[] { SqlValue.FromText("abc"), SqlValue.FromText("def"),
                SqlValue.FromText("absent"), SqlValue.Null, SqlValue.FromInteger(0), SqlValue.FromText("abc") })
            {
                var parameters = new Dictionary<string, object> { ["?1"] = CellValue(key).ToValue()! };
                string expected = NativeGraph(native, sql, parameters);
                Assert.That(expected.Contains("SEARCH t1 USING INDEX i1", StringComparison.Ordinal), Is.EqualTo(seek), expected);
                Assert.That(statement.BindValue(1, key), Is.EqualTo(ResultCode.Ok));
                ticks = 0;
                Compare.Rows(Query(native, sql, parameters), Read(statement), "multiset");
                long work = ticks;
                string actual = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
                Assert.That(actual.Contains("SEARCH t1 USING INDEX i1", StringComparison.Ordinal), Is.EqualTo(seek), actual);
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), seek ? Is.Zero : Is.EqualTo(200));
                if (seek && (key.Type != StorageClass.Text || key.GetText() == "absent"))
                    Assert.That(work, Is.LessThan(20), "An absent/NULL key must not visit the entire table");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            // An expired plan must lose its seek after the index disappears.
            Both("DROP INDEX i1"); statement.BindValue(1, SqlValue.FromText("abc"));
            Compare.Rows(Query(native, sql, new Dictionary<string, object> { ["?1"] = "abc" }), Read(statement), "multiset");
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.EqualTo(200));
            Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.Positive);
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void ResidualProbabilityPricesSortingTheFilteredPopulation(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("0.03", "0.5", "1.0")] string probability)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a,b,c);CREATE INDEX t1bc ON t1(b,c);ANALYZE;" +
                "INSERT INTO sqlite_stat1 VALUES('t1','t1bc','1000000 10 9');ANALYZE sqlite_master;" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<256) " +
                "INSERT INTO t1 SELECT CASE WHEN i%31=0 THEN 0 ELSE 1 END,256-i,i%4 FROM n";
            Execute(native, setup); db.Execute(setup);
            string sql = $"SELECT * FROM t1 WHERE likelihood(a=0,{probability}) ORDER BY a,b,c";
            bool sorts=NativeGraph(native,sql).Contains("B-TREE",StringComparison.Ordinal);
            Assert.That(sorts,Is.EqualTo(probability=="0.03"));
            using var statement=db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p=>p.Detail.Contains("B-TREE",StringComparison.Ordinal)),Is.EqualTo(sorts));
            Compare.Rows(Query(native,sql),Read(statement),"ordered");
            Assert.That(statement.GetStatus(StatementStatus.Sorts),sorts?Is.EqualTo(1):Is.Zero);
        });
    }

    [Test]
    public void ExplicitProbabilityCompetesWithTheClosedRangeEstimate(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("0.014", "0.016", "0.0", "1.0")] string probability)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a,b);CREATE INDEX i1 ON t1(a);CREATE INDEX i2 ON t1(b)";
            Execute(native, setup); db.Execute(setup);
            string sql = $"SELECT * FROM t1 WHERE likelihood(a=?1,{probability}) AND b BETWEEN ?2 AND ?3";
            using var statement = db.Prepare(sql).Statement!;
            var parameters = new Dictionary<string, object> { ["?1"] = 7L, ["?2"] = 3L, ["?3"] = 9L };
            string index = probability is "0.014" or "0.0" ? "i1 (a=?)" : "i2 (b>? AND b<?)";
            Assert.That(NativeGraph(native, sql, parameters), Does.Contain(index));
            Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)), Does.Contain(index));
            const string rows = "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<128) " +
                "INSERT INTO t1 SELECT i%11,i%17 FROM n;INSERT INTO t1 VALUES(NULL,5),(7,NULL),('7',5),(7,5)";
            Execute(native, rows); db.Execute(rows);
            foreach (var key in new[] { SqlValue.FromInteger(7), SqlValue.Null, SqlValue.FromText("7") })
            {
                statement.BindValue(1, key); statement.Bind(2, 3L); statement.Bind(3, 9L);
                parameters["?1"] = CellValue(key).ToValue()!;
                Compare.Rows(Query(native, sql, parameters), Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, reset: true), Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [Test]
    public void AnalyzedProbabilityCompetesWithEveryDefaultPrefixEstimate(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Range(1, 10)] int terms)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a,b,c,d,e,f,g,h,i,j,k,l,m,n,o,p,q,r,s,t);" +
                "CREATE INDEX i1 ON t1(k,l,m,n,o,p,q,r,s,t)";
            Execute(native, setup); db.Execute(setup);
            // cost-9.2 uses 100 independent DEFAULT VALUES inserts, then
            // analyzes i1 before creating the competing, unanalyzed i2.
            for (int i = 0; i < 100; i++) { Execute(native, "INSERT INTO t1 DEFAULT VALUES"); db.Execute("INSERT INTO t1 DEFAULT VALUES"); }
            const string analyzed = "ANALYZE;CREATE INDEX i2 ON t1(a,b,c,d,e,f,g,h,i,j)";
            Execute(native, analyzed); db.Execute(analyzed);
            int rows = terms switch { 1 or 2 => 10, 3 => 8, 4 or 5 => 7, _ => 5 };
            foreach (int delta in new[] { -1, 1 })
            {
                string probability = ((rows + delta) / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
                string sql = $"SELECT * FROM t1 WHERE likelihood(k=?1,{probability}) AND " +
                    string.Join(" AND ", Enumerable.Range(0, terms).Select(i => $"{(char)('a' + i)}=?{i + 2}"));
                var parameters = Enumerable.Range(1, terms + 1).ToDictionary(i => "?" + i, _ => (object)DBNull.Value);
                string index = delta < 0 ? "INDEX i1" : "INDEX i2";
                Assert.That(NativeGraph(native, sql, parameters), Does.Contain(index));
                using var statement = db.Prepare(sql).Statement!;
                Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)), Does.Contain(index));
                Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.Zero);
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void HintsKeepResidualTermsCollationsAndOverriddenCallbacks(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a TEXT COLLATE NOCASE,b,c);CREATE INDEX ia ON t(a);" +
                "CREATE INDEX ib ON t(b);INSERT INTO t VALUES('a',1,8),('A',2,9),('b',3,10),(NULL,NULL,11),('c',4,NULL)";
            Execute(native, setup); db.Execute(setup);
            string[] predicates = ["likely(a='a')", "unlikely(a IS NULL)", "likelihood(b BETWEEN 1 AND 2,0.01)",
                "likelihood(a='a' AND c=9,0.01)", "likelihood(a='a' OR c=10,0.01)",
                "likely(unlikely(a='a'))", "likelihood('A' COLLATE BINARY=a,0.01)",
                "likelihood(a='A' COLLATE BINARY,0.01)", "likelihood(b IN(1,3,NULL),0.01)",
                "likelihood(b>=2,0.01) AND likelihood(b<=3,0.8)"];
            foreach (string predicate in predicates)
            {
                string sql = "SELECT a,b,c FROM t WHERE " + predicate;
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "multiset", predicate);
            }
            using var held = db.Prepare("SELECT a,b,c FROM t WHERE likely(b=1)").Statement!;
            Compare.Rows(Query(native, held.Sql), Read(held), "multiset");
            Assert.That(held.Reset(), Is.EqualTo(ResultCode.Ok));
            int managedCalls = 0, nativeCalls = 0;
            using var function = db.RegisterScalar("likely", 1, (context, args) =>
            { managedCalls++; context.SetResult(SqlValue.FromInteger(1)); });
            native.CreateFunction("likely", (object? value) => { nativeCalls++; return 1L; });
            Compare.Rows(Query(native, held.Sql), Read(held), "multiset");
            Assert.That((managedCalls, nativeCalls), Is.EqualTo((5, 5)), "A replacement function is not a planner hint");
            Assert.That(held.GetStatus(StatementStatus.Reprepares), Is.Positive);
        });
    }
}
