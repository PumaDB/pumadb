extern alias Native;

using System.Text.Json;
using NativeException = Native::Microsoft.Data.Sqlite.SqliteException;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AlterQuoteFixtureTests
{
    private static IEnumerable<TestCaseData> Originals()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19AlterQuoteFixtureTests.cs"));
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Originals))]
    public void StrictFixtureKeepsColumnReferencesAndOriginalRenameSchema(JsonElement item, Durability mode)
    {
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            Both(item.GetProperty("setupSql").GetString()!);
            string rename = item.GetProperty("renameSql").GetString()!;
            Both(rename[..(rename.IndexOf(';') + 1)]);
            Cell[][] expected = item.GetProperty("originalSchemaRows").Deserialize<Cell[][]>()!;
            string[] schemas = ["SELECT sql FROM sqlite_schema", "SELECT sql FROM sqlite_temp_schema"];
            Compare.Rows(expected, schemas.SelectMany(sql => Query(native, sql)).ToArray(), "ordered", "Original alterqf-2.1 native schema golden");
            // Both engines retain the target in trigger metadata while leaving
            // the original unqualified ON spelling in sqlite_temp_schema.
            Assert.That(expected[^1][0].ToValue(), Does.Contain(" ON x1 BEGIN"));
            Compare.Rows(expected, schemas.SelectMany(sql => db.Query(sql).Select(r => r.Select(CellValue).ToArray())).ToArray(), "ordered", "Exact original schema, including the TEMP-trigger target");

            Both("INSERT INTO x1 VALUES('A','B','C'),(1,2,3)");
            Check("SELECT one,four,three,typeof(one),typeof(four) FROM x1 ORDER BY one");
            foreach (string invalid in new[] { "INSERT INTO x1 VALUES('Z','Z','good')", "INSERT INTO x1 VALUES('Z','different','xyz')" })
            {
                var error = Assert.Throws<NativeException>(() => Execute(native, invalid))!;
                Assert.That(error.SqliteExtendedErrorCode, Is.EqualTo((int)ResultCode.ConstraintCheck));
                Assert.That(Assert.Throws<EngineException>(() => db.Execute(invalid))!.Code, Is.EqualTo(ResultCode.ConstraintCheck));
                Check("SELECT * FROM x1 ORDER BY one");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
            }
            Both("SAVEPOINT rename_fixture;UPDATE x1 SET four='updated' WHERE one='A';DELETE FROM x1 WHERE one=1");
            Check("SELECT * FROM x1 ORDER BY one");
            Check("SELECT * FROM x1 WHERE 'five'");
            Check("PRAGMA index_list(x1)");
            Check("PRAGMA integrity_check");
            Both("ROLLBACK TO rename_fixture;RELEASE rename_fixture");
            Check("SELECT * FROM x1 ORDER BY one");
            Check("PRAGMA integrity_check");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Both("CREATE TEMP TABLE x1(one,four,three);INSERT INTO temp.x1 VALUES('S','old','shadow');" +
                "INSERT INTO main.x1 VALUES('S','B','C')");
            // A catalog reload must keep the trigger attached to main.x1.
            // Its unqualified body still follows ordinary TEMP name lookup.
            Check("SELECT * FROM main.x1 ORDER BY one");
            Check("SELECT * FROM temp.x1 ORDER BY one");
            Check("SELECT changes(),total_changes(),last_insert_rowid()");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql), db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered", sql);
        });
    }
}
