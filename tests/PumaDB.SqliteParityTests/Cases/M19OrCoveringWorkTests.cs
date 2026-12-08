using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19OrCoveringWorkTests
{
    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void BranchResidualsPrecedeDeduplicationAndKeepCorrelatedFallbacks(Durability mode, bool withoutRowid)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t(id INTEGER PRIMARY KEY,a INT,b TEXT COLLATE nocase,c,payload)" +
                (withoutRowid ? " WITHOUT ROWID" : "") + ";CREATE INDEX tac ON t(a,c);CREATE INDEX tbc ON t(b,c);" +
                "INSERT INTO t VALUES(1,1,'one',10,'x'),(2,1,'TWO',20,'y'),(3,2,'two',30,'z')," +
                "(4,NULL,NULL,40,'n'),(5,2,'other',NULL,'null'),(6,3,'0002',2,'numeric');" +
                "CREATE TABLE u(k PRIMARY KEY,v);INSERT INTO u VALUES(1,1),(2,2)");
            using var function = db.RegisterScalar("identity", 1, (context, values) => context.SetResult(values[0]));
            native.CreateFunction("identity", (long value) => value);
            string[] predicates =
            [
                "(a=1 AND c=999) OR (b='two' AND c>=20)",
                "(b='two' AND c>=20) OR (a=1 AND c=999)",
                "(a=1 AND c>=10) OR (b='two' AND c<=30)",
                "c>=20 AND (a=1 OR b='two')",
                "a IS NULL OR b IS NULL",
                "a=1 OR b=2", "a=1 OR b='two' COLLATE binary",
                "(a=1 AND identity(c)>10) OR b='two'",
                "a=(SELECT v FROM u WHERE k=1) OR b='two'",
                "a=(SELECT v FROM u WHERE k=t.id) OR b='two'",
                "(a=1 OR b='two') AND payload<>'y'"
            ];
            foreach (string predicate in predicates)
            {
                string sql = "SELECT id,c FROM t WHERE " + predicate + " ORDER BY id";
                using var statement = db.Prepare(sql).Statement!;
                Check();
                Both("SAVEPOINT edit;UPDATE t SET c=999,b='one',payload='changed' WHERE id=2"); Check();
                Both("ROLLBACK TO edit;RELEASE edit"); Check();
                void Check()
                {
                    Compare.Rows(Query(native, sql), Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            // A scalar that reads an outer payload must keep that column live
            // even though the selected v index covers the direct projection.
            const string correlated = "SELECT a,(SELECT payload FROM u WHERE k=t.id) FROM t WHERE a=1 ORDER BY id";
            Compare.Rows(Query(native, correlated), M19DeleteLegacyTests.All(db, correlated), "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19OrCoveringWorkTests.cs", StringComparison.Ordinal)).Clone();
    });
    private static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/whereD.test")), "native", sourceFileName: "whereD.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalOrBranchesRetainCoveringReadsAndBoundedWork(JsonElement item, Durability mode)
    {
        var original = Original.Value.Single(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        Assert.That(original.GetProperty("status").GetString(), Is.EqualTo("passed"));
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            int end = item.GetProperty("endCall").GetInt32();
            for (int i = 0; i < end; i++)
            {
                string sql = Source.Value.GetProperty("sqlCalls")[i].GetString()!
                    .Replace("synchronous=NORMAL", "synchronous=" + mode, StringComparison.Ordinal);
                var expected = M19DeleteLegacyTests.All(native, sql);
                Compare.Rows(Rows(Source.Value.GetProperty("nativeRows")[i]), expected, "ordered");
                Compare.Rows(expected, M19DeleteLegacyTests.All(db, sql), "ordered");
            }
            string tested = item.GetProperty("sql").GetString()!;
            string table = item.GetProperty("table").GetString()!;
            using var statement = db.Prepare(tested).Statement!;
            Check(); Check();
            string insert = table switch
            {
                "t3" => "INSERT INTO t3 SELECT x,'decoy'||x,NULL FROM n",
                "t4" => "INSERT INTO t4 SELECT 'decoy'||x,NULL FROM n",
                _ => "INSERT INTO x1 SELECT x,x,x,x,NULL FROM n"
            };
            Both("SAVEPOINT growth;WITH RECURSIVE n(x) AS(VALUES(1001) UNION ALL SELECT x+1 FROM n WHERE x<5096) " + insert);
            Check();
            Both("ROLLBACK TO growth;RELEASE growth");
            Check();
            foreach (string sql in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");

            void Check()
            {
                var expected = Query(native, tested);
                Compare.Rows(Rows(item.GetProperty("expectedRows")), expected, "ordered", "Original typed golden");
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                Compare.Rows(expected, actual, "ordered");
                Assert.That(work, Is.LessThanOrEqualTo(32 + 4 * item.GetProperty("nativeSearchCount").GetInt64()));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                var plans = statement.GetQueryPlan().Select(p => p.Detail).Where(p => p.StartsWith("SEARCH " + table + " ", StringComparison.Ordinal)).ToArray();
                // Covering is an execution property: these branches decode the
                // index row directly. Noncovering controls must still fetch
                // the table's omitted payload, including scalar-bound cases.
                string branches = string.Concat(plans.Select(p => p.Contains("INTEGER PRIMARY KEY", StringComparison.Ordinal) ? 'R' :
                    p.Contains("COVERING INDEX", StringComparison.Ordinal) ? 'C' : 'T'));
                Assert.That(branches, Is.EqualTo(item.GetProperty("branches").GetString()), string.Join("; ", statement.GetQueryPlan().Select(p => p.Detail)));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static Cell[][] Rows(JsonElement value) => JsonSerializer.Deserialize<Cell[][]>(value.GetRawText())!
        .Select(row => row.Select(cell => cell.Type == "text-utf8" ? Cell.From(Encoding.UTF8.GetString(Convert.FromHexString(cell.Value!))) : cell).ToArray()).ToArray();
}
