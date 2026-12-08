using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Storage")]
internal sealed class M19ExpertStorageTests
{
    [TestCase("Normal"), TestCase("Full")]
    public void ExpertMissingCollationRetainsExactCatalogTenRowsAndReopen(string mode)
    {
        const string path = "ext/expert/expert1.test";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", path));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == path).GetProperty("sourceSha256").GetString()));
        int start = original.IndexOf("set ci {CREATE INDEX i1", StringComparison.Ordinal);
        int end = original.IndexOf("do_test 8.1", start, StringComparison.Ordinal);
        string fixture = "set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset testprefix expert1\n" +
            original[start..end] + """

            do_execsql_test storage-catalog {
              SELECT sql FROM sqlite_schema WHERE name='i1'
            } {{CREATE INDEX i1 ON t1(a COLLATE "binary,sqlite_expert_rem(999,0)");}}
            do_catchsql_test storage-missing-collation {
              SELECT a,b FROM t1 INDEXED BY i1 WHERE a COLLATE "binary,sqlite_expert_rem(999,0)"='v1'
            } {1 {no such collation sequence: binary,sqlite_expert_rem(999,0)}}
            do_execsql_test storage-table-scan {
              SELECT a,b FROM t1 NOT INDEXED ORDER BY rowid
            } {v0 d0 v1 d1 v2 d2 v3 d3 v4 d4 v5 d5 v6 d6 v7 d7 v8 d8 v9 d9}
            proc exact_collation {left right} {string compare $left $right}
            db collate {binary,sqlite_expert_rem(999,0)} exact_collation
            do_execsql_test storage-registered {
              SELECT a,b FROM t1 INDEXED BY i1 WHERE a COLLATE "binary,sqlite_expert_rem(999,0)"='v1';
              PRAGMA integrity_check;
            } {v1 d1 ok}
            db close
            finish_test
            """;
        var native = M19TclAdapterTests.Run(fixture, "native", sourceFileName: "expert1.test", durability: mode);
        var managed = M19TclAdapterTests.Run(fixture, "puma", sourceFileName: "expert1.test", durability: mode);
        var expected = M19OriginalSchedule.Assertions(native);
        var actual = M19OriginalSchedule.Assertions(managed);
        Assert.That(expected.Count, Is.EqualTo(5));
        Assert.That(actual.Keys, Is.EqualTo(expected.Keys));
        M19OriginalSchedule.CompareTrace(native, managed, path, mode);
    }
}
