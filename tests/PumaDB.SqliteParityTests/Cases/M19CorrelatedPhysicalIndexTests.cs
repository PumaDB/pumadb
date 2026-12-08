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
internal sealed class M19CorrelatedPhysicalIndexTests
{
    [TestCase(Durability.Normal)]
    [TestCase(Durability.Full)]
    public void OriginalAutoindex1CorrelatedScalarBuildsOnceAndRebuildsAfterReset(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a,b);INSERT INTO t1 VALUES(1,11);INSERT INTO t1 VALUES(2,22);" +
                "INSERT INTO t1 SELECT a+2,b+22 FROM t1;INSERT INTO t1 SELECT a+4,b+44 FROM t1;" +
                "CREATE TABLE t2(c,d);INSERT INTO t2 SELECT a,900+b FROM t1;" +
                "PRAGMA automatic_index=ON;ANALYZE;UPDATE sqlite_stat1 SET stat='10000' WHERE tbl='t1';" +
                "UPDATE sqlite_stat1 SET stat='16' WHERE tbl='t2';ANALYZE sqlite_master;";
            Both(setup);
            const string sql = "SELECT b, (SELECT d FROM t2 WHERE c=a) FROM t1";
            Assert.That(NativeGraph(native, sql), Does.Contain("SEARCH t2 USING AUTOMATIC COVERING INDEX"));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(string.Join('\n', statement.GetQueryPlan().Select(p => p.Detail)), Does.Contain("SEARCH t2 USING AUTOMATIC COVERING INDEX"));
            for (int run = 0; run < 3; run++)
            {
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(8));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThanOrEqualTo(16));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (run == 0) Both("SAVEPOINT s;UPDATE t2 SET d=d+100");
                if (run == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            foreach (string control in new[] {
                "SELECT b,(SELECT d FROM t2 WHERE c=a) FROM t1 WHERE rowid=1",
                "SELECT b,(SELECT d FROM t2 NOT INDEXED WHERE c=a) FROM t1" })
            {
                Assert.That(NativeGraph(native, control), Does.Not.Contain("AUTOMATIC"));
                using var once = db.Prepare(control).Statement!;
                Compare.Rows(Query(native, control), Read(once), "ordered");
                Assert.That(once.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
            }
            Both("PRAGMA automatic_index=OFF");
            using var disabled = db.Prepare(sql).Statement!;
            Compare.Rows(Query(native, sql), Read(disabled), "ordered");
            Assert.That(disabled.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void PhysicalCorrelatedStoresOwnTheirRowsAcrossBindingsReadersAndSpill(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values(1024, 2097152)] int budget,
        [Values("scalar", "aggregate", "in", "exists")] string shape)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-physical-auto-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { QueryMemoryBytes = budget, Storage = new() { Durability = mode } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            const string setup = "CREATE TABLE p(k);CREATE TABLE d(k,v,payload);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) " +
                "INSERT INTO d SELECT x%16,x,printf('%0200d',x) FROM n;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO p SELECT x%16 FROM n;" +
                "INSERT INTO p VALUES(NULL),(999);ANALYZE;UPDATE sqlite_stat1 SET stat='10000' WHERE tbl='p';ANALYZE sqlite_master;";
            Execute(native, setup); db.Execute(setup);
            string sql = shape switch
            {
                "scalar" => "SELECT p.rowid,(SELECT d.payload FROM d WHERE d.k=p.k AND d.v>?1 ORDER BY d.v) FROM p ORDER BY p.rowid",
                "aggregate" => "SELECT p.rowid,(SELECT sum(d.v) FROM d WHERE d.k=p.k AND d.v>?1) FROM p ORDER BY p.rowid",
                "in" => "SELECT p.rowid FROM p WHERE p.rowid IN(SELECT d.v FROM d WHERE d.k=p.k AND d.v>?1) ORDER BY p.rowid",
                _ => "SELECT p.rowid FROM p WHERE EXISTS(SELECT 1 FROM d WHERE d.k=p.k AND d.v>?1) ORDER BY p.rowid"
            };
            using var first = db.Prepare(sql).Statement!;
            using var second = db.Prepare(sql).Statement!;
            foreach (long value in new[] { 0L, 128L, 300L, 0L })
            {
                var parameters = new Dictionary<string, object> { ["?1"] = value };
                Assert.That(NativeGraph(native, sql, parameters), Does.Match("SEARCH d(?: EXISTS)? USING AUTOMATIC"));
                var golden = Query(native, sql, parameters);
                first.Bind(1, value); second.Bind(1, value);
                first.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                second.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                first.GetStatus(StatementStatus.SpillBytes, reset: true);
                var a = Begin(first); var b = Begin(second);
                if (a.Count != 0) a.AddRange(Read(first));
                if (b.Count != 0) b.AddRange(Read(second));
                Compare.Rows(golden, a.ToArray(), "ordered");
                Compare.Rows(golden, b.ToArray(), "ordered");
                Assert.That(first.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(256));
                Assert.That(second.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(256));
                Assert.That(first.GetStatus(StatementStatus.SpillBytes), budget == 1024 ? Is.Positive : Is.Zero);
                Assert.That(first.Reset(), Is.EqualTo(ResultCode.Ok));
                Assert.That(second.Reset(), Is.EqualTo(ResultCode.Ok));
                // The owned cells above remain readable after both stores close.
                Compare.Rows(golden, a.ToArray(), "ordered");
            }
        }
        finally { Directory.Delete(folder, true); }

        static List<Cell[]> Begin(Statement statement)
        {
            var result = statement.Step();
            Assert.That(result, Is.EqualTo(ResultCode.Row).Or.EqualTo(ResultCode.Done));
            return result == ResultCode.Row ? [Enumerable.Range(0, statement.ColumnCount).Select(i => CellValue(statement.CopyValue(i))).ToArray()] : [];
        }
    }
}
