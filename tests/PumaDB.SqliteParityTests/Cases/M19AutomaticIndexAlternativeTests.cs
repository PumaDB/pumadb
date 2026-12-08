extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Vm;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AutomaticIndexAlternativeTests
{
    private const string RangeSetup = "CREATE TABLE t1(a,b,x);CREATE TABLE t2(c,d,y);" +
        "CREATE INDEX t1b ON t1(b);CREATE INDEX t2d ON t2(d);ANALYZE sqlite_master;" +
        "INSERT INTO sqlite_stat1 VALUES('t1','t1b','10000 500');" +
        "INSERT INTO sqlite_stat1 VALUES('t2','t2d','10000 500');ANALYZE sqlite_master;";

    internal const string SkipSetup = "CREATE TABLE v(b,d,e);CREATE TABLE u(a,b,c);ANALYZE sqlite_master;" +
        "INSERT INTO sqlite_stat1 VALUES('u','uab','40000 400 1');" +
        "INSERT INTO sqlite_stat1 VALUES('v','vbde','40000 400 1 1');" +
        "INSERT INTO sqlite_stat1 VALUES('v','ve','40000 21');" +
        "CREATE INDEX uab ON u(a,b);CREATE INDEX ve ON v(e);CREATE INDEX vbde ON v(b,d,e);" +
        "DROP TABLE IF EXISTS sqlite_stat4;ANALYZE sqlite_master;";

    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("path").GetString() == "test/autoindex3.test"))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void OriginalAutomaticAndRecursiveGraphsRetainTheirWork(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string sql = item.GetProperty("sql").GetString()!, setup = item.GetProperty("setupSql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            bool recursive = item.GetProperty("id").GetString() == "autoindex3-310";
            var parameters = recursive ? new Dictionary<string, object> { ["?1"] = DBNull.Value, ["?2"] = DBNull.Value } : null;
            Assert.That(Words(NativeGraph(native, sql, parameters)), Is.EqualTo(Words(item.GetProperty("originalPlan").GetString()!)));
            using var statement = db.Prepare(sql).Statement!;
            if(recursive)
            {
                var command = statement.Program.Command is WithCommand with ? with.Command : statement.Program.Command;
                var current = ((SelectCommand)command).Plan.Sources[0].CommonTable!.Query.Compounds[0].Query;
                // Public diagnostics abbreviate recursive arms. Inspect the
                // real prepared paths here, alongside observable work below.
                Assert.That(current.Sources[0].RecursiveReference, Is.True);
                Assert.That(current.AccessPaths!.Select(p => p.Description), Is.EqualTo(new[]
                    { "SCAN children", "SEARCH t2 USING INDEX x1 (pid=? AND rx=?)" }));
            }
            Compare.Rows(Query(native, sql, parameters), Read(statement), "ordered");
            if (!recursive)
            {
                Assert.That(statement.GetQueryPlan().Select(p => p.Detail), Is.EqualTo(new[]
                    { "SEARCH v USING INDEX ve (e>?)", "SEARCH u USING AUTOMATIC COVERING INDEX (b=?)" }));
                // The independent populated control above measures the actual
                // build. PumaDB does not expose a fabricated Bloom-filter node.
                return;
            }
            const string rows = "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<127) " +
                "INSERT INTO t2 SELECT i,i/2,7 FROM n;" +
                "WITH RECURSIVE n(i) AS(VALUES(10000) UNION ALL SELECT i+1 FROM n WHERE i<11999) " +
                "INSERT INTO t2 SELECT i,i-1,7 FROM n;INSERT INTO t2 VALUES(1,127,7),(100000,0,9);";
            Execute(native, rows); db.Execute(rows);
            foreach ((long? parent, long? rx) in new (long?, long?)[] { (0, 7), (1, 7), (63, 7), (0, 9), (null, 7), (0, null), (0, 7) })
            {
                statement.Reset(); statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                statement.BindValue(1, parent is { } p ? SqlValue.FromInteger(p) : SqlValue.Null);
                statement.BindValue(2, rx is { } r ? SqlValue.FromInteger(r) : SqlValue.Null);
                parameters!["?1"] = parent is { } a ? a : DBNull.Value;
                parameters["?2"] = rx is { } b ? b : DBNull.Value;
                var expected = Query(native, sql, parameters);
                if (parent == 0 && rx == 7) Assert.That(expected[0][0], Is.EqualTo(Cell.From(127L)));
                Compare.Rows(expected, Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero,
                    "The nonselective declared x1 equality index must not be shadowed by an automatic index");
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(1024),
                    "Both seed and recursive lookups must avoid scanning the 2,000 disconnected rows");
            }
        });
    }

    [TestCase("d=b", false, Durability.Normal), TestCase("d=b", false, Durability.Full)]
    [TestCase("d>b AND x=y", true, Durability.Normal), TestCase("d>b AND x=y", true, Durability.Full)]
    [TestCase("d<b AND x=y", true, Durability.Normal), TestCase("d<b AND x=y", true, Durability.Full)]
    [TestCase("d IS NULL AND x=y", true, Durability.Normal), TestCase("d IS NULL AND x=y", true, Durability.Full)]
    [TestCase("d IN(5,b) AND x=y", true, Durability.Normal), TestCase("d IN(5,b) AND x=y", true, Durability.Full)]
    public void RangeAndInAlternativesDoNotHideAutomaticEqualityCandidates(
        string predicate, bool automatic, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Execute(native, RangeSetup); db.Execute(RangeSetup);
            string sql = "SELECT * FROM t1,t2 WHERE " + predicate;
            Assert.That(NativeGraph(native, sql).Contains("AUTO", StringComparison.Ordinal), Is.EqualTo(automatic));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("AUTO", StringComparison.Ordinal)),
                Is.EqualTo(automatic), string.Join(" / ", statement.GetQueryPlan().Select(p => p.Detail)));
            Compare.Rows(Query(native, sql), Read(statement), "multiset");

            // The original only asks for a plan on empty tables. This separate
            // companion verifies that the chosen tree contains the whole input,
            // including rows outside any single outer row's range predicate.
            const string rows = "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<96) " +
                "INSERT INTO t1 SELECT i,i%13,CASE WHEN i%11=0 THEN NULL ELSE i%17 END FROM n;" +
                "INSERT INTO t2 SELECT a,b,x FROM t1;INSERT INTO t2 VALUES(100,NULL,2),(101,5,2);";
            Execute(native, rows); db.Execute(rows);
            for (int pass = 0; pass < 3; pass++)
            {
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                Compare.Rows(Query(native, sql), Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), automatic ? Is.Positive : Is.Zero);
                if (pass == 0) Both("SAVEPOINT s;UPDATE t2 SET d=d+100 WHERE c%2=0;INSERT INTO t1 VALUES(999,77,2)");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AutomaticTreeCanBeatADeclaredSkipScan(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Execute(native, SkipSetup); db.Execute(SkipSetup);
            const string sql = "select count(*) from u, v where u.b = v.b and v.e > 34;";
            Assert.That(NativeGraph(native, sql), Does.Contain("SEARCH u USING AUTOMATIC COVERING INDEX (b=?)"));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Select(p => p.Detail),
                Does.Contain("SEARCH u USING AUTOMATIC COVERING INDEX (b=?)"));
            Compare.Rows(Query(native, sql), Read(statement), "ordered");
            const string rows = "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<4096) " +
                "INSERT INTO u SELECT i%16,i%64,CASE i%3 WHEN 0 THEN NULL WHEN 1 THEN 'value' ELSE x'006162' END FROM n;" +
                "WITH RECURSIVE n(i) AS(VALUES(1) UNION ALL SELECT i+1 FROM n WHERE i<1024) " +
                "INSERT INTO v SELECT i%64,i,i%64 FROM n;INSERT INTO v VALUES(NULL,0,50);";
            Execute(native, rows); db.Execute(rows);
            for (int pass = 0; pass < 3; pass++)
            {
                statement.Reset();
                statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true);
                statement.GetStatus(StatementStatus.FullScanSteps, reset: true);
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.EqualTo(4096));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps), Is.LessThan(5000));
                if (pass == 0) Both("SAVEPOINT s;UPDATE u SET b=99 WHERE a=1;INSERT INTO v VALUES(99,0,50)");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ARealEqualityIndexAndASingleProbeKeepTheirDeclaredAccess(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Execute(native, RangeSetup); db.Execute(RangeSetup);
            const string rows = "INSERT INTO t1 VALUES(1,5,2);INSERT INTO t2 VALUES(1,7,2),(2,1,2),(3,99,NULL)";
            Execute(native, rows); db.Execute(rows);
            foreach (string sql in new[]
            {
                "SELECT * FROM t1 CROSS JOIN t2 WHERE t1.rowid=1 AND d>b AND x=y",
                "SELECT * FROM t1 CROSS JOIN t2 INDEXED BY t2d WHERE d>b AND x=y",
                "SELECT * FROM t1,t2 WHERE d=b AND x=y"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                string plan = string.Join(" / ", statement.GetQueryPlan().Select(p => p.Detail));
                TestContext.Out.WriteLine(sql + "\n" + NativeGraph(native, sql) + "\n" + plan);
                Assert.That(statement.GetQueryPlan().All(p => !p.Detail.Contains("AUTO", StringComparison.Ordinal)), Is.True, sql + "\n" + plan);
                Compare.Rows(Query(native, sql), Read(statement), "multiset");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows), Is.Zero);
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ACompletedRecursiveConsumerCanStillUseAnAutomaticIndex(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE probes(k);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO probes SELECT x FROM n;";
            Execute(native, setup); db.Execute(setup);
            const string sql = "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<512) " +
                "SELECT count(*) FROM probes CROSS JOIN n ON n.x=probes.k";
            Assert.That(NativeGraph(native, sql), Does.Contain("SEARCH n USING AUTOMATIC COVERING INDEX"));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.StartsWith("SEARCH n USING AUTOMATIC COVERING INDEX", StringComparison.Ordinal)), Is.True);
            for (int pass = 0; pass < 2; pass++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true), Is.EqualTo(512));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AutomaticWithoutRowidInputUsesItsPhysicalPrimaryTree(Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t1(a INT,b INT,x INT,PRIMARY KEY(a,b)) WITHOUT ROWID;" +
                "INSERT INTO t1 VALUES(1,2,90),(1,3,91),(1,4,92);" +
                "CREATE TABLE t2a(c INTEGER PRIMARY KEY,i1 INT);CREATE TABLE t2b(i1 INTEGER PRIMARY KEY,d INT);" +
                "CREATE VIEW t2(c,d) AS SELECT c,d FROM t2a NATURAL JOIN t2b;" +
                "INSERT INTO t2a VALUES(3,93),(4,94),(5,95),(6,96),(7,97);" +
                "INSERT INTO t2b VALUES(91,11),(92,22),(93,33),(94,44),(95,55);";
            Execute(native, setup); db.Execute(setup);
            const string sql = "SELECT t1.*,t2.* FROM t2 LEFT OUTER JOIN t1 ON b=c ORDER BY +b";
            Assert.That(NativeGraph(native, sql), Does.Contain("SEARCH t1 USING AUTOMATIC COVERING INDEX"));
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.StartsWith("SEARCH t1 USING AUTOMATIC COVERING INDEX", StringComparison.Ordinal)), Is.True);
            for (int pass = 0; pass < 3; pass++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true), Is.EqualTo(pass == 1 ? 4 : 3));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (pass == 0) Both("SAVEPOINT s;INSERT INTO t1 VALUES(2,5,93);UPDATE t1 SET x=101 WHERE b=3");
                if (pass == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void AutomaticAlternativesOwnMixedKeysAndPayloadsAcrossSpillAndRebind(
        [Values(1024, 2097152)] int budget, [Values("=", "IS")] string comparison,
        [Values("binary", "nocase")] string collation, [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-auto-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new()
                { QueryMemoryBytes = budget, Storage = new() { Durability = mode } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            const string setup = "CREATE TABLE l(k,j);CREATE TABLE r(k,j,payload);CREATE INDEX rk ON r(k);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<256) INSERT INTO r " +
                "SELECT x%7,CASE x%6 WHEN 0 THEN NULL WHEN 1 THEN 1 WHEN 2 THEN '1' WHEN 3 THEN 'a' WHEN 4 THEN 'A' ELSE x'31' END," +
                "CASE x%3 WHEN 0 THEN NULL WHEN 1 THEN printf('%0200d',x) ELSE CAST(printf('%0200d',x) AS BLOB) END FROM n;" +
                "INSERT INTO l SELECT k,j FROM r WHERE rowid<=16;";
            Execute(native, setup); db.Execute(setup);
            string sql = "SELECT l.rowid,r.rowid,r.j,r.payload FROM l CROSS JOIN r " +
                "WHERE r.k>l.k+?1 AND r.j COLLATE " + collation + " " + comparison + " l.j";
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement.GetQueryPlan().Any(p => p.Detail.Contains("AUTOMATIC", StringComparison.Ordinal)), Is.True);
            foreach (long shift in new[] { 0L, -1L, 5L, 0L })
            {
                statement.Bind(1, shift);
                var expected = Query(native, sql, new Dictionary<string, object> { ["?1"] = shift });
                var owned = new List<SqlValue[]>(); ResultCode code;
                while ((code = statement.Step()) == ResultCode.Row)
                    owned.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
                Assert.That(code, Is.EqualTo(ResultCode.Done));
                Assert.That(statement.GetStatus(StatementStatus.AutomaticIndexRows, reset: true), Is.EqualTo(256));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.Zero);
                long spilled = statement.GetStatus(StatementStatus.SpillBytes, reset: true);
                Assert.That(spilled, budget == 1024 ? Is.Positive : Is.Zero);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(expected, owned.Select(r => r.Select(CellValue).ToArray()).ToArray(), "multiset");
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
