using System.Buffers.Binary;
using System.Diagnostics;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class StorageTests
{
    private static PagerOptions Options(Durability mode = Durability.Normal) => new()
    { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false, CachePages = 4, UndoMemoryBytes = 4096 };
    internal static uint Version(PagePager pager)
    {
        using var p = pager.ReadPage(1);
        return BinaryPrimitives.ReadUInt32BigEndian(p.Span[60..]);
    }
    internal static void SetVersion(PagePager pager, uint version)
    {
        pager.BeginWrite();
        byte[] p;
        using (var lease = pager.ReadPage(1)) p = lease.Span.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(p.AsSpan(60), version);
        pager.WritePage(1, p);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CommitRollbackReopenAndCheckpoint(Durability mode)
    {
        var fs = new MemoryVfs();
        using (var p = PagePager.Open("/db", Options(mode), fs))
        {
            Assert.That(p.AutoCommit, Is.True);
            p.Begin(); Assert.That(p.TransactionState, Is.EqualTo(PagerTransactionState.None));
            SetVersion(p, 11); p.Commit();
            Assert.That(Version(p), Is.EqualTo(11)); p.Rollback();
            SetVersion(p, 12); p.Spill(); p.Rollback();
            Assert.That(Version(p), Is.EqualTo(11)); p.Rollback();
            Assert.That(p.Checkpoint(CheckpointMode.Full).Code, Is.EqualTo(ResultCode.Ok));
        }
        using var reopened = PagePager.Open("/db", Options(mode), fs);
        Assert.That(Version(reopened), Is.EqualTo(11)); reopened.Rollback();
        var result = reopened.Checkpoint(CheckpointMode.Truncate);
        Assert.That(result, Is.EqualTo(new CheckpointResult(ResultCode.Ok, 0, 0)));
    }

    [Test]
    public void SavepointsRestoreSpilledPrivateFramesAndStatementAtomicity()
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options() with { UndoMemoryBytes = 0, CachePages = 1 }, fs);
        SetVersion(p, 1); p.Savepoint("statement");
        SetVersion(p, 2); p.Spill(); p.Savepoint("nested");
        SetVersion(p, 3); p.Spill();
        Assert.That(p.UndoSpilled, Is.True);
        p.RollbackTo("nested"); Assert.That(Version(p), Is.EqualTo(2));
        p.RollbackTo("statement"); Assert.That(Version(p), Is.EqualTo(1));
        p.ReleaseSavepoint("statement"); p.Commit();
        Assert.That(Version(p), Is.EqualTo(1)); p.Rollback();
        Assert.That(p.CachedBytes, Is.EqualTo(p.PageSize), "A clean retained page stays within the configured cache budget.");
        Assert.That(fs.Operations.Any(o => o.Kind == VfsOperationKind.Delete && o.Path.Contains("puma-undo")), Is.True);
    }

    [Test]
    public void ReadersKeepSnapshotsWriterUpgradeAndBusyCodesAreDistinct()
    {
        var fs = new MemoryVfs();
        using var a = PagePager.Open("/db", Options(), fs);
        using var b = PagePager.Open("/db", Options(), fs);
        Assert.That(Version(a), Is.Zero);
        SetVersion(b, 17); b.Commit();
        Assert.That(Version(a), Is.Zero);
        Assert.That(Assert.Throws<EngineException>(() => a.BeginWrite())!.Code, Is.EqualTo(ResultCode.BusySnapshot));
        a.Rollback(); Assert.That(Version(a), Is.EqualTo(17)); a.Rollback();
        a.BeginWrite();
        Assert.That(Assert.Throws<EngineException>(() => b.BeginWrite())!.Code, Is.EqualTo(ResultCode.Busy));
        b.Rollback(); a.Rollback();
    }

    [Test]
    public void OldReadersLimitCheckpointAndRestart()
    {
        var fs = new MemoryVfs();
        using var a = PagePager.Open("/db", Options(), fs);
        using var b = PagePager.Open("/db", Options(), fs);
        SetVersion(a, 1); a.Commit();
        Assert.That(Version(b), Is.EqualTo(1));
        SetVersion(a, 2); a.Commit();
        var partial = a.Checkpoint();
        Assert.That(partial.Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(partial.CheckpointedFrames, Is.LessThan(partial.LogFrames));
        Assert.That(a.Checkpoint(CheckpointMode.Restart).Code, Is.EqualTo(ResultCode.Busy));
        Assert.That(Version(b), Is.EqualTo(1)); b.Rollback();
        Assert.That(a.Checkpoint(CheckpointMode.Restart).Code, Is.EqualTo(ResultCode.Ok));
        SetVersion(a, 3); a.Commit();
        Assert.That(Version(b), Is.EqualTo(3)); b.Rollback();
    }

    [TestCase(512), TestCase(1024), TestCase(4096), TestCase(65536)]
    public void NativeFilePageSizesAndNoopCheckpoint(int size)
    {
        var fs = new MemoryVfs();
        using var p = PagePager.Open("/db", Options() with { PageSize = size }, fs);
        SetVersion(p, 9); p.Commit();
        var before = fs.Operations.Count(o => o.Kind == VfsOperationKind.Write);
        Assert.That(p.Checkpoint(CheckpointMode.Noop).LogFrames, Is.Positive);
        Assert.That(fs.Operations.Count(o => o.Kind == VfsOperationKind.Write), Is.EqualTo(before));
        Assert.That(p.PageSize, Is.EqualTo(size));
    }

    [Test]
    public void PinnedPageLeasesSurviveInvalidationAndEnforceBudget()
    {
        using var p = PagePager.CreateMemory(Options() with { CachePages = 1 });
        var lease = p.ReadPage(1);
        var bytes = lease.Span.ToArray(); bytes[60] = 1;
        p.WritePage(1, bytes);
        Assert.That(lease.Span[60], Is.Zero);
        Assert.That(Assert.Throws<EngineException>(() => p.ReadPage(1))!.Code, Is.EqualTo(ResultCode.NoMemory));
        lease.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = lease.Memory);
        Assert.That(Version(p), Is.EqualTo(0x01000000)); p.Rollback();
        Assert.That(p.CachedBytes, Is.Zero);
    }

    [Test]
    public void FullCommitSurvivesPowerLossWhileNormalMayLoseIt()
    {
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        {
            var fs = new MemoryVfs();
            var p = PagePager.Open("/db", Options(mode), fs);
            SetVersion(p, 123); p.Commit();
            fs.Crash(); DisposeCrashed(p);
            using var q = PagePager.Open("/db", Options(mode), fs);
            Assert.That(Version(q), Is.EqualTo(mode == Durability.Full ? 123U : 0U));
            q.Rollback();
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void EveryWriteAndSyncFailureRecoversAnAtomicImage(Durability mode)
    {
        int tested = 0;
        foreach (var operation in new[] { VfsOperationKind.Write, VfsOperationKind.Sync })
        foreach (bool after in new[] { false, true })
        for (int skip = 0; skip < 7; skip++)
        {
            var fs = new MemoryVfs();
            var p = PagePager.Open("/db", Options(mode), fs);
            SetVersion(p, 10); p.Commit(); p.Checkpoint(CheckpointMode.Truncate);
            fs.EnqueueFault(new(operation, ResultCode: 10, Skip: skip, After: after, Path: "/db-wal"));
            bool committed = false;
            try { SetVersion(p, 20); p.Commit(); committed = true; }
            catch (VfsException) { tested++; }
            fs.ClearFaults(); fs.Crash(); DisposeCrashed(p);
            using var recovered = PagePager.Open("/db", Options(mode), fs);
            uint version = Version(recovered);
            Assert.That(version, Is.EqualTo(10U).Or.EqualTo(20U), $"{mode} {operation} after={after} skip={skip}");
            if (committed && mode == Durability.Full) Assert.That(version, Is.EqualTo(20));
            recovered.Rollback();
        }
        Assert.That(tested, Is.EqualTo(mode == Durability.Normal ? 8 : 14));
    }

    [TestCase("frame-header-written"), TestCase("frame-written"), TestCase("commit-synced"), TestCase("commit-published")]
    public void ProcessOrPowerInterruptionAtCommitBoundaries(string point)
    {
        var fs = new MemoryVfs(); bool enabled = false;
        var p = PagePager.Open("/db", Options(Durability.Full) with { Observer = stage =>
        {
            if (enabled && stage == point) { fs.Crash(); throw new SimulatedCrash(); }
        } }, fs);
        SetVersion(p, 1); p.Commit(); p.Checkpoint(CheckpointMode.Truncate);
        enabled = true;
        Assert.Throws<SimulatedCrash>(() => { SetVersion(p, 2); p.Commit(); });
        DisposeCrashed(p);
        using var q = PagePager.Open("/db", Options(), fs);
        Assert.That(Version(q), Is.EqualTo(1U).Or.EqualTo(2U)); q.Rollback();
    }

    [TestCase("checkpoint-wal-synced"), TestCase("checkpoint-page-written"), TestCase("checkpoint-database-synced"), TestCase("wal-reset")]
    public void InterruptedCheckpointAndResetRecoverCommittedPages(string point)
    {
        var fs = new MemoryVfs(); bool enabled = false;
        var p = PagePager.Open("/db", Options(Durability.Full) with { Observer = stage =>
        {
            if (enabled && stage == point) { fs.Crash(); throw new SimulatedCrash(); }
        } }, fs);
        SetVersion(p, 7); p.Commit(); enabled = true;
        Assert.Catch(() => p.Checkpoint(CheckpointMode.Truncate));
        DisposeCrashed(p);
        using var q = PagePager.Open("/db", Options(), fs);
        Assert.That(Version(q), Is.EqualTo(7)); q.Rollback();
    }

    [Test]
    public void WalResetRaceRechecksSaltsAfterAcquiringReadZero()
    {
        var fs = new MemoryVfs(); PagePager? writer = null; bool race = false;
        using var p = PagePager.Open("/db", Options() with { Observer = stage =>
        {
            if (race && stage == "checkpoint-header-read")
            {
                race = false;
                SetVersion(writer!, 22); writer!.Commit();
            }
        } }, fs);
        writer = PagePager.Open("/db", Options(), fs);
        using (writer)
        {
            SetVersion(p, 11); p.Commit(); p.Checkpoint(CheckpointMode.Full);
            race = true; p.Checkpoint();
            Assert.That(Version(p), Is.EqualTo(22)); p.Rollback();
            p.Checkpoint(CheckpointMode.Truncate);
            Assert.That(Version(writer), Is.EqualTo(22)); writer.Rollback();
        }
    }

    [Test]
    public void AdmissionReadonlyImmutableAndHotJournalsPreserveFiles()
    {
        var fs = new MemoryVfs();
        using (var p = PagePager.Open("/db", Options(), fs)) { SetVersion(p, 4); p.Commit(); }
        using (var p = PagePager.Open("/db", Options() with { ReadOnly = true }, fs))
        {
            Assert.That(Version(p), Is.EqualTo(4));
            Assert.That(Assert.Throws<EngineException>(() => p.BeginWrite())!.Code, Is.EqualTo(ResultCode.ReadOnly));
            p.Rollback();
        }
        fs.Delete("/db-shm");
        using (var p = PagePager.Open("/db", Options() with { Immutable = true }, fs))
        { Assert.That(Version(p), Is.EqualTo(4)); p.Rollback(); }
        Assert.That(fs.Exists("/db-shm"), Is.False);
        using (var j = fs.Open("/db-journal")) j.Write(0, [1, 2, 3]);
        Assert.That(Assert.Throws<EngineException>(() => PagePager.Open("/db", Options(), fs))!.Code, Is.EqualTo(ResultCode.ReadOnlyRollback));
        using var preserved = fs.Open("/db-journal", true, false);
        Assert.That(preserved.Length, Is.EqualTo(3));
    }

    [Test]
    public void AutoCheckpointInterruptAndLastCloseCleanup()
    {
        var fs = new MemoryVfs();
        using (var p = PagePager.Open("/db", Options() with { AutoCheckpointPages = 1, CheckpointOnClose = true }, fs))
        {
            SetVersion(p, 8); p.Commit();
            Assert.That(p.LastAutoCheckpoint?.Code, Is.EqualTo(ResultCode.Ok));
            p.Interrupt();
            Assert.That(Assert.Throws<EngineException>(() => p.ReadPage(1))!.Code, Is.EqualTo(ResultCode.Interrupt));
            p.ClearInterrupt(); Assert.That(Version(p), Is.EqualTo(8)); p.Rollback();
        }
        Assert.That(fs.Exists("/db-wal"), Is.False);
        Assert.That(fs.Exists("/db-shm"), Is.False);
        using var reopened = PagePager.Open("/db", Options(), fs);
        Assert.That(Version(reopened), Is.EqualTo(8)); reopened.Rollback();
    }

    [Test]
    public void NativeProcessReadsAndWritesManagedWalAndSnapshots()
    {
        string dir = NewDirectory();
        try
        {
            string path = System.IO.Path.Combine(dir, "db");
            using var p = PagePager.Open(path, Options());
            SetVersion(p, 77); p.Commit();
            using var native = new NativeChild(path);
            Assert.That(native.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { "77", "ok" }));
            native.Run("CREATE TABLE t(x); INSERT INTO t VALUES(42); PRAGMA user_version=88;");
            Assert.That(Version(p), Is.EqualTo(88)); p.Rollback();
            native.Run("BEGIN; SELECT * FROM t;");
            SetVersion(p, 99); p.Commit();
            Assert.That(native.Run("PRAGMA user_version;"), Is.EqualTo(new[] { "88" }));
            Assert.That(p.Checkpoint(CheckpointMode.Full).Code, Is.EqualTo(ResultCode.Busy));
            native.Run("COMMIT;");
            Assert.That(native.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { "99", "ok" }));
            Assert.That(p.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void NativeWriterLockAndStaleManagedReader()
    {
        string dir = NewDirectory();
        try
        {
            string path = System.IO.Path.Combine(dir, "db");
            using var p = PagePager.Open(path, Options());
            using var native = new NativeChild(path);
            native.Run("BEGIN IMMEDIATE;");
            Assert.That(Assert.Throws<EngineException>(() => p.BeginWrite())!.Code, Is.EqualTo(ResultCode.Busy)); p.Rollback();
            native.Run("ROLLBACK;");
            Assert.That(Version(p), Is.Zero);
            native.Run("PRAGMA user_version=35;");
            Assert.That(Assert.Throws<EngineException>(() => p.BeginWrite())!.Code, Is.EqualTo(ResultCode.BusySnapshot)); p.Rollback();
            Assert.That(Version(p), Is.EqualTo(35)); p.Rollback();
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void HashIndexCrossesFirstBlockAndNativeSeesLatestFrame()
    {
        string dir = NewDirectory();
        try
        {
            string path = System.IO.Path.Combine(dir, "db");
            using var p = PagePager.Open(path, Options());
            for (uint i = 1; i <= 4070; i++) { SetVersion(p, i); p.Commit(); }
            using var native = new NativeChild(path);
            Assert.That(native.Run("PRAGMA user_version; PRAGMA integrity_check;"), Is.EqualTo(new[] { "4070", "ok" }));
            Assert.That(p.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        }
        finally { Directory.Delete(dir, true); }
    }

    private static void DisposeCrashed(PagePager p) { try { p.Dispose(); } catch (IOException) { } }
    private sealed class SimulatedCrash : Exception;
    internal static string NewDirectory()
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path); return path;
    }

    internal sealed class NativeChild : IDisposable
    {
        private readonly Process _process;
        private int _sequence;
        internal NativeChild(string path)
        {
            string? root = TestContext.CurrentContext.TestDirectory;
            while (root is not null && !File.Exists(System.IO.Path.Combine(root, "global.json"))) root = Directory.GetParent(root)?.FullName;
            Assert.That(root, Is.Not.Null);
            var start = new ProcessStartInfo(System.IO.Path.Combine(root!, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.exe" : "sqlite3"))
            { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            start.ArgumentList.Add("-batch"); start.ArgumentList.Add(path);
            _process = Process.Start(start)!;
            Run("PRAGMA busy_timeout=0; PRAGMA wal_autocheckpoint=0;");
        }
        internal string[] Run(string sql)
        {
            string marker = "done_" + ++_sequence;
            _process.StandardInput.WriteLine(sql);
            _process.StandardInput.WriteLine(".print " + marker); _process.StandardInput.Flush();
            var lines = new List<string>();
            while (true)
            {
                string? line = _process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();
                if (line == marker) break;
                if (line is null) throw new IOException("Native SQLite exited: " + _process.StandardError.ReadToEnd());
                lines.Add(line);
            }
            return lines.ToArray();
        }
        public void Dispose()
        {
            if (!_process.HasExited)
            {
                _process.StandardInput.WriteLine(".quit"); _process.StandardInput.Flush();
                if (!_process.WaitForExit(5000)) _process.Kill(true);
            }
            string errors = _process.StandardError.ReadToEnd(); _process.Dispose();
            Assert.That(errors, Is.Empty, "Native SQLite reported an error.");
        }
    }
}
