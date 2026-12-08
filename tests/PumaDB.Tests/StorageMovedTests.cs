using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture("memory"), TestFixture("posix"), NonParallelizable]
public sealed class StorageMovedTests(string backend)
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AutocommitPrivateWriterRejectsReplacementBeforeWalWrites(Durability durability)
    {
        if (backend == "posix" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("POSIX adapter test.");
        IVfs fs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-autocommit-moved-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "db");
            using var db = Database.Open(path, new() { Vfs = fs, Storage = new() { Durability = durability, AutoCheckpointPages = 0, CheckpointOnClose = false } });
            db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY)");
            using var insert = db.Prepare("INSERT INTO t VALUES(1)").Statement!;
            Replace(fs, path, [1, 2, 3]); Replace(fs, path + "-wal", [4, 5, 6]); Replace(fs, path + "-shm", [7, 8, 9]);
            Assert.That(insert.Step(), Is.EqualTo(ResultCode.ReadOnlyDatabaseMoved));
            Assert.That(db.LastError?.Message, Is.EqualTo("attempt to write a readonly database"));
            Assert.That(db.AutoCommit, Is.True);
            AssertBytes(fs, path, [1, 2, 3]); AssertBytes(fs, path + "-wal", [4, 5, 6]); AssertBytes(fs, path + "-shm", [7, 8, 9]);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void PrivateSqlWritesStillRejectAMovedDatabaseBeforeCommitPublication()
    {
        if (backend == "posix" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("POSIX adapter test.");
        IVfs fs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-statement-moved-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "db");
            using var db = Database.Open(path, new() { Vfs = fs, Storage = new() { AutoCheckpointPages = 0, CheckpointOnClose = false } });
            db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY); BEGIN IMMEDIATE");
            using var insert = db.Prepare("INSERT INTO t VALUES(1)").Statement!;
            Replace(fs, path, [1, 2, 3]); Replace(fs, path + "-wal", [4, 5, 6]); Replace(fs, path + "-shm", [7, 8, 9]);
            Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done));
            Assert.That(Assert.Throws<EngineException>(() => db.Execute("COMMIT"))!.Code, Is.EqualTo(ResultCode.ReadOnlyDatabaseMoved));
            // sqlite3VdbeHalt rolls back a failed physical COMMIT unless its
            // result is BUSY. READONLY_DBMOVED must leave no transaction open.
            Assert.That(db.AutoCommit, Is.True);
            Assert.That(db.TryExecute("ROLLBACK"), Is.EqualTo(ResultCode.Error));
            AssertBytes(fs, path, [1, 2, 3]); AssertBytes(fs, path + "-wal", [4, 5, 6]); AssertBytes(fs, path + "-shm", [7, 8, 9]);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void MovedDatabaseRejectsWritesAndCheckpointsAndPreservesReplacementCompanionsOnClose()
    {
        if (backend == "posix" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("POSIX adapter test.");
        IVfs fs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-storage-moved-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "db");
            using PagePager old = PagePager.Open(path, new() { AutoCheckpointPages = 0, CheckpointOnClose = true }, fs);
            StorageTests.SetVersion(old, 42); old.Commit();
            Replace(fs, path, [1, 2, 3]);
            Replace(fs, path + "-wal", [4, 5, 6]);
            Replace(fs, path + "-shm", [7, 8, 9]);
            Assert.That(Assert.Throws<EngineException>(old.BeginWrite)!.Code, Is.EqualTo(ResultCode.ReadOnlyDatabaseMoved));
            Assert.That(Assert.Throws<EngineException>(() => old.Checkpoint(CheckpointMode.Truncate))!.Code, Is.EqualTo(ResultCode.ReadOnlyDatabaseMoved));
            old.Dispose();
            AssertBytes(fs, path, [1, 2, 3]);
            AssertBytes(fs, path + "-wal", [4, 5, 6]);
            AssertBytes(fs, path + "-shm", [7, 8, 9]);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void MovedTemporaryFileDoesNotDeleteAReplacementOnDisposal()
    {
        if (backend == "posix" && !OperatingSystem.IsMacOS() && !OperatingSystem.IsLinux()) Assert.Ignore("POSIX adapter test.");
        IVfs fs = backend == "memory" ? new MemoryVfs() : PlatformVfs.Default;
        using PagePager temporary = PagePager.CreateTemporary(new() { AutoCheckpointPages = 0 }, fs);
        string path = temporary.Path;
        try
        {
            Replace(fs, path, [10]);
            Replace(fs, path + "-wal", [20]);
            Replace(fs, path + "-shm", [30]);
            temporary.Dispose();
            AssertBytes(fs, path, [10]);
            AssertBytes(fs, path + "-wal", [20]);
            AssertBytes(fs, path + "-shm", [30]);
        }
        finally { fs.Delete(path); fs.Delete(path + "-wal"); fs.Delete(path + "-shm"); }
    }

    private static void Replace(IVfs fs, string path, byte[] bytes)
    {
        fs.Delete(path);
        using IVfsFile file = fs.Open(path);
        file.Write(0, bytes);
    }
    private static void AssertBytes(IVfs fs, string path, byte[] expected)
    {
        using IVfsFile file = fs.Open(path, true, false);
        byte[] bytes = new byte[file.Length];
        file.Read(0, bytes);
        Assert.That(bytes, Is.EqualTo(expected));
    }
}
