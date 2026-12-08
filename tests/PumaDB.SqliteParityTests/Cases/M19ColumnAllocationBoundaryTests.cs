using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Storage")]
internal sealed class M19ColumnAllocationBoundaryTests
{
    private static string Original()
    {
        const string path = "test/malloc4.test";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        return original;
    }

    [TestCase(false), TestCase(true), Category("SqliteSlow")]
    public void NativeColumnAllocationScheduleRetainsEveryPositionAndAccessor(bool disableLookaside)
    {
        string source = Original();
        // The unchanged original can terminate at position zero when every
        // conversion fits in lookaside. Keep that control, then independently
        // exercise the allocator-backed path without changing any assertion.
        if (disableLookaside)
            source = source.Replace("source $testdir/malloc_common.tcl\n",
                "source $testdir/malloc_common.tcl\nif {[sqlite3_db_config_lookaside db 0 0 0]!=0} {error {Lookaside configuration failed}}\n",
                StringComparison.Ordinal);
        var cases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(source, "native",
            sourceFileName: "malloc4.test", nativeProfile: "sqlite-default", retainSqlTrace: false));
        string[] stages = ["1", "2.1", "2.2", "2.3", "2.4", "3", "4.1", "4.2", "4.3", "4.4.1", "4.5", "4.6", "5", "6"];
        Assert.That(cases.Count, Is.GreaterThanOrEqualTo(stages.Length));
        if (disableLookaside)
            Assert.That(cases.Count, Is.GreaterThan(stages.Length), "The separate allocator-backed control must reach faults");
        Assert.That(cases.Count % stages.Length, Is.Zero);
        var expected = Enumerable.Range(0, cases.Count / stages.Length)
            .SelectMany(n => stages.Select(stage => ($"malloc4-1.{n}.{stage}", 1)));
        Assert.That(cases.Keys, Is.EquivalentTo(expected));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OwnedColumnMetadataAndTextSurviveAlternatingPublicConversions(Durability mode)
    {
        _ = Original();
        const string name = "the_first_reasonably_long_column_name";
        const string text = "An extra long string. Far too long to be stored in NBFS bytes.";
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        db.Execute($"CREATE TABLE tbl({name} that_also_has_quite_a_lengthy_type);INSERT INTO tbl VALUES('{text}')");
        var prepared = db.Prepare("SELECT * FROM tbl");
        Assert.That(prepared.Code, Is.EqualTo(ResultCode.Ok));
        using var statement = prepared.Statement!;
        string metadata = statement.GetColumnName(0);
        Assert.That(metadata, Is.EqualTo(name));
        Assert.That(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(metadata)), Is.EqualTo(name));
        Assert.That(statement.GetColumnName(0), Is.EqualTo(metadata));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        byte[] utf8 = statement.GetTextUtf8(0).ToArray();
        string utf16 = statement.GetText(0);
        Assert.That(Encoding.UTF8.GetString(utf8), Is.EqualTo(text));
        Assert.That(utf16, Is.EqualTo(text));
        Assert.That(statement.GetTextUtf8(0).ToArray(), Is.EqualTo(utf8));
        Assert.That(statement.GetText(0), Is.EqualTo(text));
        Assert.That(unchecked((int)statement.GetInt64(0)), Is.Zero);
        Assert.That(statement.GetText(0), Is.EqualTo(text));
        Assert.That(statement.GetInt64(0), Is.Zero);
        Assert.That(statement.GetText(0), Is.EqualTo(text));
        Assert.That(statement.GetDouble(0), Is.Zero);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        Assert.That(statement.FinalizeStatement(), Is.EqualTo(ResultCode.Ok));
        Assert.That((metadata, utf16), Is.EqualTo((name, text)));
        // This owns the complete successful API sequence. Native C allocation
        // failure and NULL-pointer lifetime are not managed fault positions:
        // column names and strings are owned CLR values, with no malloc hook.
    }
}
