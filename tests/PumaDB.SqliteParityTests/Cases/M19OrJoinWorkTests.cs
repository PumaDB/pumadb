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
internal sealed class M19OrJoinWorkTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CorrelatedSeekDependenciesRetainAliasesOuterJoinsAndBindings(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE a(k INTEGER PRIMARY KEY,v);CREATE INDEX av ON a(v);" +
                "CREATE TABLE b(k INTEGER PRIMARY KEY,name);CREATE TABLE c(k,v);CREATE INDEX ck ON c(k,v);" +
                "INSERT INTO a VALUES(1,NULL),(2,1),(3,2),(4,3),(5,4),(6,5),(7,6);" +
                "INSERT INTO b VALUES(1,'one'),(2,'two'),(3,'three'),(4,'four');" +
                "INSERT INTO c VALUES(1,1),(2,NULL),(2,2),(3,3),(4,4)");
            string[] queries =
            [
                "SELECT a.k,b.k FROM a,b WHERE b.k>=?1 AND (a.v=(SELECT sum(v) FROM c WHERE c.k<b.k) OR a.k=1) ORDER BY 2,1",
                "SELECT a.k,b.k FROM b,a WHERE b.k>=?1 AND (a.v=(SELECT sum(v) FROM c WHERE c.k<b.k) OR a.k=1) ORDER BY 2,1",
                "SELECT a.k,b.k FROM a,b WHERE b.k>=?1 AND a.v=(SELECT max(a.v) FROM c a WHERE a.k<=b.k) ORDER BY 2,1",
                "SELECT a.k,b.k FROM a LEFT JOIN b ON a.v=(SELECT max(c.v) FROM c WHERE c.k=b.k) WHERE a.k>=?1 ORDER BY 1,2",
                "SELECT a.k FROM a WHERE a.k>=?1 AND (a.v=(SELECT sum(c.v) FROM c WHERE c.k=a.k) OR a.k=1) ORDER BY 1",
                "SELECT a.k,b.k FROM a,b WHERE b.k>=?1 AND a.v=(SELECT sum(v) FILTER(WHERE v>1) FROM c WHERE c.k<b.k) ORDER BY 2,1",
                "SELECT a.k,b.k FROM a,b WHERE b.k>=?1 AND a.v=(SELECT v FROM c WHERE c.k=b.k ORDER BY v DESC LIMIT 1) ORDER BY 2,1",
                "SELECT a.k,b.k FROM a,b WHERE b.k>=?1 AND a.v=(SELECT (SELECT max(c.v) FROM c WHERE c.k=b.k)) ORDER BY 2,1"
            ];
            foreach (string sql in queries)
            {
                using var statement = db.Prepare(sql).Statement!;
                foreach (long? binding in new long?[] { 1, 3, null, 9, 1 }) Check(binding);
                Both("SAVEPOINT edit;UPDATE c SET v=v+2 WHERE k=1;INSERT INTO c VALUES(2,7)"); Check(1);
                Both("ROLLBACK TO edit;RELEASE edit"); Check(1);
                void Check(long? binding)
                {
                    Assert.That(binding is { } value ? statement.Bind(1, value) : statement.BindNull(1), Is.EqualTo(ResultCode.Ok));
                    using var command = native.CreateCommand(); command.CommandText = sql;
                    command.Parameters.AddWithValue("?1", binding is { } number ? number : DBNull.Value);
                    using var reader = command.ExecuteReader(); var expected = new List<Cell[]>();
                    while (reader.Read()) expected.Add(Enumerable.Range(0, reader.FieldCount).Select(i => Cell.From(reader.GetValue(i))).ToArray());
                    Compare.Rows(expected.ToArray(), Read(statement), "ordered", sql);
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
        });
    }

    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19OrJoinWorkTests.cs", StringComparison.Ordinal)).Clone();
    });
    private static readonly Lazy<JsonElement[]> Original = new(() =>
    {
        var lines = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/where8.test")).Split('\n');
        return M19TclAdapterTests.Run(string.Join('\n', lines.Take(Source.Value.GetProperty("prefixEndLine").GetInt32())) +
            "\nfinish_test\n", "native", sourceFileName: "where8.test");
    });

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalOrJoinsRetainRowsAndBoundedIndexedWork(JsonElement item, Durability mode)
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
            for (int i = 0; i < item.GetProperty("endCall").GetInt32(); i++)
            {
                string setup = Source.Value.GetProperty("sqlCalls")[i].GetString()!
                    .Replace("synchronous=NORMAL", "synchronous=" + mode, StringComparison.Ordinal);
                var expected = M19DeleteLegacyTests.All(native, setup);
                Compare.Rows(Rows(Source.Value.GetProperty("nativeRows")[i]), expected, "ordered");
                Compare.Rows(expected, M19DeleteLegacyTests.All(db, setup), "multiset");
            }
            string sql = item.GetProperty("sql").GetString()!, id = item.GetProperty("id").GetString()!;
            using var statement = db.Prepare(sql).Statement!;
            Check(originalRows: true); Check(originalRows: true);
            Both("SAVEPOINT edit;UPDATE t1 SET b='sixteen',c='changed' WHERE a=2");
            Check(originalRows: false);
            Both("ROLLBACK TO edit;RELEASE edit"); Check(originalRows: true);
            // Unmatched rows expose accidental inner-table scans. Unbounded
            // original scan predicates keep their linear-work allowance.
            bool single = id.StartsWith("where8-1.", StringComparison.Ordinal);
            Both("SAVEPOINT growth;WITH RECURSIVE n(x) AS(VALUES(1001) UNION ALL SELECT x+1 FROM n WHERE x<5096) " +
                "INSERT INTO t1 SELECT " + (single ? "-x" : "x") + ",'zz'||x,NULL FROM n");
            Check(originalRows: false, growth: true);
            Both("ROLLBACK TO growth;RELEASE growth"); Check(originalRows: true);
            foreach (string state in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, state), M19DeleteLegacyTests.All(db, state), "ordered");

            void Check(bool originalRows, bool growth = false)
            {
                var expected = Query(native, sql);
                if (originalRows) Compare.Rows(Rows(item.GetProperty("expectedRows")), expected, "ordered");
                long work = 0;
                db.SetProgressHandler(1, () => { work++; return false; });
                Cell[][] actual;
                try { actual = Read(statement); }
                finally { db.SetProgressHandler(0, null); }
                bool ties = item.GetProperty("tiedFirstColumn").GetBoolean();
                bool ordered = sql.Contains("ORDER BY", StringComparison.OrdinalIgnoreCase);
                Compare.Rows(expected, actual, ordered && !ties ? "ordered" : "multiset");
                if (ties) Compare.Rows(expected.Select(r => new[] { r[0] }).ToArray(),
                    actual.Select(r => new[] { r[0] }).ToArray(), "ordered", "Original ORDER BY key sequence");
                long scans = item.GetProperty("scan").GetInt64();
                // The correlated aggregate scans t2 once; growing t1 must
                // leave that cost unchanged. Its inner range remains indexed.
                if (growth && scans != 0 && id != "where8-3.15") scans += 4096;
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(scans));
                Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.EqualTo(item.GetProperty("sorts").GetInt64()));
                Assert.That(work, Is.LessThan(512 + (growth && scans > 10 ? scans * 8 : 0)));
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    private static Cell[][] Rows(JsonElement value) => JsonSerializer.Deserialize<Cell[][]>(value.GetRawText())!
        .Select(row => row.Select(cell => cell.Type == "text-utf8" ? Cell.From(Encoding.UTF8.GetString(Convert.FromHexString(cell.Value!))) : cell).ToArray()).ToArray();
}
