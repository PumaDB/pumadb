using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19NativeStorageControlsTests
{
    [Test]
    public void SyncObservationCountsOnlyRealHostDurabilityOperations()
    {
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/sync-control", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var tracker = new TclIoReadTracker(PumaDB.Platform.PlatformVfs.Default);
        tracker.SyncDirectory(folder);
        Assert.That(tracker.SyncCount, Is.EqualTo(OperatingSystem.IsWindows() ? 0 : 1));
        using var file = tracker.Open(Path.Combine(folder, "sync.db"));
        file.Write(0, new byte[4096]);
        file.Sync();
        Assert.That(tracker.SyncCount, Is.EqualTo(OperatingSystem.IsWindows() ? 1 : 2));
    }

    [Test]
    public void OriginalMmapSystemCallMatricesFinishEveryPosition()
    {
        M19Host.RequireSource("mmap2.test");
        const string source = "test/mmap2.test";
        string original = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source", source));
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        Assert.That(M19OriginalSchedule.Hash(original), Is.EqualTo(selection.RootElement.GetProperty("files")
            .EnumerateArray().Single(row => row.GetProperty("path").GetString() == source).GetProperty("sourceSha256").GetString()));
        var population = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(original, "native",
            sourceFileName: "mmap2.test", nativeProfile: "sqlite-default", timeoutSeconds: 180, retainSqlTrace: false));
        Assert.That(population, Has.Count.EqualTo(152));
        foreach (string syscall in new[] { "mmap", "mremap" })
        for (int position = 1; position < 20; position++)
        {
            string prefix = $"mmap2-1.{syscall}.{position}.";
            for (int assertion = 1; assertion <= 3; assertion++)
                Assert.That(population.ContainsKey((prefix + assertion, 1)), Is.True);
            string[] observed = population.Keys.Where(key => key.Item1.StartsWith(prefix + "4.nFail=", StringComparison.Ordinal))
                .Select(key => key.Item1).ToArray();
            Assert.That(observed, Has.Length.EqualTo(1));
            Assert.That(observed[0], Is.AnyOf(prefix + "4.nFail=0", prefix + "4.nFail=1"));
        }
        Assert.That(population.Keys.Any(key => key.Item1.StartsWith("mmap2-1.mmap.", StringComparison.Ordinal)
            && key.Item1.EndsWith("nFail=1", StringComparison.Ordinal)), Is.True, "The native mmap fault must actually be reached");
        // macOS never calls Linux mremap. Preserve its original no-hit cases,
        // without claiming execution of that actual Linux syscall branch.
        if (OperatingSystem.IsMacOS())
            Assert.That(population.Keys.Count(key => key.Item1.StartsWith("mmap2-1.mremap.", StringComparison.Ordinal)
                && key.Item1.EndsWith("nFail=0", StringComparison.Ordinal)), Is.EqualTo(19));
        else
            Assert.That(population.Keys.Any(key => key.Item1.StartsWith("mmap2-1.mremap.", StringComparison.Ordinal)
                && key.Item1.EndsWith("nFail=1", StringComparison.Ordinal)), Is.True, "Linux must reach its actual mremap fault boundary");
    }
}
