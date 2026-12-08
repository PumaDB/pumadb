extern alias Native;

using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19MixedSqlTests
{
    private static IEnumerable<TestCaseData> Cases(string source)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("path").GetString() == source && f.GetProperty("owner").GetString()!.EndsWith("/M19MixedSqlTests.cs"));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    private static IEnumerable<TestCaseData> ClosureCases() => Cases("test/closure01.test");
    private static IEnumerable<TestCaseData> IntarrayCases() => Cases("test/intarray.test");
    private static IEnumerable<TestCaseData> DbpageCases() => Cases("test/dbpage.test");

    [TestCaseSource(nameof(ClosureCases))]
    public void OrdinaryRecursiveSqlRetainsTheCompleteOriginalTree(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            string setup = item.GetProperty("setupSql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            string sql = item.GetProperty("sql").GetString()!;
            if (item.GetProperty("id").GetString() == "closure01-7.1")
            {
                Execute(native, sql); db.Execute(sql);
                Compare.Rows([[Cell.From(1L), Cell.From(2L)]], Query(native, "SELECT * FROM t"), "ordered");
                Compare.Rows(Query(native, "SELECT * FROM t"), db.Query("SELECT * FROM t").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            else
            {
                Assert.That(Query(native, "SELECT count(*) FROM t1")[0][0].ToValue(), Is.EqualTo(4096L));
                Assert.That(db.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.EqualTo(4096L));
                var expected = item.GetProperty("expectedRows").EnumerateArray()
                    .Select(r => r.EnumerateArray().Select(v => Cell.From(v.GetInt64())).ToArray()).ToArray();
                Compare.Rows(expected, Query(native, sql), "ordered");
                using var statement = db.Prepare(sql).Statement!;
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Compare.Rows(expected, Read(statement), "ordered");
                    Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                }
            }
            Compare.Rows(Query(native, "PRAGMA integrity_check"), db.Query("PRAGMA integrity_check").Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        });
    }

    [TestCaseSource(nameof(IntarrayCases))]
    public void IndependentIntarrayPrefixRetainsEveryInsertAndCopiedRow(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Both("CREATE TABLE t1(a INTEGER PRIMARY KEY, b)");
            using var original = native.CreateCommand();
            original.CommandText = "INSERT INTO t1(a,b) VALUES($i,$b)";
            var i = original.Parameters.AddWithValue("$i", 0L);
            var b = original.Parameters.AddWithValue("$b", "");
            using var insert = db.Prepare(original.CommandText).Statement!;
            // Preserve all 999 original autocommit inserts and their bound
            // storage classes; no transaction batching or sampled population.
            for (long value = 1; value <= 999; value++)
            {
                string text = "x" + value.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
                i.Value = value; b.Value = text; original.ExecuteNonQuery();
                insert.Bind(1, value); insert.BindText(2, text);
                Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
                Assert.That(insert.Reset(), Is.EqualTo(ResultCode.Ok));
            }
            Both("CREATE TABLE t2(x INTEGER PRIMARY KEY, y);INSERT INTO t2 SELECT * FROM t1");
            string sql = item.GetProperty("sql").GetString()!;
            var expected = item.GetProperty("expectedRows").EnumerateArray()
                .Select(r => r.EnumerateArray().Select(v => Cell.From(v.GetString())).ToArray()).ToArray();
            Compare.Rows(expected, Query(native, sql), "ordered");
            Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            foreach (string check in new[] { "SELECT * FROM t1 ORDER BY a", "SELECT * FROM t2 ORDER BY x", "SELECT changes(),total_changes(),last_insert_rowid()", "PRAGMA integrity_check" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
        });
    }

    [TestCaseSource(nameof(DbpageCases))]
    public void IndependentDbpagePrefixRetainsWalPopulationAndIntegrity(JsonElement item, Durability mode)
    {
        WithDatabases(mode, (db, native) =>
        {
            Assert.That(SQLitePCL.raw.sqlite3_db_config(native.Handle!, 1010, 0, out _), Is.Zero);
            db.Defensive = false;
            string setup = item.GetProperty("setupSql").GetString()!;
            Execute(native, setup); db.Execute(setup);
            string sql = item.GetProperty("sql").GetString()!;
            Cell[][] expected = [[Cell.From("ok")]];
            Compare.Rows(expected, Query(native, sql), "ordered");
            Compare.Rows(expected, db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            foreach (string check in new[] { "SELECT * FROM t1 ORDER BY a", "SELECT count(*) FROM t1", "PRAGMA page_size", "PRAGMA journal_mode", "SELECT changes(),total_changes(),last_insert_rowid()" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            Assert.That(db.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.EqualTo(100L));
        });
    }
}
