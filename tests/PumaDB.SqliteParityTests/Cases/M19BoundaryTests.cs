extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19BoundaryTests
{
    [TestCase("\"\"", "no such column: \"\" - should this be a string literal in single-quotes?")]
    [TestCase("\"missing\"", "no such column: \"missing\" - should this be a string literal in single-quotes?")]
    [TestCase("\"true\"", "no such column: \"true\" - should this be a string literal in single-quotes?")]
    [TestCase("`true`", "no such column: true")]
    [TestCase("[false]", "no such column: false")]
    [TestCase("t.\"missing\"", "no such column: t.missing")]
    public void MissingQuotedIdentifiersPreserveNativeDiagnostics(string expression, string golden)
    {
        using var native = new NativeConnection("Data Source=:memory:"); native.Open();
        using var managed = Database.Open(":memory:");
        // select7-6.6 explicitly disables the legacy double-quoted-string
        // fallback. The alternative-project worker's native default differs.
        Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!, 1013, 0, out _), Is.Zero);
        const string setup = "CREATE TABLE t(x);INSERT INTO t VALUES(1)";
        using var command = native.CreateCommand(); command.CommandText = setup; command.ExecuteNonQuery(); managed.Execute(setup);
        command.CommandText = "SELECT " + expression + " FROM t";
        Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => command.ExecuteReader())!.Message, Does.Contain(golden));
        var prepared = managed.Prepare(command.CommandText); using var statement = prepared.Statement;
        Assert.That(prepared.Code, Is.EqualTo(ResultCode.Error));
        Assert.That(managed.LastError?.Message, Is.EqualTo(golden));
    }

    [Test]
    public void QuotedNamesResolveColumnsAndAliasesBeforeReportingLiteralHints()
    {
        var scenario = new Scenario("m19-quoted-resolution", [
            new("CREATE TABLE t(\"\" INTEGER,\"true\" INTEGER,\"false\" INTEGER);INSERT INTO t VALUES(7,8,9)", "nonquery"),
            new("SELECT \"\",\"true\",[false],t.\"true\",`true` FROM t"),
            new("SELECT 1 AS \"missing\" FROM t WHERE \"missing\"=1")]);
        Check(scenario, 1, [[Cell.From(7L),Cell.From(8L),Cell.From(9L),Cell.From(8L),Cell.From(8L)]]);
        Check(scenario, 2, [[Cell.From(1L)]]);
    }

    [Test]
    public void VirtualTableAndUnrelatedTriggerCanShareAName()
    {
        // schema4's mixed FTS3 branch uses only the schema namespace contract.
        // Exercise that contract with retained FTS4 on both independent engines.
        var scenario=new Scenario("m19-virtual-trigger-namespace",[
            new("CREATE TABLE target(x); CREATE TABLE log(x); CREATE TRIGGER search AFTER INSERT ON target BEGIN INSERT INTO log VALUES(new.x); END;" +
                "CREATE VIRTUAL TABLE search USING fts4(body); INSERT INTO search VALUES('hello'); INSERT INTO target VALUES(1)","nonquery"),
            new("SELECT body FROM search WHERE search MATCH 'hello'"),
            new("DROP TABLE search; INSERT INTO target VALUES(2)","nonquery"),
            new("SELECT x FROM log ORDER BY x")]);
        Check(scenario,1,[[Cell.From("hello")]]);
        Check(scenario,3,[[Cell.From(1L)],[Cell.From(2L)]]);
    }

    [TestCase("UNION", "1,2,3")]
    [TestCase("EXCEPT", "1,3")]
    [TestCase("INTERSECT", "2")]
    public void CompoundSetUsesKeyOrderBeforeLimit(string operation, string golden)
    {
        var scenario = new Scenario("m19-compound-" + operation, [
            new("CREATE TABLE a(x); CREATE TABLE b(x); INSERT INTO a VALUES(3),(1),(2),(2); INSERT INTO b VALUES(2)", "nonquery"),
            new($"SELECT x FROM a {operation} SELECT x FROM b"),
            new($"SELECT x FROM a {operation} SELECT x FROM b LIMIT 1 OFFSET 1")
        ]);
        var expected = golden.Split(',').Select(x => new[] { Cell.From(long.Parse(x)) }).ToArray();
        Check(scenario, 1, expected);
        Check(scenario, 2, expected.Skip(1).Take(1).ToArray());
    }

    [Test]
    public void CompoundOrderUsesRegisteredCollation()
    {
        var scenario = new Scenario("m19-compound-custom-collation", [
            new("", "register", Callback: "c1-reverse"),
            new("SELECT 'alpha' AS x UNION SELECT 'gamma' UNION SELECT 'beta' ORDER BY x COLLATE c1")
        ]);
        Check(scenario, 1, [[Cell.From("gamma")], [Cell.From("beta")], [Cell.From("alpha")]]);
    }

    [TestCase("ORDER BY -1")]
    [TestCase("ORDER BY +-1")]
    [TestCase("GROUP BY -1")]
    [TestCase("GROUP BY +0")]
    public void SignedSmallIntegerOrdinalsAreValidated(string clause)
    {
        using var worker = new WorkerClient();
        var scenario = new Scenario("m19-signed-ordinal-" + clause, [new("SELECT 1 " + clause)]);
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
            Assert.That(result.Observations[0].Error?.Message, Does.Contain("1st " + clause[..8].Trim() + " term out of range - should be between 1 and 1"));
    }

    [TestCase("0")]
    [TestCase("1.5")]
    [TestCase("NULL")]
    [TestCase("x'01'")]
    public void SingleTokenIndexLiteralsAreExpressions(string expression)
    {
        var scenario = new Scenario("m19-literal-index-" + expression, [
            new($"CREATE TABLE t(c1); CREATE INDEX ix ON t({expression}) WHERE NULL IN(c1); INSERT INTO t VALUES(1),(NULL)", "nonquery"),
            new("SELECT c1 FROM t ORDER BY c1"), new("PRAGMA integrity_check")
        ]);
        Check(scenario, 1, [[Cell.From(null)], [Cell.From(1L)]]);
    }

    [TestCase("$.a.")]
    [TestCase("$.a[bad]")]
    public void InvalidJsonPathReportsTheCompleteArgument(string path)
    {
        using var worker = new WorkerClient();
        var scenario = new Scenario("m19-json-path-" + path, [
            new($"SELECT json_extract('{{\"a\":[]}}','{path}')"),
            new($"SELECT json_set('{{\"a\":[]}}','{path}',1)")
        ]);
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        foreach (var observation in result.Observations)
            Assert.That(observation.Error?.Message, Does.Contain("bad JSON path: '" + path + "'"));
    }

    [TestCase("INSERT INTO t VALUES(NULL,9)", 1)]
    [TestCase("INSERT OR REPLACE INTO t VALUES(2,9)", 2)]
    public void FailedSelfReferencingInsertPreservesNativeLastRowid(string sql, long rowid)
    {
        var scenario = new Scenario("m19-fk-rowid-" + sql, [
            new("PRAGMA foreign_keys=ON; CREATE TABLE t(id INTEGER PRIMARY KEY,p REFERENCES t); INSERT INTO t VALUES(1,1)", "nonquery"),
            new(sql, "nonquery"), new("SELECT last_insert_rowid(),changes();"), new("SELECT * FROM t")
        ]);
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations[1].Error?.Message, Does.Contain("FOREIGN KEY constraint failed"));
            Compare.Rows([[Cell.From(rowid), Cell.From(0L)]], result.Observations[2].Results[0].Rows, "ordered");
            Compare.Rows([[Cell.From(1L), Cell.From(1L)]], result.Observations[3].Results[0].Rows, "ordered");
        }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public void InsertSelectRejectsWrongWidthBeforeReadingAnEmptySource(bool namedColumns, bool empty)
    {
        using var worker = new WorkerClient();
        var scenario = new Scenario($"m19-insert-select-width-{namedColumns}-{empty}", [
            new("CREATE TABLE target(a,b); CREATE TABLE source(a,b,c);" +
                (empty ? "" : "INSERT INTO source VALUES(1,2,3);"), "nonquery"),
            new("INSERT INTO target" + (namedColumns ? "(a,b)" : "") + " SELECT * FROM source", "nonquery"),
            new("SELECT count(*) FROM target")
        ]);
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations[1].Error?.Message, Does.Contain(namedColumns
                ? "3 values for 2 columns" : "table target has 2 columns but 3 values were supplied"));
            Compare.Rows([[Cell.From(0L)]], result.Observations[2].Results[0].Rows, "ordered");
        }
    }

    [TestCase("INDEXED BY ix")]
    [TestCase("NOT INDEXED")]
    public void MutationIndexHintsPreserveUpdatedAndDeletedRows(string hint)
    {
        var scenario = new Scenario("m19-mutation-hint-" + hint, [
            new("CREATE TABLE t(id INTEGER PRIMARY KEY,v); CREATE INDEX ix ON t(v); INSERT INTO t VALUES(1,1),(2,2),(3,2)", "nonquery"),
            new($"UPDATE t {hint} SET v=v+10 WHERE v=2", "nonquery"),
            new($"DELETE FROM t {hint} WHERE v=1", "nonquery"),
            new("SELECT * FROM t ORDER BY id"), new("PRAGMA integrity_check")
        ]);
        Check(scenario, 3, [[Cell.From(2L), Cell.From(12L)], [Cell.From(3L), Cell.From(12L)]]);
    }

    [TestCase("INDEXED BY ix")]
    [TestCase("NOT INDEXED")]
    public void UpdateFromHonorsHintsWithoutUsingUnboundJoinValues(string hint)
        => Check(new Scenario("m19-update-from-hint-" + hint, [
            new("CREATE TABLE t(id INTEGER PRIMARY KEY,v); CREATE INDEX ix ON t(v);" +
                "CREATE TABLE source(old,new); INSERT INTO source VALUES(2,20); INSERT INTO t VALUES(1,1),(2,2),(3,2)", "nonquery"),
            new($"UPDATE t {hint} SET v=source.new FROM source WHERE t.v=source.old", "nonquery"),
            new("SELECT * FROM t ORDER BY id")
        ]), 2, [[Cell.From(1L), Cell.From(1L)], [Cell.From(2L), Cell.From(20L)], [Cell.From(3L), Cell.From(20L)]]);

    private static void Check(Scenario scenario, int step, Cell[][] expected)
    {
        using var worker = new WorkerClient();
        var response = worker.Run(scenario);
        Assert.That(response.Failure, Is.Null);
        Compare.Runs(scenario, response.Native!, response.Puma!);
        foreach (var result in new[] { response.Native!, response.Puma! })
        {
            Assert.That(result.Observations.All(o => o.Error is null), Is.True);
            Compare.Rows(expected, result.Observations[step].Results[0].Rows, "ordered");
        }
    }
}
