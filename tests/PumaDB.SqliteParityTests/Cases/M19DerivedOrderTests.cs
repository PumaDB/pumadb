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
internal sealed class M19DerivedOrderTests
{
    internal static string Source => File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/orderbyB.test"));
    internal static string Setup => Source.Split("do_execsql_test 1.0 {", StringSplitOptions.None)[1].Split("\n} {", StringSplitOptions.None)[0];

    [Test]
    public void CteOrderBindsOrdinalsAliasesExpressionsAndErrorsBeforeLimit(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("", "MATERIALIZED", "NOT MATERIALIZED")] string materialization)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE input(a,b);INSERT INTO input VALUES(3,'z'),(1,'a'),(2,'B'),(4,NULL)";
            Execute(native, setup); db.Execute(setup);
            foreach (string order in new[] { "1", "s DESC", "b COLLATE NOCASE NULLS LAST", "abs(a-2),a DESC" })
            {
                string sql = "WITH c(x,y) AS " + materialization + " (SELECT a+1 AS s,b FROM input ORDER BY " + order +
                    " LIMIT 2 OFFSET 1) SELECT * FROM c";
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            string bad = "WITH c AS " + materialization + " (SELECT a FROM input ORDER BY nonexistent) SELECT * FROM c";
            using var command = native.CreateCommand(); command.CommandText = bad;
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => command.ExecuteReader());
            var prepared = db.Prepare(bad);
            Assert.That(prepared.Statement, Is.Null, "The error belongs to prepare, not the first row");
            Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error));
        });
    }

    [TestCase(Durability.Normal, "1.1", true, TestName = "M19Equivalent[orderbyb-1.1a:Normal]")]
    [TestCase(Durability.Full, "1.1", true, TestName = "M19Equivalent[orderbyb-1.1a:Full]")]
    [TestCase(Durability.Normal, "1.2", false, TestName = "M19Equivalent[orderbyb-1.2a:Normal]")]
    [TestCase(Durability.Full, "1.2", false, TestName = "M19Equivalent[orderbyb-1.2a:Full]")]
    public void OriginalDerivedOrderAvoidsTheWholeOuterSort(Durability mode, string id, bool partial)
    {
        var original = Source.Split("do_eqp_execsql_test " + id + " {", StringSplitOptions.None)[1].Split("\n} {", StringSplitOptions.None);
        string sql = original[0], graph = original[1];
        WithDatabases(mode, (db, native) =>
        {
            Both(Setup);
            Assert.That(Words(NativeGraph(native, sql)), Is.EqualTo(Words(graph)));
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 0; pass < 3; pass++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                var outerSorts = statement.GetQueryPlan().Where(p => p.Parent == 0 && p.Detail.Contains("ORDER BY", StringComparison.Ordinal)).ToArray();
                Assert.That(outerSorts.Select(p => p.Detail), Is.EqualTo(partial ? new[] { "USE TEMP B-TREE FOR LAST TERM OF ORDER BY" } : []));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), partial ? Is.GreaterThan(2) : Is.EqualTo(1));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (pass == 0) Both("SAVEPOINT s;INSERT INTO t1 VALUES(NULL,'aa',8),('aa','BB',9),('aa','bb',10),('bb',NULL,11)");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void JoinedBlocksSpillAndLimitStopsBeforeLaterGroups(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(1024L, 2097152L)] long budget,
        [Values("", "MATERIALIZED")] string materialization)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a,b);CREATE INDEX ab ON t1(a,b);CREATE TABLE t2(k TEXT PRIMARY KEY,v);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<1024) " +
                "INSERT INTO t1 SELECT (x-1)/32,printf('%04d',1024-x) FROM n;" +
                "INSERT INTO t2 SELECT b,printf('%01024d',rowid) FROM t1");
            string sql = "WITH q(x,y) AS " + materialization +
                " (SELECT a,b FROM t1 INDEXED BY ab ORDER BY a,b LIMIT -1) " +
                "SELECT x,y,v FROM q LEFT JOIN t2 ON k=y ORDER BY x,y COLLATE NOCASE DESC";
            using var all = db.Prepare(sql).Statement!;
            for (int pass = 0; pass < 3; pass++)
            {
                Compare.Rows(Query(native, sql), Read(all), "ordered");
                Assert.That(all.GetStatus(StatementStatus.Sorts, reset: true), Is.GreaterThan(30));
                if (budget == 1024) Assert.That(all.GetStatus(StatementStatus.SpillBytes), Is.Positive);
                Assert.That(all.Reset(), Is.EqualTo(ResultCode.Ok));
                if (pass == 0) Both("SAVEPOINT s;INSERT INTO t1 VALUES(NULL,NULL),(0,'0000'),(0,'0000');DELETE FROM t2 WHERE k='0999'");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            string limited = sql + " LIMIT 3 OFFSET 2";
            long work = 0;
            // Registration changes invalidate programs. Install once so the
            // optimizer-control comparison also checks an unchanged program.
            db.SetProgressHandler(1, () => { work++; return false; });
            try
            {
                using var prepared = db.Prepare(limited).Statement!;
                var expected = Query(native, limited);
                long optimized = Run(prepared);
                Assert.That(optimized, Is.LessThan(materialization.Length == 0 ? 300 : 1500));
                Assert.That(prepared.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(prepared.Reset(), Is.EqualTo(ResultCode.Ok), "Early finalization retires sorter files and the joined input");
                db.DisableTestOptimizations(Database.TestOptimizations.OrderBySubquery);
                using var disabled = db.Prepare(limited).Statement!;
                Assert.That(Run(disabled), Is.GreaterThan(optimized + 1500));
                Assert.That(Run(prepared), Is.EqualTo(optimized), "Existing prepared plans retain their proof");
                db.DisableTestOptimizations(Database.TestOptimizations.None);
                using var restored = db.Prepare(limited).Statement!;
                Assert.That(Run(restored), Is.EqualTo(optimized));

                long Run(Statement statement)
                {
                    work = 0;
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    return work;
                }
            }
            finally { db.SetProgressHandler(0, null); }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        }, budget);
    }

    [Test]
    public void MismatchedFirstKeysAndOuterJoinSuffixesKeepTheSorter(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("ORDER BY x DESC,y", "ORDER BY x COLLATE nocase,y", "ORDER BY x NULLS LAST,y")] string order,
        [Values("LEFT", "RIGHT", "FULL")] string join)
    {
        WithDatabases(mode, (db, native) =>
        {
            Execute(native, Setup); db.Execute(Setup);
            string sql = "WITH q(x,y) AS MATERIALIZED (SELECT a,b FROM t1 ORDER BY a,b) " +
                "SELECT x,y,v FROM q " + join + " JOIN t2 ON k=y " + order;
            using var statement = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(statement.GetQueryPlan().Any(p => p.Parent == 0 && p.Detail == "USE TEMP B-TREE FOR ORDER BY"), Is.True);
            Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.EqualTo(2));
        });
    }
}
