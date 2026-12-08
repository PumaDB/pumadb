using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19Misc1LegacyTests
{
    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19Misc1LegacyTests.cs", StringComparison.Ordinal)).Clone();
    });
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalNamingAndCwdTransactionsKeepModernWalRowsAndVisibility(JsonElement item, Durability mode)
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/misc1.test"));
        Assert.That(Hash(original), Is.EqualTo(Source.Value.GetProperty("sourceSha256").GetString()));
        string prefix = string.Join('\n', original.Split('\n').Take(Source.Value.GetProperty("prefixEndLine").GetInt32()));
        var unchanged = Run(prefix + "\nfinish_test\n", "native", sourceFileName: "misc1.test");
        var assertion = unchanged.Single(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        using var detail = JsonDocument.Parse(assertion.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Hash(detail.RootElement.GetProperty("command").GetString()!), Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        const string journalGolden = "file exists ../test.db-journal\n  } {1}";
        Assert.That(prefix, Does.Contain(journalGolden));
        // Preserve the original DELETE-mode oracle above. This second complete
        // prefix uses WAL on both APIs and replaces only the excluded naming
        // control and rollback-journal observation, with real visibility checks.
        string modern = prefix.Replace("PRAGMA full_column_names=on;", "", StringComparison.Ordinal)
            .Replace(journalGolden, "file exists ../test.db-journal\n  } {0}", StringComparison.Ordinal)
            .Replace("source $testdir/tester.tcl", "source $testdir/tester.tcl\ndb eval {PRAGMA journal_mode=WAL;PRAGMA synchronous=" +
                mode.ToString().ToUpperInvariant() + "}", StringComparison.Ordinal)
            .Replace("  do_test misc1-14.1 {", "  sqlite3 observer [file normalize test.db]\n  do_test misc1-14.1 {", StringComparison.Ordinal)
            .Replace("  do_test misc1-14.3 {", "  do_test m19-uncommitted {observer eval {SELECT a FROM t1 ORDER BY a}} {a b c}\n  do_test misc1-14.3 {", StringComparison.Ordinal);
        string observations = "\ndo_execsql_test m19-writer {SELECT a FROM t1 ORDER BY a} {ay by cy}\n" +
            "do_test m19-observer {observer eval {SELECT a FROM t1 ORDER BY a}} {ay by cy}\nobserver close\n" +
            "do_execsql_test m19-counters {SELECT changes(),total_changes(),last_insert_rowid()} {" +
            string.Join(' ', Source.Value.GetProperty("prefixCounters").EnumerateArray().Select(v => v.ToString())) + "}\n" +
            "do_test m19-autocommit {sqlite3_get_autocommit db} 1\n" +
            "do_execsql_test m19-integrity {PRAGMA integrity_check} ok\n";
        modern = modern.Replace("# A failed create table should not leave the table in the internal", observations +
            "# A failed create table should not leave the table in the internal", StringComparison.Ordinal);
        // These two pure native test-control registration assertions have no
        // SQL or data effects. Their unchanged goldens execute above; neither
        // a synthetic callback nor a synthetic managed fault count is used.
        modern = Regex.Replace(modern, @"^do_test misc1-19\.1[12] \{.*?^\} \{0\}\n", "",
            RegexOptions.Multiline | RegexOptions.Singleline) + "\nfinish_test\n";
        var native = Run(modern, "native", sourceFileName: "misc1.test");
        var managed = Run(modern, "puma", sourceFileName: "misc1.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
