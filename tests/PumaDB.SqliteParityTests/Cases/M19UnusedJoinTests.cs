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
internal sealed class M19UnusedJoinTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        (string Name, string Sql, string Source, bool Omitted)[] cases =
        [
            ("rowid", "SELECT t.a FROM t LEFT JOIN u ON u.id=t.a ORDER BY t.a", "u", true),
            ("rowid-is", "SELECT t.a FROM t LEFT JOIN u ON u.id IS t.a ORDER BY t.a", "u", true),
            ("rowid-reverse", "SELECT t.a FROM t LEFT JOIN u ON t.a=u.rowid ORDER BY t.a", "u", true),
            ("unique", "SELECT t.a FROM t LEFT JOIN n ON n.k=t.k ORDER BY t.a", "n", true),
            ("composite", "SELECT t.a FROM t LEFT JOIN c ON c.q=t.k AND c.r=t.a ORDER BY t.a", "c", true),
            ("nullable-composite", "SELECT t.a FROM t LEFT JOIN m ON m.q=t.k AND m.r=t.a ORDER BY t.a", "m", false),
            ("without-rowid", "SELECT t.a FROM t LEFT JOIN w ON w.id=t.a ORDER BY t.a", "w", true),
            ("using", "SELECT t.a FROM t LEFT JOIN j USING(a) ORDER BY t.a", "j", true),
            ("distinct", "SELECT DISTINCT t.a FROM t LEFT JOIN d ON d.k=t.k", "d", true),
            ("ordered-distinct", "SELECT DISTINCT t.a FROM t LEFT JOIN d ON d.k=t.k ORDER BY t.a", "d", false),
            ("duplicates", "SELECT t.a FROM t LEFT JOIN d ON d.k=t.k ORDER BY t.a", "d", false),
            ("nullable-is", "SELECT t.a FROM t LEFT JOIN n ON n.k IS t.k ORDER BY t.a", "n", false),
            ("affinity", "SELECT t.a FROM t LEFT JOIN n ON n.k=t.a ORDER BY t.a", "n", false),
            ("collation", "SELECT t.a FROM t LEFT JOIN n ON n.k=t.k COLLATE nocase ORDER BY t.a", "n", false),
            ("in-list", "SELECT t.a FROM t LEFT JOIN u ON u.id IN(t.a,t.a+2) ORDER BY t.a", "u", false),
            ("projection", "SELECT t.a,u.b FROM t LEFT JOIN u ON u.id=t.a ORDER BY t.a", "u", false),
            ("null-filter", "SELECT t.a FROM t LEFT JOIN u ON u.id=t.a WHERE u.b IS NULL ORDER BY t.a", "u", false),
            ("ordering", "SELECT t.a FROM t LEFT JOIN u ON u.id=t.a ORDER BY u.b,t.a", "u", false),
            ("aggregate", "SELECT count(*) FROM t LEFT JOIN u ON u.id=t.a", "u", false),
            ("correlated", "SELECT t.a,(SELECT u.b) FROM t LEFT JOIN u ON u.id=t.a ORDER BY t.a", "u", false),
            ("view-all-unused", "SELECT a FROM v ORDER BY a", "u", true),
            ("view-projected", "SELECT a,b FROM v ORDER BY a", "u", false),
            ("view-unused-sort-key", "SELECT a FROM (SELECT t.a,u.b FROM t LEFT JOIN u ON u.id=t.a ORDER BY u.b,t.a)", "u", false),
            ("view-limit", "SELECT a FROM (SELECT t.a,u.b FROM t LEFT JOIN u ON u.id=t.a ORDER BY u.b,t.a LIMIT 2)", "u", false)
        ];
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (var item in cases)
            yield return new TestCaseData(item.Sql, item.Source, item.Omitted, mode)
                .SetName($"M19UnusedJoin[{item.Name}:{mode}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void UnusedJoinEliminationPreservesCardinalityNullsAffinityAndDependencies(
        string sql, string source, bool omitted, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(a INTEGER PRIMARY KEY,k TEXT);INSERT INTO t VALUES(1,'1'),(2,'a'),(3,NULL);" +
                "CREATE TABLE u(id INTEGER PRIMARY KEY,b);INSERT INTO u VALUES(1,11),(3,33);" +
                "CREATE TABLE n(k TEXT UNIQUE,v);INSERT INTO n VALUES('1',11),('01',12),('a',13),('A',14),(NULL,15),(NULL,16);" +
                "CREATE TABLE c(q TEXT NOT NULL,r INTEGER NOT NULL,UNIQUE(q,r));INSERT INTO c VALUES('1',1),('a',2);" +
                "CREATE TABLE m(q TEXT,r INTEGER,UNIQUE(q,r));INSERT INTO m VALUES('1',1),('a',2),(NULL,3),(NULL,3);" +
                "CREATE TABLE w(id INTEGER PRIMARY KEY) WITHOUT ROWID;INSERT INTO w VALUES(1),(3);" +
                "CREATE TABLE j(a INTEGER PRIMARY KEY);INSERT INTO j VALUES(1),(3);" +
                "CREATE TABLE d(k TEXT);INSERT INTO d VALUES('1'),('1'),('a');" +
                "CREATE VIEW v AS SELECT t.a,u.b FROM t LEFT JOIN u ON u.id=t.a");
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            string pattern = $@"\b(?:SCAN|SEARCH) {source}\b";
            var nativePlan = string.Join('\n', Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()));
            var managedPlan = string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail));
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(nativePlan, pattern), Is.EqualTo(!omitted), nativePlan);
            Assert.That(System.Text.RegularExpressions.Regex.IsMatch(managedPlan, pattern), Is.EqualTo(!omitted), managedPlan);
            for (int repeat = 0; repeat < 3; repeat++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (repeat == 0) Both("SAVEPOINT s;INSERT INTO t VALUES(4,'A');INSERT INTO u VALUES(4,44)");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OriginalChainedViewEliminatesOnlyTheUnusedSuffixAndKeepsOuterOrder(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a1 INTEGER PRIMARY KEY,b1);CREATE TABLE t2(a2 INTEGER PRIMARY KEY,b2);" +
                "CREATE TABLE t3(a3 INTEGER PRIMARY KEY,b3);CREATE TABLE t4(a4 INTEGER PRIMARY KEY,b4);" +
                "INSERT INTO t1 VALUES(1,11),(2,12),(3,13),(5,15);INSERT INTO t2 VALUES(1,21),(3,23),(4,24),(5,25);" +
                "INSERT INTO t3 VALUES(2,32),(3,33),(5,35);INSERT INTO t4 VALUES(1,41),(2,42),(4,44),(5,45);" +
                "CREATE VIEW vchain AS SELECT a1,b1,b2,b3,b4 FROM t1 LEFT JOIN t2 ON a1=a2 LEFT JOIN t3 ON a2=a3 LEFT JOIN t4 ON a3=a4");
            foreach (bool second in new[] { false, true })
            {
                string sql = "SELECT a1" + (second ? ",b2" : "") + " FROM vchain ORDER BY a1";
                long?[][] values = second ? [[1,21],[2,null],[3,23],[5,25]] : [[1],[2],[3],[5]];
                var expected = values.Select(r => r.Select(v => Cell.From(v.HasValue ? v.Value : null)).ToArray()).ToArray();
                Compare.Rows(expected, Query(native, sql), "ordered");
                using var statement = db.Prepare(sql).Statement!;
                string[] managed = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                string[] original = Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => (string)r[3].ToValue()!).ToArray();
                string[] graph = second ? ["SCAN t1", "SEARCH t2 USING INTEGER PRIMARY KEY (rowid=?) LEFT-JOIN"] : ["SCAN t1"];
                Assert.That(original, Is.EqualTo(graph), "Original join-33 EQP golden");
                Assert.That(managed, Is.EqualTo(graph));
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.Zero);
                    Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void RemovedJoinDoesNotInvokeItsCallbackAndDisablingEliminationRunsTheRealJoin(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a INTEGER PRIMARY KEY);CREATE TABLE u(id INTEGER PRIMARY KEY);INSERT INTO t VALUES(1),(2);INSERT INTO u VALUES(1),(2)";
            db.Execute(setup); Execute(native, setup);
            int managedCalls = 0, nativeCalls = 0;
            using var registration = db.RegisterScalar("observe", 1, (context, args) => { managedCalls++; context.SetResult(args[0]); });
            native.CreateFunction("observe", (long x) => { nativeCalls++; return x; });
            const string sql = "SELECT t.a FROM t LEFT JOIN u ON u.id=t.a AND observe(u.id)>0 ORDER BY t.a";
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Assert.That((nativeCalls, managedCalls), Is.EqualTo((0, 0)));
            db.DisableTestOptimizations(Database.TestOptimizations.OmitNoopJoin);
            using (var statement = db.Prepare(sql).Statement!)
            {
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Has.Some.Contains("SEARCH u"));
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(managedCalls, Is.EqualTo(2));
            }
            db.DisableTestOptimizations(Database.TestOptimizations.None);
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Assert.That(managedCalls, Is.EqualTo(2));
        });
    }

    internal static void WithDatabases(Durability mode, Action<Database, NativeConnection> body, long queryMemoryBytes = 2 * 1024 * 1024)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-unused-join-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = mode }, QueryMemoryBytes = queryMemoryBytes });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            body(db, native);
        }
        finally { Directory.Delete(folder, true); }
    }
}
