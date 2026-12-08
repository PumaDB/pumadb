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
internal sealed class M19CoveringScanTests
{
    private const string Setup = "CREATE TABLE t(a,b,c);INSERT INTO t VALUES(5,4,3),(4,8,2),(3,2,1);" +
        "CREATE INDEX tab ON t(a,b);CREATE INDEX tb ON t(b)";

    [TestCase("a", "tab")]
    [TestCase("b", "tb")]
    [TestCase("a,c", null)]
    public void SimpleProjectionsUseTheSameCoveringChoiceAsNative(string columns, string? index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        string sql = "SELECT " + columns + " FROM t";
        using var prepared = db.Prepare(sql).Statement!;
        Assert.That(prepared.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX " + index, StringComparison.Ordinal)), Is.EqualTo(index is not null));
        Compare.Rows(Query(native, sql), Read(prepared), "ordered");
        Assert.That(prepared.GetStatus(StatementStatus.Sorts), Is.Zero);
        prepared.Reset();
        db.DisableTestOptimizations(Database.TestOptimizations.CoveringIndexScan);
        using var disabled = db.Prepare(sql).Statement!;
        Assert.That(disabled.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX", StringComparison.Ordinal)), Is.False);
        Compare.Rows(Query(native, sql + " NOT INDEXED"), Read(disabled), "ordered");
        Compare.Rows(Query(native, sql), Read(prepared), "ordered", "An optimizer test control does not rewrite an existing program");
        db.DisableTestOptimizations(Database.TestOptimizations.None);
        using var restored = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(restored), "ordered");
    }

    [TestCase("SELECT a FROM t ORDER BY rowid", false)]
    [TestCase("SELECT a FROM t NOT INDEXED", false)]
    [TestCase("SELECT a FROM t WHERE rowid=2", false)]
    [TestCase("SELECT a FROM t WHERE rowid='2'", false)]
    [TestCase("SELECT a FROM t INDEXED BY tab", true)]
    public void ExplicitOrderingHintsAndPointLookupsKeepTheirAccessContract(string sql, bool index)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        db.Execute(Setup); Execute(native, Setup);
        using var prepared = db.Prepare(sql).Statement!;
        Compare.Rows(Query(native, sql), Read(prepared), "ordered");
        Assert.That(prepared.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX", StringComparison.Ordinal)), Is.EqualTo(index));
        Assert.That(prepared.GetStatus(StatementStatus.Sorts), Is.Zero);
    }

    [Test]
    public void IndexCreationAndDropReprepareTheExistingProjection()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b,c);INSERT INTO t VALUES(5,4,3),(4,8,2),(3,2,1)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT b FROM t";
        using var prepared = db.Prepare(sql).Statement!;
        foreach (string change in new[] { "", "CREATE INDEX tab ON t(a,b)", "CREATE INDEX tb ON t(b)", "DROP INDEX tb", "DROP INDEX tab" })
        {
            if (change.Length != 0) { db.Execute(change); Execute(native, change); }
            Compare.Rows(Query(native, sql), Read(prepared), "ordered");
            prepared.Reset();
        }
        Assert.That(prepared.GetStatus(StatementStatus.Reprepares), Is.EqualTo(4));
    }

    [TestCase("a,b,c", "a,b,c", false)]
    [TestCase("a,b,c", "a,b", true)]
    [TestCase("a INTEGER PRIMARY KEY,b", "b", false)]
    public void FullScanOnlyUsesAnIndexEstimatedSmallerThanItsTable(string columns, string indexColumns, bool covering)
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(" + columns + ");CREATE INDEX ix ON t(" + indexColumns + ")";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT b FROM t";
        using var prepared = db.Prepare(sql).Statement!;
        bool nativeCovering = Query(native, "EXPLAIN QUERY PLAN " + sql).Any(r => r[3].ToValue()!.ToString()!.Contains("COVERING INDEX", StringComparison.Ordinal));
        Assert.That(nativeCovering, Is.EqualTo(covering));
        Assert.That(prepared.GetQueryPlan().Any(p => p.Detail.Contains("COVERING INDEX", StringComparison.Ordinal)), Is.EqualTo(covering));
        Compare.Rows(Query(native, sql), Read(prepared), "ordered");
    }

    [Test]
    public void DeclaredWidthsCanOutweighTheNumberOfIndexColumns()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        const string setup = "CREATE TABLE t(a,b CHAR(1000),c,d,e);" +
            "INSERT INTO t VALUES(5,'A',4,3,2),(4,'B',5,2,1),(3,'C',6,1,0);" +
            "CREATE INDEX wide ON t(b,a);CREATE INDEX narrow ON t(c,d,a)";
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT a FROM t";
        using var prepared = db.Prepare(sql).Statement!;
        Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain("SCAN t USING COVERING INDEX narrow"));
        Assert.That(prepared.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN t USING COVERING INDEX narrow"));
        Compare.Rows(Query(native, sql), Read(prepared), "ordered");
    }

    [Test]
    public void SimpleProjectionReplansWhenCoveringWidthStatisticsChange()
    {
        using var db = Database.Open(":memory:");
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        void Both(string sql) { db.Execute(sql); Execute(native, sql); }
        Both(Setup + ";CREATE INDEX tca ON t(c,a);ANALYZE;DELETE FROM sqlite_stat1;" +
            "INSERT INTO sqlite_stat1 VALUES('t','tab','12345 3 2 sz=10'),('t','tca','12345 3 2 sz=20');ANALYZE sqlite_schema");
        const string sql = "SELECT a FROM t";
        using var statement = db.Prepare(sql).Statement!;
        Check("SCAN t USING COVERING INDEX tab");
        Both("UPDATE sqlite_stat1 SET stat=CASE idx WHEN 'tab' THEN '12345 3 2 sz=20' ELSE '12345 3 2 sz=10' END;ANALYZE sqlite_schema");
        Check("SCAN t USING COVERING INDEX tca");
        Both("INSERT INTO sqlite_stat1 VALUES('t',NULL,'12345 sz=3');ANALYZE sqlite_schema");
        Check("SCAN t");
        Assert.That(statement.GetStatus(StatementStatus.Reprepares), Is.EqualTo(2));

        void Check(string expected)
        {
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain(expected));
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain(expected));
            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
            statement.Reset();
        }
    }

    [Test]
    public void OriginalWideCoveringLayoutsRetainEveryColumnWithoutSorting(
        [Values(false, true)] bool withoutRowid, [Values(Durability.Normal, Durability.Full)] Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-cover-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            string columns = string.Join(',', Enumerable.Range(1, 119).Select(i => "c" + i));
            string setup = "CREATE TABLE t(" + (withoutRowid ? "a,b,c," : "i INTEGER PRIMARY KEY,") + columns +
                (withoutRowid ? ",PRIMARY KEY(a,b,c)) WITHOUT ROWID;" : ");") + "CREATE INDEX ix ON t(" + columns + ")";
            db.Execute(setup); Execute(native, setup);
            for (int row = 1; row <= 8; row++)
            {
                string values = string.Join(',', Enumerable.Range(1, 119).Select(i => i switch
                {
                    1 => (9 - row).ToString(), 2 => (row % 3).ToString(),
                    _ => (i % 4) switch { 0 => "NULL", 1 => "'r" + row + "c" + i + "'", 2 => "x'0010FE'", _ => (row * 1000 + i).ToString() }
                }));
                string insert = "INSERT INTO t VALUES(" + (withoutRowid ? row + ",2,3," : row + ",") + values + ")";
                db.Execute(insert); Execute(native, insert);
            }
            const string sql = "SELECT * FROM t ORDER BY c1,c2";
            using var prepared = db.Prepare(sql).Statement!;
            Assert.That(Query(native, "EXPLAIN QUERY PLAN " + sql).Select(r => r[3].ToValue()), Does.Contain("SCAN t USING COVERING INDEX ix"));
            for (int repeat = 0; repeat < 2; repeat++)
            {
                var rows = Read(prepared);
                Compare.Rows(Query(native, sql), rows, "ordered");
                Assert.That(rows, Has.Length.EqualTo(8));
                Assert.That(rows[0], Has.Length.EqualTo(withoutRowid ? 122 : 120));
                Assert.That(prepared.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN t USING COVERING INDEX ix"));
                Assert.That(prepared.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                prepared.Reset();
            }
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Test]
    public void DirectCoveringCursorRetainsOwnedKeysAcrossMutationAndReset([Values(false, true)] bool reverse)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { CachePages = 1 } });
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k REAL,p BLOB,s TEXT,pad);" +
            "CREATE INDEX ix ON t(k,p,s);" +
            "INSERT INTO t VALUES(1,2,x'0001','b',NULL),(2,-1,x'00FF','a',NULL)," +
            "(3,2,x'0001','b',NULL),(4,9,x'0102','z',NULL),(5,10,zeroblob(8192),'tail',NULL);" +
            "PRAGMA reverse_unordered_selects=" + (reverse ? "ON" : "OFF");
        db.Execute(setup); Execute(native, setup);
        const string sql = "SELECT id,k,typeof(k),p,s FROM t";
        using var statement = db.Prepare(sql).Statement!;
        Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Does.Contain("SCAN t USING COVERING INDEX ix"));
        for (int repeat = 0; repeat < 2; repeat++)
        {
            using var command = native.CreateCommand(); command.CommandText = sql;
            using var reader = command.ExecuteReader();
            var expected = new List<Cell[]>(); var actual = new List<Cell[]>();
            while (reader.Read())
            {
                expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                actual.Add(Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray());
                if (expected.Count == 1)
                {
                    const string change = "UPDATE t SET pad=coalesce(pad,0)+1;DELETE FROM t WHERE id=3;" +
                        "INSERT OR REPLACE INTO t VALUES(6,4,x'00AB','new',NULL)";
                    Execute(native, change); db.Execute(change);
                }
            }
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
            Compare.Rows(expected.ToArray(), actual.ToArray(), "ordered");
            Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
            statement.Reset();
        }
        Compare.Rows(Query(native, "SELECT * FROM t ORDER BY id"), db.Query("SELECT * FROM t ORDER BY id").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }
}
