extern alias Native;

using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19RendererSqlTests
{
    [TestCase(1, 150), TestCase(2, 3), TestCase(3, 9), TestCase(4, 60), TestCase(5, 4), TestCase(6, 6)]
    public void EveryOriginalFormatterSqlInputExecutesThroughThePublicApi(int number, int count)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/qrf-sql-inputs.json")));
        var source = manifest.RootElement.GetProperty("files")[number - 1];
        string path = source.GetProperty("path").GetString()!;
        Assert.That(M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path))),
            Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        var commands = source.GetProperty("commands").EnumerateArray().ToArray();
        Assert.That(commands.Length, Is.EqualTo(count));
        if (number == 4) Assert.That(commands.Count(c => c.GetProperty("sql").GetString()!.StartsWith("SELECT")), Is.EqualTo(59));
        if (number == 6) Assert.That(commands[0].GetProperty("sql").GetString(), Does.Contain("𐌲𐌿𐍄𐌹𐍃𐌺x"));
        // Renderer padding, terminal widths and option validation are outside
        // the library. These controls give them no upstream assertion credit;
        // every original SQL payload, repeated query and full rowset is checked.
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            foreach (var command in commands)
            {
                string sql = command.GetProperty("sql").GetString()!;
                string context = path + "/" + command.GetProperty("id").GetString() + ": " + sql;
                if (!Regex.IsMatch(sql, @"^\s*(SELECT|WITH|EXPLAIN)\b", RegexOptions.IgnoreCase) && !sql.Contains("RETURNING", StringComparison.Ordinal))
                {
                    Execute(native, sql);
                    db.Execute(sql);
                    continue;
                }
                if (sql.Contains("VALUES(NULL) RETURNING", StringComparison.Ordinal))
                {
                    var error = Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() => Query(native, sql))!;
                    Assert.That(db.TryExecute(sql), Is.EqualTo((ResultCode)error.SqliteExtendedErrorCode));
                    Assert.That(db.LastError?.Message, Is.EqualTo("NOT NULL constraint failed: t1.a"));
                    continue;
                }
                var expected = Query(native, sql);
                var actual = db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray();
                if (sql.TrimStart().StartsWith("EXPLAIN", StringComparison.Ordinal))
                {
                    // Instruction layouts and tree IDs belong to each VM.
                    Assert.That(expected, Is.Not.Empty);
                    Assert.That(actual, Is.Not.Empty);
                    Assert.That(expected[0].Length, Is.EqualTo(actual[0].Length));
                    if (sql.Contains("QUERY PLAN", StringComparison.Ordinal))
                    {
                        Assert.That(expected[0][3].ToValue(), Is.EqualTo("SCAN t1"));
                        Assert.That(actual[0][3].ToValue(), Is.EqualTo("SCAN t1"));
                    }
                    else
                    {
                        Assert.That(expected.Select(r => r[1].ToValue()), Does.Contain("ResultRow"));
                        Assert.That(actual.Select(r => r[1].ToValue()), Does.Contain("ResultRow"));
                    }
                }
                else if (sql == "SELECT randomblob(1234)")
                {
                    Assert.That(expected, Has.Length.EqualTo(1));
                    Assert.That(actual, Has.Length.EqualTo(1));
                    Assert.That(expected[0][0].ToValue(), Is.TypeOf<byte[]>().And.Length.EqualTo(1234));
                    Assert.That(actual[0][0].ToValue(), Is.TypeOf<byte[]>().And.Length.EqualTo(1234));
                }
                else Compare.Rows(expected, actual, "ordered", context);
            }
        });
    }
}
