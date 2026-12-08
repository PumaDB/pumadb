extern alias Native;

using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19StarQueryTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void StarJoinRetainsDuplicateDimensionsBoundedWorkAndReset(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            var setup = new StringBuilder("CREATE TABLE fact(id INTEGER PRIMARY KEY,");
            setup.AppendJoin(',', Enumerable.Range(1, 8).Select(i => $"a{i} INT"));
            setup.Append(");WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<32) INSERT INTO fact SELECT x,");
            setup.AppendJoin(',', Enumerable.Repeat("x%4", 8));
            setup.Append(" FROM n;");
            for (int i = 1; i <= 8; i++)
                setup.Append($"CREATE INDEX fa{i} ON fact(a{i});CREATE TABLE d{i}(b INT,v);CREATE INDEX di{i} ON d{i}(b);" +
                    $"INSERT INTO d{i} VALUES(0,'a'),(0,'b'),(1,'a'),(1,'b'),(2,'a'),(2,'b'),(3,'a'),(3,'b');");
            setup.Append("ANALYZE;DELETE FROM sqlite_stat1;");
            int[] dimensionRows = [80, 120, 160, 20, 24, 32, 36, 40];
            for (int i = 1; i <= 8; i++)
                setup.Append($"INSERT INTO sqlite_stat1 VALUES('fact','fa{i}','172800 {172800 / (11 + i)}');" +
                    $"INSERT INTO sqlite_stat1 VALUES('d{i}','di{i}','{dimensionRows[i - 1]} 2');");
            setup.Append("ANALYZE sqlite_schema;");
            Both(setup.ToString());
            string from = "fact," + string.Join(',', Enumerable.Range(1, 8).Select(i => $"d{i}"));
            string where = string.Join(" AND ", Enumerable.Range(1, 8).Select(i => $"a{i}=d{i}.b"));
            string sql = $"SELECT count(*),sum(fact.id) FROM {from} WHERE {where}";
            string[] nativePlan = Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => (string)r[3].ToValue()!).ToArray();
            Assert.That(nativePlan.Count(p => p.StartsWith("SCAN ", StringComparison.Ordinal)), Is.EqualTo(1), string.Join('\n', nativePlan));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Count(p => p.Detail.StartsWith("SCAN ", StringComparison.Ordinal)), Is.EqualTo(1));
            for (int repeat = 0; repeat < 3; repeat++)
            {
                int work = 0; db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] rows;
                try { rows = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(Query(native, sql), rows, "ordered");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.InRange(1, 32));
                Assert.That(work, Is.LessThan(100_000));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (repeat == 0) Both("SAVEPOINT change;DELETE FROM d8 WHERE b=0;INSERT INTO d1 VALUES(NULL,'null')");
                if (repeat == 1) Both("ROLLBACK TO change;RELEASE change");
            }
            // The native test-control bit must disable a real planning rule.
            // An active reader retains its selected paths across the change.
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            string firstLoop = statement.GetQueryPlan()[0].Detail;
            db.DisableTestOptimizations(Database.TestOptimizations.StarQuery);
            using var disabled = db.Prepare(sql).Statement!;
            Assert.That(disabled.GetQueryPlan().Count(p => p.Detail.StartsWith("SCAN ", StringComparison.Ordinal)), Is.GreaterThan(1));
            Assert.That(statement.GetQueryPlan()[0].Detail, Is.EqualTo(firstLoop));
            db.DisableTestOptimizations(Database.TestOptimizations.None);
            using var restored = db.Prepare(sql).Statement!;
            Assert.That(restored.GetQueryPlan().Count(p => p.Detail.StartsWith("SCAN ", StringComparison.Ordinal)), Is.EqualTo(1));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }
}
