using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19TransferOriginalTests
{
    private static readonly Lazy<JsonElement> Review = new(() =>
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return document.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19TransferOriginalTests.cs", StringComparison.Ordinal)).Clone();
    });
    private readonly M19OriginalSchedule _schedule = new();

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Review.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), parameter.GetProperty("durability").GetString()!)
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void CompleteOriginalTransferSchedule(JsonElement item, string mode)
        => _schedule.Verify(Review.Value, item, mode, () => CheckLinearWork(Enum.Parse<Durability>(mode)));

    private static void CheckLinearWork(Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            foreach (var fixture in Review.Value.GetProperty("transferSchemas").EnumerateArray())
            {
                long smallWork = 0;
                foreach (int rows in new[] { 128, 1024 })
                {
                    Both("CREATE TABLE dest(" + fixture.GetProperty("destination").GetString() + ");" +
                        "CREATE TABLE src(" + fixture.GetProperty("source").GetString() + ");" +
                        "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<" + rows + ") " +
                        "INSERT INTO src SELECT x,x+8192 FROM n");
                    using var statement = db.Prepare("INSERT INTO dest SELECT * FROM src").Statement!;
                    for (int repeat = 0; repeat < 2; repeat++)
                    {
                        Both("SAVEPOINT transfer");
                        Execute(native, "INSERT INTO dest SELECT * FROM src");
                        long work = 0;
                        db.SetProgressHandler(1, () => { work++; return false; });
                        try { Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message); }
                        finally { db.SetProgressHandler(0, null); }
                        Assert.That(work, Is.Positive, "Real row-transfer progress must be observed");
                        Assert.That(statement.GetStatus(StatementStatus.FullScanSteps, true), Is.LessThanOrEqualTo(rows));
                        Assert.That(statement.GetStatus(StatementStatus.Sorts, true), Is.Zero);
                        if (rows == 128) smallWork = Math.Max(smallWork, work);
                        else Assert.That(work, Is.LessThanOrEqualTo(10 * smallWork + 128),
                            fixture.GetProperty("id").GetString() + ": eight times the rows must retain linear transfer work");
                        Check("SELECT rowid,* FROM dest ORDER BY rowid");
                        Check("SELECT changes(),total_changes(),last_insert_rowid()");
                        Both("ROLLBACK TO transfer;RELEASE transfer");
                        Assert.That(db.Query("SELECT count(*) FROM dest")[0][0].Integer, Is.Zero);
                        Check("SELECT * FROM dest");
                        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    }
                    Both("DROP TABLE src;DROP TABLE dest");
                }
            }
            Check("PRAGMA integrity_check");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(M19DeleteLegacyTests.All(native, sql), M19DeleteLegacyTests.All(db, sql), "ordered");
        });
    }
}
