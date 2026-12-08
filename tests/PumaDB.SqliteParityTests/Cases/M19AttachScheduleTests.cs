using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19AttachScheduleTests
{
    private static readonly Lazy<JsonElement> Source = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19AttachScheduleTests.cs", StringComparison.Ordinal)).Clone();
    });

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var item in Source.Value.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalAttachedScheduleRetainsWalVisibilityAndRollback(JsonElement item, Durability mode)
    {
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/attach2.test"));
        Assert.That(Hash(original), Is.EqualTo(Source.Value.GetProperty("sourceSha256").GetString()));
        string prefix = string.Join('\n', original.Split('\n').Take(Source.Value.GetProperty("prefixEndLine").GetInt32()));
        var unchanged = Run(prefix + "\nfinish_test\n", "native", sourceFileName: "attach2.test");
        var assertion = unchanged.Single(e => e.GetProperty("kind").GetString() == "assertion-end" &&
            e.GetProperty("id").GetString() == item.GetProperty("id").GetString());
        using var detail = JsonDocument.Parse(assertion.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Hash(detail.RootElement.GetProperty("command").GetString()!), Is.EqualTo(item.GetProperty("commandSha256").GetString()));

        // Set every reopened connection to the same WAL policy. The original
        // DELETE-mode oracle above is independent of these reviewed changes.
        string modern = prefix.Replace("source $testdir/tester.tcl", "source $testdir/tester.tcl\n" +
            "set ::SETUP_SQL {PRAGMA journal_mode=WAL;PRAGMA synchronous=" + mode.ToString().ToUpperInvariant() + ";}\n" +
            "rename sqlite3 m19_attach_open\nproc sqlite3 {name args} {\n" +
            "  uplevel 1 [linsert $args 0 m19_attach_open $name]\n" +
            "  $name eval $::SETUP_SQL\n}\ndb eval $::SETUP_SQL", StringComparison.Ordinal)
            .Replace("sqlite3_prepare $DB", "sqlite3_prepare_v2 $DB", StringComparison.Ordinal);
        foreach (var record in Source.Value.GetProperty("cases").EnumerateArray())
        {
            if (record.GetProperty("kind").GetString() != "wal") continue;
            var span = record.GetProperty("span");
            string body = string.Join('\n', original.Split('\n')[(span.GetProperty("startLine").GetInt32() - 1)..span.GetProperty("endLine").GetInt32()]);
            string old = "} {" + record.GetProperty("originalExpected").GetString() + "}";
            Assert.That(body, Does.EndWith(old));
            modern = modern.Replace(body, body[..^old.Length] + "} {" + record.GetProperty("walExpected").GetString() + "}", StringComparison.Ordinal);
        }
        modern = Regex.Replace(modern, @"^lock_status (\S+) (db2?) .*?$", match =>
        {
            string stage = match.Groups[1].Value, db = match.Groups[2].Value;
            bool reader = db == "db";
            bool transaction = reader ? !stage.StartsWith("4.1.", StringComparison.Ordinal) &&
                !stage.StartsWith("4.11.", StringComparison.Ordinal) && !stage.StartsWith("4.12.", StringComparison.Ordinal) :
                Regex.IsMatch(stage, @"^4\.[5-9]\.");
            return $"do_test m19-state-{stage} {{sqlite3_get_autocommit {db}}} {(transaction ? 0 : 1)}";
        }, RegexOptions.Multiline);
        modern = modern.Replace("do_test attach2-4.5 {", "do_execsql_test m19-old-main {SELECT * FROM t1} {}\ndo_test attach2-4.5 {", StringComparison.Ordinal)
            .Replace("do_test attach2-4.11 {", "do_execsql_test m19-old-attached {SELECT * FROM t1;SELECT * FROM file2.t1} {}\ndo_test attach2-4.11 {", StringComparison.Ordinal)
            .Replace("do_test attach2-4.14 {", "do_execsql_test m19-fresh-main {SELECT * FROM t1} {1 2 1 2}\ndo_test attach2-4.14 {", StringComparison.Ordinal);
        // A master-journal filename list has no WAL equivalent. Observe the
        // retained multi-database DDL and rollback through SQL and reopen.
        modern = modern.Replace("  lsort [glob test.db*]\n} {test.db test.db2}",
            "  list [db one {SELECT count(*) FROM main.sqlite_schema WHERE name='tbl'}] " +
            "[db one {SELECT count(*) FROM aux.sqlite_schema WHERE name='tbl'}]\n} {1 1}", StringComparison.Ordinal);
        modern += "\ndo_execsql_test m19-integrity {PRAGMA main.integrity_check;PRAGMA aux.integrity_check} {ok ok}\n" +
            "db close\nsqlite3 db test.db\ndb eval {ATTACH 'test.db2' AS aux}\n" +
            "do_execsql_test m19-reopen {SELECT count(*) FROM main.tbl;SELECT count(*) FROM aux.tbl} {0 0}\nfinish_test\n";
        var native = Run(modern, "native", sourceFileName: "attach2.test");
        var managed = Run(modern, "puma", sourceFileName: "attach2.test");
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(CanonicalObservation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(CanonicalObservation)));
    }

    private static string CanonicalObservation(JsonElement e)
    {
        if (e.GetProperty("kind").GetString() != "typed-row") return Observation(e);
        var detail = JsonNode.Parse(e.GetProperty("detail").GetString()!)!;
        if (!detail["columns"]!.AsArray().Select(c => c!.GetValue<string>()).SequenceEqual(["seq", "name", "file"]))
            return Observation(e);
        var file = detail["row"]![2]!;
        Assert.That(file["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
        // PRAGMA database_list uses native separators on Windows. Normalize
        // both paths before checking ownership and replacing only the run ID.
        string path = Encoding.UTF8.GetString(Convert.FromHexString(file["Value"]!.GetValue<string>()))
            .Replace(Path.DirectorySeparatorChar, '/');
        string root = Path.Combine(Oracle.Root, "artifacts/m19-implementation/adapter-controls")
            .Replace(Path.DirectorySeparatorChar, '/') + "/";
        Assert.That(path, Does.StartWith(root));
        string relative = path[root.Length..];
        Assert.That(Regex.IsMatch(relative, @"^[0-9a-f]{32}/testdir/(?:test|test2)\.db$"), Is.True);
        file["Value"] = Convert.ToHexString(Encoding.UTF8.GetBytes("${FIXTURE}/" + relative[33..]));
        var copy = JsonNode.Parse(e.GetRawText())!;
        copy["detail"] = detail.ToJsonString();
        return Observation(JsonSerializer.SerializeToElement(copy));
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
