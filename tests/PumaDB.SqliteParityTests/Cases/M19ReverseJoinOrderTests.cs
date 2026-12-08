extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19ReverseJoinOrderTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (bool outerDescending in new[] { false, true })
        foreach (bool innerDescending in new[] { false, true })
        foreach (bool left in new[] { false, true })
        foreach (bool withoutRowid in new[] { false, true })
            yield return new TestCaseData(mode, outerDescending, innerDescending, left, withoutRowid)
                .SetName($"M19ReverseJoin[{mode}:{outerDescending}:{innerDescending}:{left}:{withoutRowid}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void EachOrderedLoopUsesItsOwnDirectionAndStopsAtLimit(Durability mode,
        bool outerDescending, bool innerDescending, bool left, bool withoutRowid)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            // orderby1's album/track fixture exercises a distinct outer title
            // and an inner (aid,tn) prefix. Keep the original six track rows.
            Both("CREATE TABLE album(aid INTEGER PRIMARY KEY,title TEXT UNIQUE NOT NULL);" +
                "CREATE TABLE track(tid INTEGER PRIMARY KEY,aid INTEGER NOT NULL,tn INTEGER NOT NULL,name TEXT,UNIQUE(aid,tn))" +
                (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "INSERT INTO album VALUES(1,'1-one'),(2,'2-two'),(3,'3-three');" +
                "INSERT INTO track VALUES(1,1,1,'one-a'),(2,2,2,'two-b'),(3,3,3,'three-c'),(4,1,3,'one-c'),(5,2,1,'two-a'),(6,3,1,'three-a');ANALYZE");
            string order = "title" + (outerDescending ? " DESC" : "") + ",tn" + (innerDescending ? " DESC" : "");
            string sql = "SELECT title,tn,name FROM album " + (left ? "LEFT JOIN" : "CROSS JOIN") +
                " track USING(aid) ORDER BY " + order;
            Check(sql, limited: false);
            // A larger supplemental fixture makes accidental full sorting
            // observable without changing the original source's pass credit.
            Both("WITH RECURSIVE n(x) AS(VALUES(4) UNION ALL SELECT x+1 FROM n WHERE x<1024) " +
                "INSERT INTO album SELECT x,printf('%04d',x) FROM n;" +
                "INSERT INTO track SELECT 10+aid*2,aid,1,title||'-a' FROM album WHERE aid>3;" +
                "INSERT INTO track SELECT 11+aid*2,aid,2,title||'-b' FROM album WHERE aid>3;ANALYZE");
            Check(sql + " LIMIT 3 OFFSET 2", limited: true);
            Both("SAVEPOINT mutation;DELETE FROM track WHERE aid IN(1,1024)");
            Check(sql + " LIMIT 3 OFFSET 2", limited: true);
            Both("ROLLBACK TO mutation;RELEASE mutation");
            Check(sql + " LIMIT 3 OFFSET 2", limited: true);
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");

            void Check(string query, bool limited)
            {
                using var statement = db.Prepare(query).Statement!;
                Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    long work = 0;
                    db.SetProgressHandler(1, () => { work++; return false; });
                    Cell[][] rows;
                    try { rows = Read(statement); }
                    finally { db.SetProgressHandler(0, null); }
                    Compare.Rows(Query(native, query), rows, "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero, query);
                    if (limited) Assert.That(work, Is.LessThan(80), "Only the requested ordered prefix is consumed");
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("ORDER BY", StringComparison.Ordinal)), Is.False);
                    Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, query, out var original), Is.Zero);
                    using (original)
                    {
                        int code;
                        while ((code = SQLitePCL.raw.sqlite3_step(original)) == 100) { }
                        Assert.That(code, Is.EqualTo(101));
                        Assert.That(SQLitePCL.raw.sqlite3_stmt_status(original, 2, 0), Is.Zero);
                    }
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OriginalSelfJoinUsesOppositeTableAndIndexDirections(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t8(a INTEGER PRIMARY KEY,b TEXT UNIQUE,c CHAR(100));INSERT INTO t8(a,b) VALUES(1,'one'),(4,'four')";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT x.a||'/'||y.a FROM t8 x,t8 y ORDER BY x.a,y.b DESC";
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(new[] { "1/1", "1/4", "4/1", "4/4" }.Select(s => new[] { Cell.From(s) }).ToArray(), Query(native, sql), "ordered");
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero, "Original where-14.2 work invariant");
        });
    }
}
