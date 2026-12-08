using System.Buffers.Binary;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19WalAbandonedWriterTests
{
    private bool _originalVerified;

    [TestCase("native", "Normal"), TestCase("native", "Full")]
    [TestCase("puma", "Normal"), TestCase("puma", "Full")]
    public void All1023AbandonedWritersLeaveWalHashSearchBounded(string engine, string mode)
    {
        const string source = "test/walcrash2.test";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        string sourceHash = M19OriginalSchedule.Hash(original);
        Assert.That(sourceHash, Is.EqualTo(selection.RootElement.GetProperty("files").EnumerateArray()
            .Single(row => row.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
        if (!_originalVerified)
        {
            var population = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(original, "native",
                sourceFileName: "walcrash2.test", nativeProfile: "sqlite-default", timeoutSeconds: 600, retainSqlTrace: false));
            Assert.That(population.Keys, Is.EquivalentTo(new[] { ("walcrash2-1.1", 1), ("walcrash2-1.3", 1) }
                .Concat(Enumerable.Range(1, 1023).Select(i => ($"walcrash2-1.2.{i}", 1)))));
            _originalVerified = true;
        }

        string setup = Between(original, "    PRAGMA page_size = 1024;", "\n  }\n  file size");
        Assert.That(setup.Split("CREATE TABLE", StringSplitOptions.None), Has.Length.EqualTo(8));
        setup = setup.Replace("PRAGMA synchronous = NORMAL;", $"PRAGMA synchronous = {mode};", StringComparison.Ordinal);
        string mutation = Between(original, "        PRAGMA cache_size = 15;", "\n      }\n    }");
        Assert.That(mutation.Split("INSERT INTO", StringSplitOptions.None), Has.Length.EqualTo(7));
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/abandoned-writers", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        var cuts = new List<object>(1023);
        using var anchor = new SqlActor(path, engine, pageSize: 1024);
        anchor.Success(setup);
        Assert.That(anchor.Success("PRAGMA page_size").Single().Single().ToValue(), Is.EqualTo(1024L));
        byte[] prefix = M19HostDatabase.ReadLive(path + "-wal");
        int committedFrames = Frames(prefix.Length);
        Assert.That(committedFrames, Is.GreaterThanOrEqualTo(8));
        Assert.That(BinaryPrimitives.ReadUInt32BigEndian(prefix.AsSpan(32 + (committedFrames - 1) * 1048 + 4)), Is.EqualTo(8));

        for (int iteration = 1; iteration <= 1023; iteration++)
        {
            long length;
            using (var writer = new SqlActor(path, engine))
            {
                writer.Success($"PRAGMA synchronous={mode}; PRAGMA wal_autocheckpoint=0");
                writer.Success(mutation, flushCache: true);
                Assert.That(writer.Success("SELECT count(*) FROM t1").Single().Single().ToValue(), Is.EqualTo(19L));
                length = new FileInfo(path + "-wal").Length;
                Assert.That(Frames(length) - committedFrames, Is.GreaterThanOrEqualTo(8),
                    $"Original eight abandoned hash entries must reach real WAL frames at cut {iteration}");
                // Dispose kills the acknowledged process. Graceful disposal
                // would remove the uncommitted hash entries before the cut.
            }
            // The anchor still owns a writable WAL handle. Windows requires
            // this inspection handle to share that existing access.
            using (var wal = new FileStream(path + "-wal", FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete))
            {
                byte[] actual = new byte[prefix.Length];
                wal.ReadExactly(actual);
                Assert.That(actual, Is.EqualTo(prefix), "A crashed writer changed the committed prefix");
            }
            cuts.Add(new { id = $"walcrash2-1.2.{iteration}", length, uncommittedFrames = Frames(length) - committedFrames });
        }
        using (var reader = new SqlActor(path, engine))
        {
            Check(reader);
            reader.CloseGracefully();
        }
        using (var native = new SqlActor(path, "native"))
        {
            Check(native);
            native.CloseGracefully();
        }
        File.WriteAllText(Path.Combine(folder, "receipt.json"), JsonSerializer.Serialize(new
        {
            source, sourceSha256 = sourceHash, engine, mode, originalAssertions = 1025, committedFrames, cuts,
            ownerSha256 = M19OriginalSchedule.Hash(File.ReadAllText(Path.Combine(Oracle.Root,
                "tests/PumaDB.SqliteParityTests/Cases/M19WalAbandonedWriterTests.cs"))),
            boundary = "Retain all 1023 independent process cuts, seven tables and all six original inserts (19 rows). " +
                "Explicit cache flush exposes actual uncommitted WAL frames on both engines; require at least the original eight " +
                "abandoned entries at every cut, an unchanged committed prefix, bounded reopen and native integrity. " +
                "FULL retains sector padding. The unchanged native source separately checks its exact 8/16-frame lengths. " +
                "This is process termination, not sector-level power-loss simulation."
        }, new JsonSerializerOptions { WriteIndented = true }));
        anchor.CloseGracefully();
    }

    private static int Frames(long length)
    {
        Assert.That((length - 32) % 1048, Is.Zero);
        return checked((int)((length - 32) / 1048));
    }

    private static string Between(string text, string first, string last)
    {
        int start = text.IndexOf(first, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(0));
        int end = text.IndexOf(last, start, StringComparison.Ordinal);
        Assert.That(end, Is.GreaterThan(start));
        return text[start..end];
    }

    private static void Check(SqlActor reader)
    {
        Assert.That(reader.Success("SELECT count(*) FROM t1").Single().Single().ToValue(), Is.EqualTo(0L));
        Assert.That(reader.Success("PRAGMA integrity_check").Single().Single().ToValue(), Is.EqualTo("ok"));
    }
}
