extern alias Native;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19DistinctAggregatePlanTests
{
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/distinctagg.test")),
        "native", sourceFileName: "distinctagg.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19DistinctAggregatePlanTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalDistinctAggregateProgramsRetainTheirFixturesAndWork(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        int occurrence = item.GetProperty("occurrence").GetInt32();
        var assertions = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(70));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        var original = assertions.Where(e => e.GetProperty("id").GetString() == id).ElementAt(occurrence - 1);
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        var originalSql = Original.Value.Where(e => e.GetProperty("kind").GetString() == "sql-start" && e.GetProperty("id").GetString() == id).ElementAt(occurrence - 1);
        using var sqlDetail = JsonDocument.Parse(originalSql.GetProperty("detail").GetString()!);
        Assert.That(sqlDetail.RootElement.GetProperty("sql").GetString(), Is.EqualTo(item.GetProperty("explainSql").GetString()));

        WithDatabases(mode, (db, native) =>
        {
            Both(item.GetProperty("setupSql").GetString()!);
            string sql = item.GetProperty("sql").GetString()!;
            bool expected = item.GetProperty("expected").GetBoolean();
            var program = Query(native, item.GetProperty("explainSql").GetString()!);
            using var statement = db.Prepare(sql).Statement!;
            var plan = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
            if (item.GetProperty("invariant").GetString() == "temporary-distinct")
            {
                Assert.That(program.Any(r => Equals(r[1].ToValue(), "OpenEphemeral")), Is.EqualTo(expected));
                Assert.That(plan.Any(p => p.StartsWith("USE TEMP B-TREE FOR ", StringComparison.Ordinal) && p.EndsWith("(DISTINCT)", StringComparison.Ordinal)),
                    Is.EqualTo(expected), "Actual aggregate DISTINCT strategy");
            }
            else
            {
                long root = Convert.ToInt64(Query(native, "SELECT rootpage FROM sqlite_schema WHERE name='t3'")[0][0].ToValue());
                Assert.That(program.Any(r => Equals(r[1].ToValue(), "OpenRead") && Convert.ToInt64(r[3].ToValue()) == root), Is.EqualTo(expected));
                Assert.That(plan.Any(p => Regex.IsMatch(p, @"\bt3\b")), Is.EqualTo(expected));
            }
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            // Each owner retains its original complete population. These extra
            // rows detect an accidentally omitted join or stale group state.
            Both("SAVEPOINT changed;INSERT INTO t1 VALUES(99,'E',99);INSERT INTO t2 VALUES(99,99,'extra')");
            Compare.Rows(Query(native, sql), Read(statement), "ordered"); statement.Reset();
            Both("ROLLBACK TO changed;RELEASE changed");
            Compare.Rows(Query(native, sql), Read(statement), "ordered"); statement.Reset();
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                [[Cell.From(db.Changes), Cell.From(db.TotalChanges), Cell.From(db.LastInsertRowId)]], "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [Test]
    public void OrderedDistinctUsesBoundedPreviousKeysAndUnorderedDistinctStillSpills(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("ordered", "unordered", "grouped", "rowid")] string kind)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(a,b);" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096) " +
                "INSERT INTO t SELECT x%8,x%2048 FROM n;CREATE INDEX ib ON t(b);CREATE INDEX iab ON t(a,b)";
            Execute(native, setup); db.Execute(setup);
            string sql = kind switch
            {
                "ordered" => "SELECT count(DISTINCT b) FROM t INDEXED BY ib",
                "unordered" => "SELECT count(DISTINCT b) FROM t NOT INDEXED",
                "grouped" => "SELECT a,count(DISTINCT b) FROM t INDEXED BY iab GROUP BY a",
                _ => "SELECT count(DISTINCT rowid) FROM t INDEXED BY ib"
            };
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.SpillBytes, true), kind == "unordered" ? Is.GreaterThan(0) : Is.Zero,
                    "Observe actual temporary writes, including a positive fallback control");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        }, queryMemoryBytes: 4096);
    }

    [Test]
    public void OrderedDistinctPreservesNullCollationFilterAndAggregateOrderContracts(
        [Values(Durability.Normal, Durability.Full)] Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            const string setup = "CREATE TABLE t(g,v TEXT COLLATE NOCASE,p);CREATE INDEX igv ON t(g,v);" +
                "INSERT INTO t VALUES(1,'a',1),(1,'A',0),(1,NULL,1),(1,'b',2),(1,'b',3),(2,NULL,2),(2,'X',1),(2,'x',3),(2,'y',4)";
            Execute(native, setup); db.Execute(setup);
            foreach (string sql in new[]
            {
                "SELECT g,count(DISTINCT v) FROM t INDEXED BY igv GROUP BY g",
                "SELECT g,count(DISTINCT v COLLATE binary) FROM t INDEXED BY igv GROUP BY g",
                "SELECT g,count(DISTINCT v) FILTER(WHERE p>0) FROM t INDEXED BY igv GROUP BY g",
                "SELECT g,group_concat(DISTINCT v ORDER BY p DESC) FROM t INDEXED BY igv GROUP BY g",
                "SELECT count(DISTINCT v) FROM t INDEXED BY igv WHERE g=1",
                "SELECT count(DISTINCT v) FROM t INDEXED BY igv WHERE g IN(1,2)"
            })
            {
                using var statement = db.Prepare(sql).Statement!;
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
            }
        });
    }

    [Test]
    public void ManagedAggregateReceivesOneNullAndOwnedTextAfterResetAndIndexRemoval(
        [Values(Durability.Normal, Durability.Full)] Durability mode,
        [Values("UTF-8", "UTF-16le", "UTF-16be")] string encoding)
    {
        WithDatabases(mode, (db, native) =>
        {
            int managedCalls = 0, nativeCalls = 0;
            var retained = new List<SqlValue>();
            using var registration = db.RegisterAggregate("all_values", 1, () => new CountArguments(value =>
                { managedCalls++; retained.Add(value.OwnedCopy()); }));
            native.CreateAggregate<string?, long>("all_values", 0, (state, value) => { nativeCalls++; return state + 1; });
            Both($"PRAGMA encoding='{encoding}';CREATE TABLE t(v TEXT COLLATE NOCASE);CREATE INDEX iv ON t(v);" +
                "INSERT INTO t VALUES(NULL),(NULL),('A'),('a'),('x'),('X'),('日本語'),('日本語')");
            const string sql = "SELECT all_values(DISTINCT v) FROM t";
            using var statement = db.Prepare(sql).Statement!;
            for (int pass = 0; pass < 3; pass++)
            {
                if (pass == 2) Both("DROP INDEX iv");
                managedCalls = nativeCalls = 0; retained.Clear();
                Compare.Rows(Query(native, sql), Read(statement), "ordered");
                Assert.That(nativeCalls, Is.EqualTo(4));
                Assert.That(managedCalls, Is.EqualTo(nativeCalls));
                Assert.That(retained.Count(v => v.Type == StorageClass.Null), Is.EqualTo(1));
                Assert.That(retained.Any(v => v.Type == StorageClass.Text && v.GetText() == "日本語"), Is.True);
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    private sealed class CountArguments(Action<SqlValue> observe) : AggregateFunction
    {
        private long _count;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        { observe(arguments[0]); _count++; }
        public override void Finish(FunctionContext context) => context.SetResult(_count);
    }
}
