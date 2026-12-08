using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19DistinctRepresentativeTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19DistinctRepresentativeTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalDistinctRowsRetainMembersAndOrderedCollationGroups(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        int occurrence = item.GetProperty("occurrence").GetInt32();
        var assertions = M19DistinctPlanTests.Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(86));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        var original = assertions.Where(e => e.GetProperty("id").GetString() == id).ElementAt(occurrence - 1);
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));

        WithDatabases(mode, (db, native) =>
        {
            Both(item.GetProperty("setupSql").GetString()!);
            string sql = item.GetProperty("sql").GetString()!;
            bool nocase = item.GetProperty("nocase").GetBoolean();
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            Check(); Check();
            Both("SAVEPOINT populated");
            Both(nocase ? "INSERT INTO t1 VALUES('C','A'),('c','a'),('c','a')"
                : "INSERT INTO t1 VALUES('q','r','s'),('q','r','s')");
            Check();
            Both("ROLLBACK TO populated;RELEASE populated"); Check();
            foreach (string check in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, check), M19DeleteLegacyTests.All(db, check), "ordered");

            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check()
            {
                Cell[][] expected = Query(native, sql), actual = Read(statement);
                if (!nocase)
                    Compare.Rows(expected, actual, "multiset");
                else
                {
                    // A collation-equivalent DISTINCT row may come from either
                    // physical input order, but must be an actual input member.
                    Cell[][] members = Query(native, "SELECT a,b FROM t1");
                    foreach (var row in expected.Concat(actual))
                        Assert.That(members.Any(member => member.Select(c => c.ToValue()).SequenceEqual(row.Select(c => c.ToValue()))),
                            Is.True, "DISTINCT must not fabricate a representative or change a storage class");
                    Compare.Rows(Fold(expected), Fold(actual), "ordered");
                    Assert.That(Fold(actual).Select(row => string.Join("\0", row.Select(c => c.ToValue()))).Distinct().Count(),
                        Is.EqualTo(actual.Length), "Exactly one result per original NOCASE group");
                }
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    private static Cell[][] Fold(Cell[][] rows) => rows.Select(row => row.Select(cell =>
    {
        Assert.That(cell.ToValue(), Is.TypeOf<string>());
        string value = (string)cell.ToValue()!;
        Assert.That(value.All(c => c < 128), Is.True, "This source-specific comparison covers only its original ASCII fixture");
        return Cell.From(value.ToLowerInvariant());
    }).ToArray()).ToArray();
}
