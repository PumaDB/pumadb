extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19WindowOrderTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,v INTEGER,pad);" +
        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<120) " +
        "INSERT INTO t SELECT x,CASE x%4 WHEN 0 THEN NULL WHEN 1 THEN 'a' WHEN 2 THEN 'A' ELSE 'b' END," +
        "CASE WHEN x%11=0 THEN NULL ELSE (x*17)%31 END,zeroblob(64) FROM n;";

    [TestCase(1024, false)]
    [TestCase(1024, true)]
    [TestCase(1048576, false)]
    [TestCase(1048576, true)]
    public void IndexedWindowInputRetainsPartitionsReverseNullsAndOuterOrder(int budget, bool descending)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string direction = descending ? " DESC" : "";
        string setup = Setup + "CREATE INDEX ix ON t(k,v" + direction + ",id" + direction + ")";
        db.Execute(setup); Execute(native, setup);
        string window = "PARTITION BY k ORDER BY v" + direction + ",id" + direction;
        foreach (var (sql, sorts) in new (string, int)[]
        {
            ("SELECT id,k,sum(v) OVER(" + window + " ROWS 2 PRECEDING),rank() OVER(" + window + ") FROM t", 0),
            ("SELECT id,k,group_concat(v) OVER(" + window + " ROWS 2 PRECEDING) FROM t", 0),
            ("SELECT id,k,row_number() OVER(" + window + ") FROM t ORDER BY k,v" + direction + ",id" + direction + " LIMIT 9 OFFSET 3", 0),
            ("SELECT id,k,row_number() OVER(" + window + ") FROM t ORDER BY id DESC LIMIT 9 OFFSET 3", 1),
            ("SELECT id,row_number() OVER(ORDER BY k COLLATE BINARY,v,id) FROM t", 1),
            ("SELECT id,row_number() OVER(ORDER BY k NULLS LAST,v,id) FROM t", 1)
        }) Check(db, native, sql, sorts);
        string reverse = descending ? "" : " DESC";
        Check(db, native, "SELECT id,row_number() OVER(ORDER BY k DESC,v" + reverse + ",id" + reverse + ") FROM t", 0);
    }

    [TestCase(1024)]
    [TestCase(1048576)]
    public void OuterOrderKeepsUnprojectedColumnsWhenWindowUsesAnIndex(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = Setup + "UPDATE t SET pad=id*31%127;CREATE INDEX ix ON t(v,id)";
        db.Execute(setup); Execute(native, setup);
        Check(db, native, "SELECT id,row_number() OVER(ORDER BY v,id) FROM t ORDER BY pad,id", 1);
    }

    [TestCase(1024)]
    [TestCase(1048576)]
    public void ConsecutiveWindowsReuseOnlyCompatibleOrders(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        Check(db, native, "SELECT sum(v) OVER(ORDER BY v ROWS UNBOUNDED PRECEDING)," +
            "sum(v) OVER(ORDER BY v RANGE UNBOUNDED PRECEDING),sum(v) OVER(ORDER BY v GROUPS UNBOUNDED PRECEDING) FROM t", 1);
        Check(db, native, "SELECT sum(v) OVER(ORDER BY v+1),sum(v) OVER(ORDER BY v+2),sum(v) OVER(ORDER BY v+3) FROM t", 3);
        Check(db, native, "SELECT id,rank() OVER(ORDER BY k,v),sum(v) OVER(PARTITION BY k ORDER BY v) FROM t", 1);
        Check(db, native, "SELECT id,rank() OVER(ORDER BY k COLLATE BINARY,v),sum(v) OVER(PARTITION BY k ORDER BY v) FROM t", 2);
    }

    [TestCase(1024)]
    [TestCase(1048576)]
    public void ExistingIndexOrderIsPreservedWhenCollationCallbackChanges(int budget)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        bool reverse = false;
        using var registration = db.RegisterCollation("custom", (a, b) => reverse ? b.SequenceCompareTo(a) : a.SequenceCompareTo(b));
        native.CreateCollation("custom", (a, b) => reverse ? string.CompareOrdinal(b, a) : string.CompareOrdinal(a, b));
        const string setup = "CREATE TABLE t1(a INTEGER PRIMARY KEY,b TEXT COLLATE custom);" +
            "INSERT INTO t1 VALUES(1,'one'),(2,'two'),(3,'three'),(4,'four'),(5,'five'),(6,'six');CREATE INDEX t1b ON t1(b)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT group_concat(a,',') OVER(ORDER BY b RANGE BETWEEN 1 PRECEDING AND 2 PRECEDING) FROM t1";
        Check(db, native, sql, 0);
        reverse = true;
        Check(db, native, sql, 0);
        db.Execute("REINDEX custom"); Execute(native, "REINDEX custom");
        Check(db, native, sql, 0);
    }

    [TestCase("rowid", 0)]
    [TestCase("rowid DESC", 1)]
    [TestCase("value", 1)]
    public void VirtualWindowUsesOnlyTheOrderActuallyConsumedByTheModule(string order, int sorts)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        Check(db, native, "SELECT rowid,sum(value) OVER(ORDER BY " + order + ") FROM json_each('[2,1,4,3,5]')", sorts);
    }

    [TestCase(1024, false)]
    [TestCase(1024, true)]
    [TestCase(1048576, false)]
    [TestCase(1048576, true)]
    public void RangeFrameCursorsKeepMixedStorageClassesPeersOffsetsAndExclusions(int budget, bool descending)
    {
        using var db = Database.Open(":memory:", new() { QueryMemoryBytes = budget });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE r(id INTEGER PRIMARY KEY,v);" +
            "INSERT INTO r(v) VALUES(NULL),(1),(1),(2.5),(4),(9),('a'),('a'),('b'),(X'01'),(X'02'),(1e999);CREATE INDEX rv ON r(v)";
        db.Execute(setup); Execute(native, setup);
        foreach (string nulls in new[] { "", " NULLS FIRST", " NULLS LAST" })
        foreach (string frame in new[] { "3 PRECEDING AND 1 PRECEDING", "1 PRECEDING AND 3 PRECEDING",
            "2 PRECEDING AND CURRENT ROW", "CURRENT ROW AND 2 FOLLOWING", "1 FOLLOWING AND 3 FOLLOWING",
            "3 FOLLOWING AND 1 FOLLOWING", "0 PRECEDING AND 0 FOLLOWING", "2 PRECEDING AND 2 FOLLOWING" })
        {
            string order = "v" + (descending ? " DESC" : "") + nulls;
            // Fix the input traversal so peer concatenation does not depend on
            // each planner's choice of reverse index versus NULL-position sort.
            string sql = "SELECT id,count(*) OVER w,sum(id) OVER w,group_concat(id) OVER w FROM r NOT INDEXED " +
                "WINDOW w AS(ORDER BY " + order + " RANGE BETWEEN " + frame + ") ORDER BY id";
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
            sql = sql.Replace(") ORDER BY id", " EXCLUDE TIES) ORDER BY id");
            Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
        }
    }

    [TestCase("SELECT a FROM t GROUP BY sum(v) OVER()", "misuse of window function sum()")]
    [TestCase("SELECT nth_value(a,1) OVER() FROM t GROUP BY 1", "misuse of window function nth_value()")]
    [TestCase("CREATE INDEX bad ON t(a) WHERE lead(v) OVER()", "misuse of window function lead()")]
    [TestCase("CREATE INDEX bad ON t(sum(v) OVER())", "misuse of window function sum()")]
    [TestCase("SELECT sum(v) OVER(w PARTITION BY a) FROM t WINDOW w AS(ORDER BY v)", "cannot override PARTITION clause of window: w")]
    [TestCase("SELECT sum(v) OVER(w ORDER BY a) FROM t WINDOW w AS(ORDER BY v)", "cannot override ORDER BY clause of window: w")]
    public void InvalidWindowDiagnosticsPreserveContextAndNames(string sql, string error)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,v);INSERT INTO t VALUES(1,2)";
        db.Execute(setup); Execute(native, setup);
        Assert.That(db.Prepare(sql).Code, Is.EqualTo(ResultCode.Error));
        var original = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql));
        Assert.That(db.LastError?.Message, Is.EqualTo(error));
        Assert.That(original!.Message, Does.Contain(error));
        Assert.That(db.Query("SELECT count(*) FROM t")[0][0].Integer, Is.EqualTo(1));
    }

    private static void Check(Database db, NativeConnection native, string sql, int sorts)
    {
        using var statement = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
        Assert.That(statement.GetStatus(StatementStatus.Sorts), Is.EqualTo(sorts), sql);
        Assert.That(statement.GetQueryPlan().Count(p => p.Detail.Contains("ORDER BY", StringComparison.Ordinal)), Is.EqualTo(sorts), sql);
        statement.Reset();
        Compare.Rows(Query(native, sql), Read(statement), "ordered");
    }
}
