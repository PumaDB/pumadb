using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19OrBranchAccessTests
{
    private static readonly Lazy<string> Original = new(() => File.ReadAllText(Path.Combine(Oracle.Root,
        "vendor/sqlite/source/test/where7.test")));

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (int id in new[] { 58, 288, 314, 351, 603, 766, 768, 896 })
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(id, mode).SetName($"M19OrBranchAccess[where7-2.{id}.2:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalWideIndexAlternativesRetainBoundedSearches(int id, Durability mode)
    {
        var setup = Regex.Match(Original.Value, @"do_test where7-2\.1 \{\s+db eval \{(.*?)\n  \}\n\} \{\}", RegexOptions.Singleline);
        var original = Regex.Match(Original.Value, @"do_test where7-2\." + id + @"\.2 \{\s+count_steps_sort \{(.*?)\n  \}\n\} \{(.*?) scan 0 sort 0\}", RegexOptions.Singleline);
        Assert.That(setup.Success && original.Success, Is.True, "Keep the complete pinned original population and query");
        string sql = original.Groups[1].Value;
        var golden = original.Groups[2].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => new[] { Cell.From(long.Parse(x, System.Globalization.CultureInfo.InvariantCulture)) }).ToArray();
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(setup.Groups[1].Value);
            using var statement = db.Prepare(sql).Statement!;
            Check(); Check();
            Both("SAVEPOINT s;UPDATE t3 SET b=223,c=1 WHERE a=1"); Check(goldenRows: false);
            Both("ROLLBACK TO s;RELEASE s"); Check();
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            void Check(bool goldenRows = true)
            {
                var expected = Query(native, sql);
                if (goldenRows) Compare.Rows(golden, expected, "multiset");
                long visits = 0;
                db.SetProgressHandler(1, () => { visits++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, actual, "multiset");
                Assert.That(statement.GetQueryPlan().Any(p => p.Detail == "MULTI-INDEX OR"), Is.True);
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                Assert.That(visits, Is.LessThan(100), "Seek alternatives must visit fewer rows than the complete 100-row table");
                Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var originalStatement), Is.Zero);
                using (originalStatement)
                {
                    int code;
                    while ((code = SQLitePCL.raw.sqlite3_step(originalStatement)) == 100) { }
                    Assert.That(code, Is.EqualTo(101));
                    Assert.That(SQLitePCL.raw.sqlite3_stmt_status(originalStatement, 1, 0), Is.Zero);
                    Assert.That(SQLitePCL.raw.sqlite3_stmt_status(originalStatement, 2, 0), Is.Zero);
                }
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void BroadOverlappingRangesKeepTheEfficientCoveringScan(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a INTEGER PRIMARY KEY,b,c,d,e,f TEXT,g);CREATE INDEX tb ON t(b,c);CREATE INDEX tc ON t(c,e);" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096) " +
                "INSERT INTO t SELECT i,i,i%10,0,0,'payload',NULL FROM n");
            const string sql = "SELECT a FROM t WHERE b>0 OR c>0";
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "multiset");
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN t USING COVERING INDEX tb"));
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Compare.Rows(Query(native, sql), Read(statement), "multiset");
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void NarrowTableOverlappingRangesKeepOneCoveringCursor(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a,b,c,d,e);CREATE INDEX tb ON t(b,c);CREATE INDEX tc ON t(c,d);" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4100) " +
                "INSERT INTO t SELECT i,i,i,i,NULL FROM n";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT rowid FROM t WHERE b>0 OR c>0";
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "multiset");
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN t USING COVERING INDEX tb"));
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void AnUnsearchableForcedOrArmKeepsTheValidOuterIndexScan(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a INTEGER PRIMARY KEY,b,c,d);CREATE INDEX tb ON t(b);CREATE INDEX tc ON t(c);CREATE INDEX td ON t(d);" +
                "INSERT INTO t VALUES(1,1100,31,NULL),(2,2200,32,3),(3,3300,31,4),(4,NULL,32,NULL)");
            foreach (string index in new[] { "tb", "tc", "td" })
            foreach (string condition in new[] { "+b>1000 AND (c=31 OR d IS NULL)", "b>1000 AND (c=31 OR d IS NULL)",
                "(+b IS NULL AND c NOT NULL AND d NOT NULL) OR (b NOT NULL AND c IS NULL) OR d IS NULL", "a=1 OR d IS NULL" })
            {
                string target = "t INDEXED BY " + index;
                string sql = "SELECT a,b,c,d FROM " + target + " WHERE " + condition + " ORDER BY a";
                using var statement = db.Prepare(sql).Statement;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                Compare.Rows(Query(native, sql), Read(statement!), "ordered");
                foreach (string mutation in new[] { "UPDATE " + target + " SET a=a+100", "DELETE FROM " + target })
                {
                    Both("SAVEPOINT forced");
                    Both(mutation + " WHERE " + condition);
                    Compare.Rows(Query(native, "SELECT * FROM t ORDER BY a"), M19DeleteLegacyTests.All(db, "SELECT * FROM t ORDER BY a"), "ordered");
                    Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                        M19DeleteLegacyTests.All(db, "SELECT changes(),total_changes(),last_insert_rowid()"), "ordered");
                    Both("ROLLBACK TO forced;RELEASE forced");
                }
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Both(string command) { Execute(native, command); db.Execute(command); }
        });
    }
}
