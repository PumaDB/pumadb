extern alias Native;

using System.Security.Cryptography;
using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage")]
internal sealed class M19StorageFaultTests
{
    [OneTimeSetUp]
    public void BindMappingWorkloadToThePinnedOriginal()
    {
        const string source = "test/mmap2.test";
        using var selection = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/storage-selection.json")));
        var record = selection.RootElement.GetProperty("files").EnumerateArray().Single(x => x.GetProperty("path").GetString() == source);
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(Oracle.Root, "vendor/sqlite/source", source)))),
            Is.EqualTo(record.GetProperty("sourceSha256").GetString()));
    }

    private readonly List<(ResultCode Code, string Message)> _messages = [];
    [SetUp]
    public void ObserveMappingLog()
    {
        _messages.Clear();
        Assert.That(EngineInfo.Shutdown(), Is.EqualTo(ResultCode.Ok));
        Assert.That(EngineInfo.Configure(new() { Log = (code, message) => _messages.Add((code, message)) }), Is.EqualTo(ResultCode.Ok));
    }
    [TearDown]
    public void ClearMappingLog()
    {
        Assert.That(EngineInfo.Shutdown(), Is.EqualTo(ResultCode.Ok));
        Assert.That(EngineInfo.Configure(new() { Log = null }), Is.EqualTo(ResultCode.Ok));
    }

    // mmap2.test: retain the six doubling inserts, UNIQUE(a,b), 64 rows and
    // every 1..19 failure position. A managed mapping is per-page, so its real
    // Map boundaries replace the native mmap/mremap positions. Checkpoint each
    // growth step to exercise database mappings in the supported WAL profile.
    private static IEnumerable<TestCaseData> MappingFailures()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        for (int position = 1; position <= 19; position++)
            yield return new TestCaseData(mode, position).SetName($"M19StorageFault[mmap2:map-{position}:{mode}]");
    }

    [TestCaseSource(nameof(MappingFailures))]
    public void MappingFailureFallsBackToReadsAndLeavesRecoverableRows(Durability mode, int position)
    {
        string path = Path.GetFullPath("m19-mapping-fault.db");
        var vfs = new MemoryVfs(seed: 1910);
        var options = new DatabaseOptions { Vfs = vfs, Storage = new()
        {
            Durability = mode, PageSize = 1024, CachePages = 2,
            DatabaseMmapBytes = 8_000_000, AutoCheckpointPages = 0
        }};
        using (var db = Database.Open(path, options))
        {
            db.Execute("CREATE TABLE t1(a,b,UNIQUE(a,b))");
            db.Checkpoint(CheckpointMode.Truncate);
            vfs.ClearOperations();
            vfs.EnqueueFault(new(VfsOperationKind.Map, Path: path, Skip: position - 1, NativeError: 12));
            db.Execute("INSERT INTO t1 VALUES(randomblob(1000),randomblob(1000))");
            for (int i = 0; i < 6; i++)
            {
                db.Checkpoint(CheckpointMode.Truncate);
                db.ReleaseMemory();
                db.Execute("INSERT INTO t1 SELECT randomblob(1000),randomblob(1000) FROM t1");
            }
            Assert.That(db.Query("SELECT count(*),sum(length(a)),sum(length(b)) FROM t1")[0]
                .Select(value => value.Integer), Is.EqualTo(new long[] { 64, 64000, 64000 }));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            int mappings = vfs.Operations.Count(op => op.Kind == VfsOperationKind.Map && op.Path == path);
            Assert.That(mappings, Is.EqualTo(position), "Failure must be reached and disable further mapping attempts");
            Assert.That(vfs.Operations.Any(op => op.Kind == VfsOperationKind.Read && op.Path == path), Is.True);
            Assert.That(_messages.Where(item => item.Message.StartsWith("mmap unavailable", StringComparison.Ordinal))
                .Select(item => item.Code), Is.EqualTo(new[] { ResultCode.Ok }), "The optional mapping failure must be logged exactly once");
            vfs.ClearFaults();
        }
        using var reopened = Database.Open(path, options);
        Assert.That(reopened.Query("SELECT count(*) FROM t1")[0][0].Integer, Is.EqualTo(64));
        Assert.That(reopened.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        reopened.Execute("BEGIN IMMEDIATE; ROLLBACK");
        string folder = Path.Combine(Oracle.Root, "artifacts/m19-storage/mmap-native-images", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string image = Path.Combine(folder, "image.db");
        File.WriteAllBytes(image, vfs.ReadDurableBytes(path));
        using var native = new NativeConnection("Data Source=" + image + ";Pooling=False");
        native.Open();
        using var command = native.CreateCommand();
        command.CommandText = "PRAGMA integrity_check";
        Assert.That(command.ExecuteScalar(), Is.EqualTo("ok"));
        command.CommandText = "SELECT count(*) FROM t1 WHERE length(a)=1000 AND length(b)=1000";
        Assert.That(command.ExecuteScalar(), Is.EqualTo(64L));
    }
}
