using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class PowerSafeOverwriteTests
{
    private static IEnumerable<TestCaseData> Policies()
    {
        foreach (int pageSize in new[] { 512, 1024, 4096 })
        foreach (var mode in new[] { Durability.Normal, Durability.Full })
        foreach (bool? psow in new bool?[] { null, false, true })
            yield return new TestCaseData(pageSize, mode, psow);
    }

    [TestCaseSource(nameof(Policies))]
    public void DiskPolicyMatchesNativeWalGrowthAndRecovery(int pageSize, Durability mode, bool? psow)
        => CompareWithNative(pageSize, mode, psow, null);

    [TestCase("0"), TestCase("off"), TestCase("false"), TestCase("no"), TestCase("0junk")]
    [TestCase("1"), TestCase("on"), TestCase("true"), TestCase("yes"), TestCase("-1")]
    [TestCase(""), TestCase("unknown")]
    [TestCase("2147483647"), TestCase("2147483648"), TestCase("0x10"), TestCase("0x80000000")]
    [TestCase("000000000000000000001")]
    public void UriPolicyUsesSqliteBooleanRules(string value)
        => CompareWithNative(4096, Durability.Full, null, value);

    private static void CompareWithNative(int pageSize, Durability mode, bool? psow, string? uriValue)
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            string seed = Path.Combine(folder, "seed.db");
            string nativePath = Path.Combine(folder, "native.db");
            string managedPath = Path.Combine(folder, "managed.db");
            using (var db = new NativeDatabase(seed))
                db.Execute($"PRAGMA page_size={pageSize};PRAGMA journal_mode=WAL;CREATE TABLE t(id INTEGER PRIMARY KEY,v);INSERT INTO t VALUES(1,0);PRAGMA wal_checkpoint(TRUNCATE)");
            File.Copy(seed, nativePath);
            File.Copy(seed, managedPath);
            string? nativeValue = uriValue ?? (psow.HasValue ? psow.Value ? "1" : "0" : null);
            string NativeUri() => "file:" + nativePath + (nativeValue is null ? "" : "?psow=" + nativeValue);
            string managedUri = uriValue is null ? managedPath : "file:" + managedPath + "?psow=" + uriValue;
            using (var native = new NativeDatabase(NativeUri(), uri: true))
            using (var managed = Database.Open(managedUri, new()
            {
                Uri = true,
                Storage = new() { Durability = mode, PowerSafeOverwrite = psow,
                    AutoCheckpointPages = 0, CheckpointOnClose = false }
            }))
            {
                native.Execute($"PRAGMA synchronous={(int)mode};PRAGMA wal_autocheckpoint=0;PRAGMA wal_checkpoint(TRUNCATE)");
                Assert.That(managed.TryCheckpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
                for (int commit = 1; commit <= 3; commit++)
                {
                    native.Execute("UPDATE t SET v=v+1 WHERE id=1");
                    managed.Execute("UPDATE t SET v=v+1 WHERE id=1");
                    long managedBytes = new FileInfo(managedPath + "-wal").Length;
                    long nativeBytes = new FileInfo(nativePath + "-wal").Length;
                    if (psow == false && mode == Durability.Normal && pageSize < 4096 && commit > 1)
                    {
                        // The retained sector-neighbor optimization reuses
                        // earlier WAL images; SQLite emits those images again.
                        // The first commit and every FULL padding boundary must
                        // still match, and native recovery below checks the data.
                        Assert.That(managedBytes, Is.LessThanOrEqualTo(nativeBytes));
                    }
                    else Assert.That(managedBytes, Is.EqualTo(nativeBytes), $"commit {commit}");
                }
                Assert.That(managed.Query("SELECT v FROM t")[0][0].Integer, Is.EqualTo(3));
            }
            // A fresh native connection recovers PumaDB's retained WAL and
            // validates the ordinary SQLite file format after either policy.
            using var recovered = new NativeDatabase(managedPath);
            Assert.That(recovered.Query("SELECT v FROM t").Rows[0][0].Integer, Is.EqualTo(3));
            Assert.That(recovered.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(false), TestCase(true)]
    public void FullStillSyncsAndRecoversAfterPowerLoss(bool psow)
    {
        var vfs = new MemoryVfs();
        var options = new PagerOptions { Durability = Durability.Full, PowerSafeOverwrite = psow,
            AutoCheckpointPages = 0, CheckpointOnClose = false };
        var writer = PagePager.Open("/powersafe.db", options, vfs);
        StorageTests.SetVersion(writer, 123);
        writer.Commit();
        StorageTests.SetVersion(writer, 456);
        writer.Spill();
        vfs.Crash();
        try { writer.Dispose(); } catch (IOException) { }
        using var recovered = PagePager.Open("/powersafe.db", options, vfs);
        Assert.That(StorageTests.Version(recovered), Is.EqualTo(123));
    }

    [TestCase(false), TestCase(true)]
    public void FullSyncFailureIsReportedBeforePublication(bool afterSync)
    {
        var vfs = new MemoryVfs();
        var options = new PagerOptions { PowerSafeOverwrite = true,
            AutoCheckpointPages = 0, CheckpointOnClose = false };
        var writer = PagePager.Open("/sync-error.db", options, vfs);
        StorageTests.SetVersion(writer, 123);
        writer.Commit();
        StorageTests.SetVersion(writer, 456);
        vfs.EnqueueFault(new(VfsOperationKind.Sync, After: afterSync, Path: "/sync-error.db-wal"));
        Assert.Throws<VfsException>(() => writer.Commit());
        vfs.ClearFaults();
        vfs.Crash();
        try { writer.Dispose(); } catch (IOException) { }
        using var recovered = PagePager.Open("/sync-error.db", options, vfs);
        Assert.That(StorageTests.Version(recovered), Is.EqualTo(afterSync ? 456 : 123));
    }

    [Test]
    public void AttachUriOverridesOnlyTheAttachedDatabasePolicy()
    {
        string folder = StorageTests.NewDirectory();
        try
        {
            string main = Path.Combine(folder, "main.db"), aux = Path.Combine(folder, "aux.db");
            using var db = Database.Open(main, new() { Uri = true, Storage = new()
                { PowerSafeOverwrite = false, AutoCheckpointPages = 0, CheckpointOnClose = false } });
            db.Execute("CREATE TABLE t(v);INSERT INTO t VALUES(0);ATTACH 'file:" + aux.Replace("'", "''") +
                "?psow=1' AS aux;CREATE TABLE aux.t(v);INSERT INTO aux.t VALUES(0)");
            Assert.That(db.TryCheckpoint(CheckpointMode.Truncate, "main").Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(db.TryCheckpoint(CheckpointMode.Truncate, "aux").Code, Is.EqualTo(ResultCode.Ok));
            db.Execute("UPDATE main.t SET v=1;UPDATE aux.t SET v=1");
            Assert.That(new FileInfo(main + "-wal").Length, Is.EqualTo(32 + 2 * 4120));
            Assert.That(new FileInfo(aux + "-wal").Length, Is.EqualTo(32 + 4120));
        }
        finally { Directory.Delete(folder, true); }
    }
}
