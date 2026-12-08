using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19WalRecoveryLogTests
{
    [TestCase(false), TestCase(true)]
    public void RecoveryLogsActualCommittedFramesOnceAndDoesNotDependOnCallbackSuccess(bool throwFromLog)
    {
        var vfs = new MemoryVfs();
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() {
            Durability = Durability.Full, AutoCheckpointPages = 0, CheckpointOnClose = false } };
        uint frames;
        using (var seed = Database.Open("/recover.db", options))
        {
            seed.Execute("CREATE TABLE t(v); INSERT INTO t VALUES(123)");
            frames = seed.Checkpoint(CheckpointMode.Noop).LogFrames;
        }
        var notices = new List<(ResultCode Code, string Message)>();
        Assert.That(EngineInfo.Shutdown(), Is.EqualTo(ResultCode.Ok));
        Assert.That(EngineInfo.Configure(new() { Log = (code, message) =>
        {
            notices.Add((code, message));
            if (throwFromLog) throw new InvalidOperationException("Log callback failure");
        } }), Is.EqualTo(ResultCode.Ok));
        try
        {
            using var recovered = Database.Open("/recover.db", options);
            Assert.That(recovered.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(123));
            using var peer = Database.Open("/recover.db", options);
            Assert.That(peer.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            using var empty = Database.Open("/empty.db", options);
            Assert.That(notices, Is.EqualTo(new[] { (ResultCode.NoticeRecoverWal,
                $"recovered {frames} frames from WAL file {Path.GetFullPath("/recover.db-wal")}") }));
        }
        finally
        {
            Assert.That(EngineInfo.Shutdown(), Is.EqualTo(ResultCode.Ok));
            Assert.That(EngineInfo.Configure(new()), Is.EqualTo(ResultCode.Ok));
        }
    }
}
