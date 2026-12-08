extern alias Native;

using System.Text.Json;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19IndexGroupOrderTests
{
    [TestCase(Durability.Normal, TestName = "M19Equivalent[indexexpr1-2200:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[indexexpr1-2200:Full]")]
    public void GroupedExpressionIndexInputsPreserveRowsWithoutPromisingAnOuterOrder(Durability mode)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        string original = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19IndexGroupOrderTests.cs", StringComparison.Ordinal))
            .GetProperty("cases")[0].GetProperty("sql").GetString()!;
        int at = original.IndexOf("SELECT u.tag", StringComparison.Ordinal);
        Assert.That(at, Is.GreaterThan(0));
        string setup = original[..at], query = original[at..].Trim().TrimEnd(';');
        WithDatabases(mode, (db, native) =>
        {
            Both(setup);
            Cell[][] golden = [[Cell.From(7L), Cell.From(100L)], [Cell.From(8L), Cell.From(101L)]];
            Compare.Rows(golden, Query(native, query), "ordered", "Unchanged original native golden");
            Compare.Rows(golden, Managed(query), "multiset");
            Check();
            Both("SAVEPOINT s;INSERT INTO t1 VALUES(2,NULL),(3,7);INSERT INTO t2 VALUES(0,2,102),(0,3,103),(1,3,999)");
            Check();
            Both("DROP INDEX t1x"); Check();
            Both("CREATE INDEX t1x ON t1(-tag)"); Check();
            Both("ROLLBACK TO s;RELEASE s"); Check();
            Compare.Rows(golden, Managed(query + " ORDER BY u.tag,v.max_value"), "ordered");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            Cell[][] Managed(string sql) => db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray();
            void Check()
            {
                Compare.Rows(Query(native, query), Managed(query), "multiset");
                // An explicit outer order is honored regardless of the
                // physical order used by either grouped input.
                string ordered = query + " ORDER BY u.tag,v.max_value";
                Compare.Rows(Query(native, ordered), Managed(ordered), "ordered");
                foreach (string sql in new[] { "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                    Compare.Rows(Query(native, sql), Managed(sql), "ordered");
            }
        });
    }
}
