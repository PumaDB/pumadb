extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OrderedPrefixTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void EmptySkipPrefixDoesNotEvaluateItsInSubquery(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a,b,c);CREATE INDEX idx ON t(a,b,c);ANALYZE;" +
                "INSERT INTO sqlite_stat1 VALUES('t','idx','10000 5000 2000 10');ANALYZE sqlite_master";
            Execute(native, setup); db.Execute(setup);
            int managedCalls = 0, nativeCalls = 0;
            using var callback = db.RegisterScalar("tracked", 0, (context, _) =>
                { managedCalls++; context.SetResult(1L); });
            native.CreateFunction<long>("tracked", () => { nativeCalls++; return 1L; });
            foreach (string expression in new[] { "abs(-9223372036854775808)", "tracked()" })
            foreach (string order in new[] { "a,b,c", "a DESC,b DESC,c DESC", "a,b NULLS LAST,c" })
            {
                string sql = "SELECT a,b,c FROM t INDEXED BY idx WHERE b IN(SELECT " + expression + ") ORDER BY " + order;
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    nativeCalls = managedCalls = 0;
                    var expected = Query(native, sql);
                    Assert.That(expected, Is.Empty);
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(nativeCalls, Is.Zero);
                    Assert.That(managedCalls, Is.Zero);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            Execute(native, "INSERT INTO t VALUES(1,2,3)"); db.Execute("INSERT INTO t VALUES(1,2,3)");
            foreach (string expression in new[] { "abs(-9223372036854775808)", "tracked()" })
            {
                string sql = "SELECT a,b,c FROM t INDEXED BY idx WHERE a IN(SELECT NULL) " +
                    "AND b IN(SELECT " + expression + ") ORDER BY a,b,c";
                nativeCalls = managedCalls = 0;
                Assert.That(Query(native, sql), Is.Empty);
                Assert.That(db.Query(sql), Is.Empty);
                Assert.That(nativeCalls, Is.Zero);
                Assert.That(managedCalls, Is.Zero);
            }
        });
    }

    [TestCase(false, Durability.Normal), TestCase(true, Durability.Normal)]
    [TestCase(false, Durability.Full), TestCase(true, Durability.Full)]
    public void OriginalSkipScanPopulationStreamsItsProvenIndexOrder(bool withoutRowid, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a TEXT,b INT,c INT,d INT,PRIMARY KEY(a,b,c))" +
                (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "INSERT INTO t VALUES('abc',123,4,5),('abc',234,5,6),('abc',234,6,7),('abc',345,7,8)," +
                "('def',567,8,9),('def',345,9,10),('bcd',100,6,11);ANALYZE;" +
                "UPDATE sqlite_stat1 SET stat='10000 5000 2000 10';ANALYZE sqlite_master");
            foreach (string sql in new[]
            {
                "SELECT a,b,c,d FROM t WHERE d<>99 AND b=345 ORDER BY a",
                "SELECT a,b,c,d FROM t WHERE d<>99 AND b=345 ORDER BY a DESC",
                "SELECT a,b,c,d FROM t WHERE c=6 ORDER BY a,b,c",
                "SELECT a,b,c,d FROM t WHERE c IN(7,6,6,NULL) ORDER BY a,b,c",
                "SELECT a,b,c,d FROM t WHERE c BETWEEN 6 AND 7 ORDER BY a,b,c",
                "SELECT a,b,c,d FROM t WHERE b IN(345,234,234,NULL) AND c BETWEEN 6 AND 7 ORDER BY a,b"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(NativeGraph(native, sql), Does.Not.Contain("ORDER BY"), sql);
                Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero, sql);
                Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("ORDER BY")), Is.False, sql);
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    [Test]
    public void OrderedPrefixesRetainDirectionBoundsSpillAndReset(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool withoutRowid,
        [Values(false, true)] bool mixedDirection)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a,b,c,label)" + (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<239) " +
                "INSERT INTO t SELECT x,x%3,(x/3)%20,x,'row-'||x FROM n;" +
                "CREATE TABLE keys(k);INSERT INTO keys VALUES(2),(0),(1),(1),(NULL);" +
                "WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<1050) INSERT INTO keys SELECT x FROM n;" +
                "CREATE INDEX idx ON t(a,b" + (mixedDirection ? " DESC" : "") + ",c);ANALYZE;" +
                "UPDATE sqlite_stat1 SET stat='10000 5000 2000 10' WHERE idx='idx';ANALYZE sqlite_master");
            foreach (bool reverse in new[] { false, true })
            foreach (string access in new[] { "in", "query", "skip", "skip-in", "skip-range", "fixed-skip" })
            {
                string ac = reverse ? " DESC" : " ASC", b = reverse ^ mixedDirection ? " DESC" : " ASC";
                string where = access switch
                {
                    "in" => "a IN(2,0,1,1,NULL)", "query" => "a IN(SELECT k FROM keys)",
                    "skip" => "b=10", "skip-in" => "c IN(137,17,17,NULL)",
                    "skip-range" => "c BETWEEN 130 AND 140", _ => "a=?1 AND c=137"
                };
                string order = access == "fixed-skip" ? "b" + b + ",c" + ac :
                    access == "skip" ? "a" + ac + ",c" + ac : "a" + ac + ",b" + b + ",c" + ac;
                foreach (string limit in new[] { "", " LIMIT 1", " LIMIT 5 OFFSET 2" })
                {
                    string sql = "SELECT a,b,c,label FROM t INDEXED BY idx WHERE " + where + " ORDER BY " + order + limit;
                    using var statement = db.Prepare(sql).Statement!;
                    foreach (long? bound in access == "fixed-skip" ? new long?[] { 1, 2, null, 99, 1 } : [null])
                    {
                        if (bound is { } value) statement.Bind(1, value); else if (access == "fixed-skip") statement.BindNull(1);
                        Compare.Rows(Query(native, sql.Replace("?1", bound?.ToString() ?? "NULL", StringComparison.Ordinal)),
                            Read(statement), "ordered");
                        Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero, sql);
                        if (access == "query") Assert.That(statement.GetStatus(StatementStatus.SpillBytes, true), Is.Positive);
                        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    }
                }
            }
            foreach (string sql in new[]
            {
                "SELECT a,b,c FROM t INDEXED BY idx WHERE a IN(2,1,0) ORDER BY b,a,c",
                "SELECT a,b,c FROM t INDEXED BY idx WHERE (a,b) IN(VALUES(1,2),(2,3)) ORDER BY a,b,c",
                "SELECT a,b,c FROM t INDEXED BY idx WHERE a IN(0,1,2) ORDER BY a,b,c DESC"
            })
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        }, queryMemoryBytes: 1024);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void SimultaneousOrderedSetsRemainIndependentAcrossResetAndRollback(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a TEXT COLLATE NOCASE,b,id INTEGER PRIMARY KEY);" +
                "INSERT INTO t VALUES('A',2,1),('a',1,2),('B',3,3),('c',4,4);CREATE INDEX idx ON t(a,b);" +
                "CREATE TABLE keys(k);INSERT INTO keys VALUES('c'),('a'),('A'),(NULL);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO keys SELECT 'z'||x FROM n");
            const string sql = "SELECT a,b,id FROM t INDEXED BY idx WHERE a IN(SELECT k FROM keys) ORDER BY a,b";
            using var first = db.Prepare(sql).Statement!;
            using var second = db.Prepare(sql).Statement!;
            for (int phase = 0; phase < 3; phase++)
            {
                var expected = Query(native, sql);
                Assert.That(first.Step(), Is.EqualTo(ResultCode.Row));
                var initial = Enumerable.Range(0, 3).Select(i => CellValue(first.CopyValue(i))).ToArray();
                Compare.Rows(expected, Read(second), "ordered");
                var current = Enumerable.Range(0, 3).Select(i => CellValue(first.CopyValue(i))).ToArray();
                Compare.Rows([initial], [current], "ordered");
                Compare.Rows(expected, new[] { initial }.Concat(Read(first)).ToArray(), "ordered");
                Assert.That(first.GetStatus(StatementStatus.SpillBytes, true), Is.Positive);
                Assert.That(first.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(first.Reset(), Is.EqualTo(ResultCode.Ok));
                Assert.That(second.Reset(), Is.EqualTo(ResultCode.Ok));
                if (phase == 0) Both("SAVEPOINT changed;INSERT INTO keys VALUES('b');UPDATE t SET b=8 WHERE id=2");
                if (phase == 1) Both("ROLLBACK TO changed;RELEASE changed");
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        }, queryMemoryBytes: 1024);
    }
}
