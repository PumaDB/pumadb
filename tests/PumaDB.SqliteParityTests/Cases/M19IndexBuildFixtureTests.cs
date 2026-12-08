using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteStress"), Category("M19")]
internal sealed class M19IndexBuildFixtureTests
{
    // Preserve all 100,000 individual Tcl/worker calls on slower hosts. This
    // bounds the full stress source without changing its SQL or input size.
    private const int SourceTimeoutSeconds = 600;

    private static readonly Lazy<JsonElement[]> Original = new(() =>
        Run(Source(), "native", sourceFileName: "index5.test", timeoutSeconds: SourceTimeoutSeconds)
            .Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray());

    private static string Source() => File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/index5.test"));

    [TestCase("Normal", TestName = "M19Equivalent[index5-1.2:Normal]")]
    [TestCase("Full", TestName = "M19Equivalent[index5-1.2:Full]")]
    public void OriginalHundredThousandRowIndexRebuildRetainsReopenAndCompleteData(string mode)
    {
        Assert.That(Original.Value, Has.Length.EqualTo(3));
        Assert.That(Original.Value.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var review = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19IndexBuildFixtureTests.cs", StringComparison.Ordinal));
        var item = review.GetProperty("cases")[0];
        using var detail = JsonDocument.Parse(Original.Value.Single(e => e.GetProperty("id").GetString() == "index5-1.2")
            .GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));

        string source = Source();
        int vfs = source.IndexOf("testvfs tvfs", StringComparison.Ordinal);
        int reopen = source.IndexOf("do_test 1.2", StringComparison.Ordinal);
        int physical = source.IndexOf("do_test 1.3", StringComparison.Ordinal);
        Assert.That(vfs, Is.GreaterThan(0));
        Assert.That(reopen, Is.GreaterThan(vfs));
        Assert.That(physical, Is.GreaterThan(reopen));
        // Preserve all 100,000 original inserts and both index builds. Only
        // the private VFS write-order probe is routed to the storage milestone.
        string script = source[..vfs] + source[reopen..physical];
        script = script.Replace("source $testdir/tester.tcl", "source $testdir/tester.tcl\ndb eval {PRAGMA synchronous=" + mode + "}", StringComparison.Ordinal)
            .Replace("sqlite3 db test.db -vfs tvfs", "sqlite3 db test.db\n  db eval {PRAGMA synchronous=" + mode + "}", StringComparison.Ordinal);
        script += """
            do_execsql_test complete_table {SELECT count(*),min(length(x)),max(length(x)) FROM t1 NOT INDEXED} {100000 100 100}
            do_execsql_test complete_index {SELECT count(*),min(length(x)),max(length(x)) FROM t1 INDEXED BY i1} {100000 100 100}
            do_execsql_test integrity {PRAGMA integrity_check} ok
            do_execsql_test rollback {
              SAVEPOINT s;DELETE FROM t1 WHERE rowid<=37;ROLLBACK TO s;RELEASE s;
              SELECT count(*) FROM t1 INDEXED BY i1;
              PRAGMA integrity_check;
            } {100000 ok}
            finish_test
            """;
        byte[] native = CheckAndHash(Run(script, "native", sourceFileName: "index5.test", timeoutSeconds: SourceTimeoutSeconds));
        byte[] managed = CheckAndHash(Run(script, "puma", sourceFileName: "index5.test", timeoutSeconds: SourceTimeoutSeconds));
        Assert.That(managed, Is.EqualTo(native), "Every original SQL call, typed result and connection counter must match");
    }

    private static byte[] CheckAndHash(JsonElement[] events)
    {
        var assertions = events.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(6));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var e in events)
        {
            if (e.GetProperty("kind").GetString() == "adaptation") continue;
            hash.AppendData(Encoding.UTF8.GetBytes(Observation(e)));
            hash.AppendData([0]);
        }
        return hash.GetHashAndReset();
    }
}
