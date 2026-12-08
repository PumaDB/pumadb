extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UnorderedDerivedJoinTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var source in ledger.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            f.GetProperty("owner").GetString() == "tests/PumaDB.SqliteParityTests/Cases/M19UnorderedDerivedJoinTests.cs"))
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.GetProperty("setupSql").GetString(), item.Clone(),
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void UnorderedDerivedJoinsPreserveEveryTypedRowAndHonorAnExplicitOuterOrder(string setup, JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            string sql = item.GetProperty("sql").GetString()!.Trim().TrimEnd(';');
            bool window = item.GetProperty("id").GetString() == "window1-73.3";
            Cell[][] golden = window
                ? new[] { 1L, 2L, 4L }.SelectMany(a => new[] { 1L, 2L, 4L }.Select(c =>
                    new[] { Cell.From(4L), Cell.From(c), Cell.From(a), Cell.From(15L) })).ToArray()
                : [[Cell.From(4L), Cell.From("iv"), Cell.From(3L), Cell.From("iii")],
                   [Cell.From(3L), Cell.From("iii"), Cell.From(2L), Cell.From("ii")],
                   [Cell.From(5L), Cell.From("v"), Cell.From(4L), Cell.From("iv")]];
            Compare.Rows(golden, Query(native, sql), "ordered", "Unchanged original native traversal golden");
            string ordered = sql + (window ? " ORDER BY b,c,a" : " ORDER BY x1.k,x1.v,x2.k,x2.v");
            using var statement = db.Prepare(sql).Statement!;
            for (int repeat = 0; repeat < 3; repeat++)
            {
                // Neither original SELECT promises an outer row order. Keep
                // duplicate multiplicity, storage types and window results.
                Compare.Rows(Query(native, sql), Read(statement), "multiset");
                Compare.Rows(Query(native, ordered), Managed(ordered), "ordered");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                if (repeat == 0) Both(window
                    ? "SAVEPOINT s;INSERT INTO t1 VALUES(4),(NULL),(2)"
                    : "SAVEPOINT s;INSERT INTO t2_a VALUES(3,'iii'),(10,NULL);INSERT INTO t2_b VALUES(9,NULL),(6,'six')");
                if (repeat == 1) Both("ROLLBACK TO s;RELEASE s");
            }
            Check("PRAGMA integrity_check");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            Cell[][] Managed(string text) => db.Query(text).Select(r => r.Select(CellValue).ToArray()).ToArray();
            void Check(string text) => Compare.Rows(Query(native, text), Managed(text), "ordered");
        });
    }
}
