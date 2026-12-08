extern alias Native;

using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19NullIndexOrderTests
{
    [Test]
    public void SplitTraversalPreservesStoredExpressionsEncodingAndRollback(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(false, true)] bool withoutRowid,
        [Values("UTF-8", "UTF-16be")] string encoding)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("PRAGMA encoding='" + encoding + "';CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE," +
                "r REAL,g TEXT GENERATED ALWAYS AS(k||':g') STORED)" + (withoutRowid ? " WITHOUT ROWID" : "") + ";" +
                "INSERT INTO t(id,k,r) VALUES(1,NULL,1),(2,'A',2),(3,'a',3),(4,'é',4),(5,NULL,5),(6,'B',6);" +
                "CREATE INDEX plain ON t(k,id);CREATE INDEX expr ON t(lower(k),id);CREATE INDEX gen ON t(g,id) WHERE r>0");
            foreach (var (index, expression, where) in new[] { ("plain", "k", ""), ("expr", "lower(k)", ""), ("gen", "g", " WHERE r>0") })
            foreach (string order in new[] { "ASC NULLS LAST", "DESC NULLS FIRST" })
            {
                string sql = "SELECT id," + expression + ",r,g FROM t INDEXED BY " + index + where + " ORDER BY " + expression + " " + order +
                    ",id " + (order.StartsWith("ASC", StringComparison.Ordinal) ? "ASC" : "DESC");
                using var statement = db.Prepare(sql).Statement!;
                for (int state = 0; state < 3; state++)
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero, sql);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    if (state == 0) Both("SAVEPOINT s;UPDATE t SET k='z',r=7 WHERE id=2;INSERT INTO t(id,k,r) VALUES(7,NULL,8)");
                    if (state == 1) Both("ROLLBACK TO s;RELEASE s");
                }
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    [Test]
    public void SplitNullIndexTraversalKeepsPrefixOrderAndAvoidsSorting(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("scalar", "in", "query", "skip")] string access,
        [Values(false, true)] bool descendingIndex)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a,b,c,label);" +
                "WITH RECURSIVE n(x) AS(VALUES(0) UNION ALL SELECT x+1 FROM n WHERE x<239) " +
                "INSERT INTO t SELECT x%3,CASE WHEN x%11=0 THEN NULL ELSE (x/3)%20 END," +
                "CASE WHEN x%17=0 THEN NULL ELSE x END,'row-'||x FROM n;" +
                "CREATE TABLE keys(k);INSERT INTO keys VALUES(2),(0),(1),(1),(NULL);" +
                "WITH RECURSIVE n(x) AS(VALUES(1000) UNION ALL SELECT x+1 FROM n WHERE x<1050) INSERT INTO keys SELECT x FROM n");
            foreach (bool covering in new[] { false, true })
            {
                string direction = descendingIndex ? " DESC" : "";
                Both("CREATE INDEX idx ON t(a" + direction + ",b" + direction + ",c" + direction + (covering ? ",label" : "") + ");ANALYZE");
                foreach (string order in new[] { "ASC", "DESC" })
                {
                    string where = access switch
                    {
                        "scalar" => "a=?1", "in" => "a IN(2,0,1,1,NULL)",
                        "query" => "a IN(SELECT k FROM keys)", _ => "b=10"
                    };
                    string nulls = order == "ASC" ? "LAST" : "FIRST";
                    string sort = access == "skip" ? "a " + order + ",c " + order + " NULLS " + nulls :
                        (access == "scalar" ? "" : "a " + order + ",") + "b " + order + " NULLS " + nulls + ",c " + order;
                    foreach (string limit in new[] { "", " LIMIT 1", " LIMIT 5 OFFSET 2" })
                    {
                        string sql = "SELECT a,b,c,label FROM t INDEXED BY idx WHERE " + where + " ORDER BY " + sort + limit;
                        using var statement = db.Prepare(sql).Statement!;
                        Assert.That(statement, Is.Not.Null, db.LastError?.Message);
                        foreach (long? bound in access == "scalar" ? new long?[] { 1, 2, null, 99, 1 } : [null])
                        {
                            if (bound is { } value) statement.Bind(1, value); else if (access == "scalar") statement.BindNull(1);
                            string nativeSql = sql.Replace("?1", bound?.ToString() ?? "NULL", StringComparison.Ordinal);
                            Compare.Rows(Query(native, nativeSql), Read(statement), "ordered");
                            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero, sql);
                            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("ORDER BY")), Is.False);
                            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                        }
                    }
                }
                Both("DROP INDEX idx");
            }
            // A range or a tuple membership prefix needs a distinct proof;
            // preserve the general sorter instead of overclaiming its order.
            Both("CREATE INDEX idx ON t(a,b,c)");
            foreach (string sql in new[]
            {
                "SELECT a,b,c FROM t WHERE a=1 AND b>3 ORDER BY b NULLS LAST,c",
                "SELECT a,b,c FROM t WHERE (a,b) IN(VALUES(1,2),(2,3)) ORDER BY a,b,c NULLS LAST",
                "SELECT a,b,c FROM t WHERE a IN(0,1,2) ORDER BY b NULLS LAST,a,c",
                "SELECT a,b,c FROM t WHERE a=1 ORDER BY b NULLS LAST,c DESC"
            })
                Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        }, queryMemoryBytes: 1024);
    }
}
