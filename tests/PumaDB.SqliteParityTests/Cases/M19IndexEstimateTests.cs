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
internal sealed class M19IndexEstimateTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void DefaultIndexEstimatesKeepSmallMembershipQueriesOnIndexedPaths(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,k INT,v INT,p);CREATE INDEX tk ON t(k,v);" +
                "CREATE TABLE q(k);INSERT INTO q VALUES(3),(5),(7);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096) " +
                "INSERT INTO t SELECT x,x%32,x*7,zeroblob(128) FROM n");
            foreach (string membership in new[] { "q", "(VALUES(3),(5),(7))", "(SELECT k FROM q WHERE k>=?1)" })
            {
                string sql = "SELECT id,k,v FROM t WHERE k IN " + membership + " ORDER BY k,v,id";
                using var statement = db.Prepare(sql).Statement!;
                foreach (long key in new long[] { 0, 5, 99, 0 })
                {
                    IReadOnlyDictionary<string, object>? binding = statement.ParameterCount == 0 ? null : new Dictionary<string, object> { ["?1"] = key };
                    if (binding is not null) statement.Bind(1, key);
                    Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql, binding).Any(r => ((string)r[3].ToValue()!).Contains("SEARCH t USING COVERING INDEX tk", StringComparison.Ordinal)), Is.True);
                    Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("SEARCH t USING COVERING INDEX tk", StringComparison.Ordinal)), Is.True);
                    Compare.Rows(Query(native, sql, binding), Read(statement), "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(3));
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            // Defaults apply only when statistics are absent. Keep the real
            // STAT1 estimates, sparse/empty keys and reprepare behavior intact.
            Both("ANALYZE");
            const string point = "SELECT id,k,v FROM t WHERE k=?1 ORDER BY v,id";
            using var prepared = db.Prepare(point).Statement!;
            foreach (string change in new[]
            {
                "SAVEPOINT s;UPDATE sqlite_stat1 SET stat='4096 2048 1' WHERE idx='tk';ANALYZE sqlite_schema",
                "DROP INDEX tk;CREATE INDEX tk ON t(k,v DESC)", "ROLLBACK TO s;RELEASE s"
            })
            {
                Both(change);
                foreach (long key in new long[] { 3, 99, 3 })
                {
                    prepared.Bind(1, key);
                    Compare.Rows(Query(native, point, new Dictionary<string, object> { ["?1"] = key }), Read(prepared), "ordered");
                    Assert.That(prepared.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            foreach (string check in new[] { "PRAGMA integrity_check", "SELECT changes(),total_changes(),last_insert_rowid()" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }
}
