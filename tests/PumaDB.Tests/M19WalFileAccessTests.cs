using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19WalFileAccessTests
{
    [TestCase(0x1a4), TestCase(0x1b6), TestCase(0x180), TestCase(0x1ed)]
    public void NewWalAndSharedMemoryInheritDatabasePermissions(int permissions)
    {
        if (OperatingSystem.IsWindows()) { Assert.Ignore("Original wal2 POSIX permissions branch"); return; }
        string directory = StorageTests.NewDirectory();
        string path = Path.Combine(directory, "permissions.db");
        try
        {
            using (var seed = Database.Open(path)) seed.Execute("CREATE TABLE t(v)");
            File.SetUnixFileMode(path, (UnixFileMode)permissions);
            using var db = Database.Open(path);
            db.Execute("INSERT INTO t VALUES(17)");
            Assert.That((int)File.GetUnixFileMode(path + "-wal") & 0x1ff, Is.EqualTo(permissions));
            Assert.That((int)File.GetUnixFileMode(path + "-shm") & 0x1ff, Is.EqualTo(permissions));
        }
        finally { Directory.Delete(directory, true); }
    }

    [Test]
    public void ExistingNonemptySidecarsKeepTheirOwnPermissions()
    {
        if (OperatingSystem.IsWindows()) { Assert.Ignore("Original wal2 POSIX permissions branch"); return; }
        string directory = StorageTests.NewDirectory();
        string path = Path.Combine(directory, "existing.db");
        var options = new DatabaseOptions { Storage = new() { CheckpointOnClose = false } };
        try
        {
            using (var seed = Database.Open(path, options)) seed.Execute("CREATE TABLE t(v); INSERT INTO t VALUES(17)");
            File.SetUnixFileMode(path, (UnixFileMode)0x1b6);
            using var db = Database.Open(path, options);
            Assert.That(db.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(17));
            Assert.That((int)File.GetUnixFileMode(path + "-wal") & 0x1ff, Is.EqualTo(0x180));
            Assert.That((int)File.GetUnixFileMode(path + "-shm") & 0x1ff, Is.EqualTo(0x180));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ReadOnlyWalAllowsReadsButNeverUpgradesToWriting(Durability mode)
    {
        var memory = new MemoryVfs();
        var options = new PagerOptions { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false };
        using (var seed = PagePager.Open("/read-only-wal.db", options, memory))
        { StorageTests.SetVersion(seed, 17); seed.Commit(); }
        // The database remains writable. Only the WAL denies a writable open.
        memory.EnqueueFault(new(VfsOperationKind.Open, Path: "/read-only-wal.db-wal",
            ResultCode: (int)ResultCode.CannotOpen, NativeError: OperatingSystem.IsWindows() ? 5 : 13));
        using var reader = PagePager.Open("/read-only-wal.db", options, memory);
        Assert.That(StorageTests.Version(reader), Is.EqualTo(17)); reader.Rollback();
        memory.ClearOperations();
        Assert.That(Assert.Throws<EngineException>(() => StorageTests.SetVersion(reader, 18))!.Code,
            Is.EqualTo(ResultCode.ReadOnly));
        Assert.That(memory.Operations.Any(x => x.Kind == VfsOperationKind.Write), Is.False);
        Assert.That(StorageTests.Version(reader), Is.EqualTo(17));
    }

    [Test]
    public void FailedOpenUsesSqlDiagnosticAndPreservesNativeError()
    {
        var memory = new MemoryVfs();
        int nativeError = OperatingSystem.IsWindows() ? 5 : 13;
        for (int i = 0; i < 2; i++)
            memory.EnqueueFault(new(VfsOperationKind.Open, ResultCode: (int)ResultCode.CannotOpen, NativeError: nativeError));
        var opened = Database.TryOpen("/denied.db", new() { Vfs = memory });
        Assert.That(opened.Code, Is.EqualTo(ResultCode.CannotOpen));
        Assert.That(opened.Database, Is.Null);
        Assert.That(opened.Error?.Message, Is.EqualTo("unable to open database file"));
        Assert.That(opened.Error?.NativeError, Is.EqualTo(nativeError));
    }
}
