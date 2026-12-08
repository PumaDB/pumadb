using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19Misc8LegacyTests
{
    [TestCase(Durability.Normal, TestName = "M19Equivalent[misc8-1.8:Normal]")]
    [TestCase(Durability.Full, TestName = "M19Equivalent[misc8-1.8:Full]")]
    public void EmptyEvalRetainsOriginalRollbackScheduleWithoutLegacyCallbackPragma(Durability mode)
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("path").GetString() == "test/misc8.test");
        var item = source.GetProperty("cases")[0];
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/misc8.test"));
        Assert.That(Hash(original), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        string prefix = string.Join('\n', original.Split('\n').Take(63)) + "\nfinish_test\n";
        var unchanged = Run(prefix, "native", sourceFileName: "misc8.test");
        var assertion = unchanged.Single(e => e.GetProperty("kind").GetString() == "assertion-end" && e.GetProperty("id").GetString() == "misc8-1.8");
        using var detail = JsonDocument.Parse(assertion.GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Hash(detail.RootElement.GetProperty("command").GetString()!), Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        // The deprecated callback pragma has no effect on eval.c's result:
        // its callback ignores argv==NULL. Retain every prior mutation and
        // rollback, then execute the same empty SELECT with the current API.
        string modern = prefix.Replace("  PRAGMA empty_result_callbacks = 1;\n", "", StringComparison.Ordinal)
            .Replace("source $testdir/tester.tcl", "source $testdir/tester.tcl\ndb eval {PRAGMA synchronous=" + mode.ToString().ToUpperInvariant() + "}", StringComparison.Ordinal);
        var native = Run(modern, "native", sourceFileName: "misc8.test");
        var managed = Run(modern, "puma", sourceFileName: "misc8.test");
        Assert.That(native.Count(e => e.GetProperty("kind").GetString() == "assertion-end"), Is.EqualTo(9));
        Assert.That(managed.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation),
            Is.EqualTo(native.Where(e => e.GetProperty("kind").GetString() != "adaptation").Select(Observation)));
    }

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
