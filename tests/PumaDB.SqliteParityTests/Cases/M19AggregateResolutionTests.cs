extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AggregateResolutionTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Sql, string? Error)[] queries =
        [
            ("SELECT min(x) AS m FROM t GROUP BY x HAVING max(m+5)<10", "misuse of aliased aggregate m"),
            ("SELECT coalesce(min(x)+5,11) AS m FROM t GROUP BY x HAVING max(m+5)<10", "misuse of aliased aggregate m"),
            ("SELECT count(x) AS cn FROM t GROUP BY y HAVING cn<max(cn)", "misuse of aliased aggregate cn"),
            ("SELECT min(x) AS m FROM t ORDER BY max(m)", "misuse of aliased aggregate m"),
            ("SELECT x FROM t ORDER BY min(x)", "misuse of aggregate: min()"),
            ("SELECT x FROM t ORDER BY abs(min(x))", "misuse of aggregate: min()"),
            ("INSERT INTO t(x) SELECT x FROM t ORDER BY min(x)", "misuse of aggregate: min()"),
            ("SELECT min(x) AS m FROM t WHERE m>0", "misuse of aggregate: min()"),
            ("SELECT min(x) AS m FROM t GROUP BY m", "aggregate functions are not allowed in the GROUP BY clause"),
            ("SELECT min(x) AS m FROM t HAVING (SELECT max(m))>0", "misuse of aggregate: min()"),
            ("SELECT min(x) AS m FROM t WHERE (SELECT m)>0", "misuse of aggregate: min()"),
            ("SELECT x FROM t WHERE min(x)>0", "misuse of aggregate function min()"),
            ("SELECT max(min(x)) FROM t", "misuse of aggregate function min()"),
            ("SELECT max(x),(SELECT sum(u.y=max(t.x)) FROM u) FROM t GROUP BY y", "misuse of aggregate function max()"),
            ("SELECT max(x),(SELECT sum(u.y=abs(max(t.x))) FROM u) FROM t GROUP BY y", "misuse of aggregate function max()"),
            ("SELECT max(x),(SELECT sum(u.y=t.x) FROM u) FROM t GROUP BY y", null),
            ("SELECT max(x),(SELECT count(*) FROM u WHERE u.y=max(t.x)) FROM t GROUP BY y", null),
            ("SELECT min(x) AS m FROM t HAVING (SELECT m)>0", null),
            ("SELECT min(x) AS m FROM t ORDER BY sum(m) OVER()", null),
            ("SELECT min(x) AS m FROM t ORDER BY abs(m)", null),
            ("SELECT x,min(y) AS m FROM t GROUP BY x HAVING m>0 ORDER BY m", null),
            ("SELECT sum(x),max(y) FROM t WHERE y>0 ORDER BY min(x)", null)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var query in queries)
            yield return new TestCaseData(query.Sql, query.Error, mode);
    }

    [TestCaseSource(nameof(Cases))]
    public void AggregateResolutionPreservesAliasAndCodeGenerationErrorContexts(string sql, string? error, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-aggregate-resolution-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            Both("CREATE TABLE t(x,y);INSERT INTO t VALUES(1,2),(3,4),(NULL,2);CREATE TABLE u(y);INSERT INTO u VALUES(1),(3),(3)");
            for (int input = 0; input < 2; input++)
            {
                int nativeCode = SQLitePCL.raw.sqlite3_prepare_v2(native.Handle!, sql, out var ns);
                using (ns)
                {
                    Assert.That(nativeCode, Is.EqualTo(error is null ? 0 : 1));
                    var prepared = db.Prepare(sql);
                    using var statement = prepared.Statement;
                    Assert.That(prepared.Code, Is.EqualTo((ResultCode)nativeCode));
                    if (error is not null)
                    {
                        Assert.That(SQLitePCL.raw.sqlite3_errmsg(native.Handle!).utf8_to_string(), Is.EqualTo(error));
                        Assert.That(db.LastError?.Message, Is.EqualTo(error));
                    }
                    else
                    {
                        var expected = Query(native, sql);
                        for (int repeat = 0; repeat < 2; repeat++)
                        {
                            Compare.Rows(expected, Read(statement!), "ordered");
                            Assert.That(statement!.Reset(), Is.EqualTo(ResultCode.Ok));
                        }
                    }
                }
                foreach (string check in new[] { "SELECT * FROM t ORDER BY rowid", "SELECT changes(),total_changes(),last_insert_rowid()" })
                    Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                Both("DELETE FROM t"); // Preparation diagnostics must not depend on a nonempty input.
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        }
        finally { Directory.Delete(folder, true); }
    }
}
