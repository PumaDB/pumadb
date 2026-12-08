using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19WalCrashEncodingTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (string engine in new[] { "native", "puma" })
        foreach (string mode in new[] { "Normal", "Full" })
        foreach (string encoding in new[] { "UTF8", "UTF16LE", "UTF16BE" }) yield return new(engine, mode, encoding);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalRollbackToolWalCrashPreservesFullEncodedDatabase(string engine, string mode, string encoding)
    {
        const string source = "tool/rollback-test.c";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source));
        string sourceHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(original)));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(sourceHash, Is.EqualTo(selection.RootElement.GetProperty("files").EnumerateArray()
            .Single(row => row.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
        int first = original.IndexOf("\"BEGIN;\"", StringComparison.Ordinal);
        int last = original.IndexOf("\"COMMIT;\"", first, StringComparison.Ordinal) + "\"COMMIT;\"".Length;
        string setup = string.Concat(Regex.Matches(original[first..last], "\"(?:[^\"\\\\]|\\\\.)*\"")
            .Select(match => JsonSerializer.Deserialize<string>(match.Value)));
        Assert.That(Regex.Matches(setup, "INSERT INTO t1\\(y\\) SELECT y FROM t1").Count, Is.EqualTo(9));
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/rollback-tool", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        long before, spilled;
        using (var writer = new SqlActor(path, engine))
        {
            writer.Success($"PRAGMA synchronous={mode}; PRAGMA encoding={encoding}");
            writer.Success(setup);
            Check(writer);
            writer.Success("PRAGMA wal_checkpoint(TRUNCATE)");
            before = new FileInfo(path + "-wal").Length;
            writer.Success("PRAGMA cache_size=10;BEGIN;UPDATE t1 SET y=(y || -x)", flushCache: true);
            Assert.That(writer.Success("SELECT count(*) FROM t1 WHERE y<>('abcdefghijklmnopqrstuvwxyz'||x)")
                .Single().Single().ToValue(), Is.EqualTo(1024L));
            spilled = new FileInfo(path + "-wal").Length;
            Assert.That(spilled, Is.GreaterThan(before + 32), "Real uncommitted WAL frames must reach the filesystem");
            // Dispose terminates the acknowledged process without disposing its
            // connection. Graceful close would roll back before the crash.
        }
        using (var recovered = new SqlActor(path, engine))
        {
            recovered.Success($"PRAGMA synchronous={mode}");
            Check(recovered);
            Assert.That(recovered.Success("PRAGMA encoding").Single().Single().ToValue(),
                Is.EqualTo(encoding == "UTF8" ? "UTF-8" : encoding == "UTF16LE" ? "UTF-16le" : "UTF-16be"));
            recovered.CloseGracefully();
        }
        using (var native = new SqlActor(path, "native")) { Check(native); native.CloseGracefully(); }
        byte[] header = File.ReadAllBytes(path)[..100];
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(56)),
            Is.EqualTo(encoding == "UTF8" ? 1u : encoding == "UTF16LE" ? 2u : 3u));
        File.WriteAllText(Path.Combine(folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source, sourceSha256 = sourceHash, engine, mode, encoding, rows = 1024, before, spilled,
            pageSize = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(16)),
            ownerSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Oracle.Root,
                "tests/PumaDB.SqliteParityTests/Cases/M19WalCrashEncodingTests.cs")))),
            boundary = "Retain every new/check/WAL-crash SQL statement, all nine doublings, index and UTF-8/UTF-16 byte orders. " +
                "Explicit cache flush exposes PumaDB private undo as real uncommitted WAL frames before acknowledged process termination. " +
                "Native recovery independently checks all 1024 rows and integrity. Rollback-journal crash selectors are excluded. " +
                "The original optional page-size flag spells PRAGMA pagesize and does not change geometry; no geometry coverage is claimed for it."
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static void Check(SqlActor actor)
    {
        Assert.That(actor.Success("PRAGMA integrity_check").Single().Single().ToValue(), Is.EqualTo("ok"));
        Assert.That(actor.Success("SELECT count(*) FROM t1 WHERE y<>('abcdefghijklmnopqrstuvwxyz'||x)")
            .Single().Single().ToValue(), Is.EqualTo(0L));
        Assert.That(actor.Success("SELECT count(*) FROM t1").Single().Single().ToValue(), Is.EqualTo(1024L));
    }
}
