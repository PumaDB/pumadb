using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19Storage"), Category("M19Windows")]
internal sealed class M19WindowsStorageTests
{
    private static void Windows(string source)
    {
        M19HostDatabase.Original(source);
        if (!OperatingSystem.IsWindows()) Assert.Ignore("Requires the actual Windows file, mapping and lock APIs; M19.14 owns host execution.");
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void CurrentAndStaleShmRecoverWhileAnotherWindowsMappingRemains(string engine, Durability mode)
    {
        Windows("win32shm");
        string folder = M19HostDatabase.DirectoryFor("mapped-shm"), path = Path.Combine(folder, "test.db");
        try
        {
            byte[] main, wal, shm;
            using (var db = new M19HostDatabase(engine, path, mode))
            {
                db.Exec("CREATE TABLE t1(a,b); INSERT INTO t1 VALUES(1,'one'),(2,'two'),(3,'three')");
                main = M19HostDatabase.ReadLive(path); wal = M19HostDatabase.ReadLive(path + "-wal"); shm = M19HostDatabase.ReadLive(path + "-shm");
            }
            void Restore()
            {
                File.WriteAllBytes(path, main); File.WriteAllBytes(path + "-wal", wal); File.WriteAllBytes(path + "-shm", shm);
            }
            Restore();
            using (var file = PlatformVfs.Default.Open(path + "-shm", create: false))
            using (var map = file.Map(0, shm.Length, writable: true))
            using (var db = new M19HostDatabase(engine, path, mode))
            {
                Assert.That(db.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "one", "2", "two", "3", "three" }));
                shm = M19HostDatabase.ReadLive(path + "-shm");
                db.Exec("INSERT INTO t1 VALUES(4,'four')");
                main = M19HostDatabase.ReadLive(path); wal = M19HostDatabase.ReadLive(path + "-wal");
                Assert.That(map.Bytes.Length, Is.EqualTo(shm.Length));
            }
            // The old mapping contains only the three-row commit. Recovery must
            // read the WAL even when Windows refuses to truncate mapped SHM.
            Restore();
            using (var file = PlatformVfs.Default.Open(path + "-shm", create: false))
            using (var map = file.Map(0, shm.Length, writable: true))
            using (var db = new M19HostDatabase(engine, path, mode))
            {
                Assert.That(db.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "one", "2", "two", "3", "three", "4", "four" }));
                Assert.That(db.Query("PRAGMA integrity_check"), Is.EqualTo(new[] { "ok" }));
                Assert.That(map.Bytes.Length, Is.EqualTo(shm.Length));
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void WindowsSymlinkAndNoFollowKeepTheOriginalWindowsContract(string engine, Durability mode)
    {
        Windows("symlink2");
        string folder = M19HostDatabase.DirectoryFor("symlink"), path = Path.Combine(folder, "test.db"), alias = Path.Combine(folder, "link.db");
        try
        {
            using var db = new M19HostDatabase(engine, path, mode);
            db.Exec("CREATE TABLE t1(x,y); INSERT INTO t1 VALUES(1,9999)");
            // The original rollback-mode fixture has already written these
            // rows to the main file. Preserve that state in this WAL port:
            // SQLite's Windows VFS gives a symlink its own WAL filename.
            Assert.That(db.Query("PRAGMA wal_checkpoint(TRUNCATE)"), Is.EqualTo(new[] { "0", "0", "0" }));
            try { File.CreateSymbolicLink(alias, path); }
            catch (UnauthorizedAccessException) { Assert.Ignore("The Windows account lacks the original symlink privilege prerequisite."); }
            catch (IOException error) when ((error.HResult & 0xffff) == 1314)
            { Assert.Ignore("The Windows account lacks the original symlink privilege prerequisite."); }
            Assert.That(File.Exists(path) && File.Exists(alias), Is.True);
            string[] expected = ["1", "9999"];
            Assert.That(db.Query("SELECT * FROM t1"), Is.EqualTo(expected));
            using (var peer = new M19HostDatabase(engine, alias, mode))
                Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(expected));
            foreach (string name in new[] { path, alias })
            {
                using var peer = new M19HostDatabase(engine, name, mode, noFollow: true);
                Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(expected));
            }
            File.Delete(alias);
            Assert.That(File.Exists(path), Is.True); Assert.That(File.Exists(alias), Is.False);
            Assert.That(db.Query("SELECT * FROM t1"), Is.EqualTo(expected));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void WindowsLongPathsRetainBothFullComponentsAndAllSixUriSpellings(string engine, Durability mode)
    {
        Windows("win32longpath");
        string folder = M19HostDatabase.DirectoryFor("longpath");
        string extended = @"\\?\" + folder;
        string longFolder = Path.Combine(extended, new string('X', 255), new string('Y', 255));
        string path = Path.Combine(longFolder, "test.db");
        string? vfs = engine == "native" ? "win32-longpath" : null;
        try
        {
            using (var db = new M19HostDatabase(engine, Path.Combine(folder, "test.db"), mode, nativeVfs: vfs))
            {
                db.Exec("BEGIN EXCLUSIVE; CREATE TABLE t1(x); INSERT INTO t1 VALUES(1),(2),(3),(4)");
                Assert.That(db.Query("SELECT x FROM t1 ORDER BY x"), Is.EqualTo(new[] { "1", "2", "3", "4" }));
                db.Exec("COMMIT");
            }
            Directory.CreateDirectory(longFolder);
            // Puma's Windows adapter selects extended paths automatically;
            // SQLite's optional win32-longpath VFS is selected explicitly.
            if (engine == "native")
                Assert.That(Assert.Throws<EngineException>(() => new M19HostDatabase(engine, path[4..], mode))!.Code,
                    Is.EqualTo(ResultCode.CannotOpen));
            using (var db = new M19HostDatabase(engine, engine == "puma" ? path[4..] : path, mode, nativeVfs: vfs))
            {
                db.Exec("BEGIN EXCLUSIVE; CREATE TABLE t1(x); INSERT INTO t1 VALUES(5),(6),(7),(8)");
                Assert.That(db.Query("SELECT x FROM t1 ORDER BY x"), Is.EqualTo(new[] { "5", "6", "7", "8" }));
                db.Exec("COMMIT");
            }
            string[] expected = ["5", "6", "7", "8", "9", "10", "11", "12"];
            using (var db = new M19HostDatabase(engine, path, mode, nativeVfs: vfs))
            {
                db.Exec("BEGIN EXCLUSIVE; INSERT INTO t1 VALUES(9),(10),(11),(12)");
                Assert.That(db.Query("SELECT x FROM t1 ORDER BY x"), Is.EqualTo(expected));
                db.Exec("COMMIT");
            }
            foreach (string prefix in new[] { "file:", "file:///", "file://localhost/" })
            foreach (bool forward in new[] { false, true })
            {
                string tail = forward ? path[4..].Replace('\\', '/') : path[4..];
                string uri = prefix + "%5C%5C%3F%5C" + tail;
                using var db = new M19HostDatabase(engine, uri, mode, uri: true, nativeVfs: vfs);
                Assert.That(db.Query("SELECT x FROM t1 ORDER BY x"), Is.EqualTo(expected), uri);
            }
        }
        finally { Directory.Delete(extended, true); }
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void WindowsPrivateWalReadersRetainSnapshotsAndExcludeCompetingWriters(string engine, Durability mode)
    {
        Windows("win32nolock");
        string folder = M19HostDatabase.DirectoryFor("snapshot"), path = Path.Combine(folder, "test.db");
        try
        {
            using (var db = new M19HostDatabase(engine, path, mode))
                db.Exec("CREATE TABLE t1(a,b); BEGIN; INSERT INTO t1 VALUES(1,2); COMMIT");
            using var owner = new M19HostDatabase(engine, path, mode);
            using var peer = new M19HostDatabase(engine, path, mode);
            owner.Exec("BEGIN; INSERT INTO t1 VALUES(3,4)");
            Assert.That(owner.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "2", "3", "4" }));
            Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "2" }));
            peer.Exec("BEGIN");
            Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "2" }));
            owner.Exec("COMMIT");
            Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "2" }));
            peer.Exec("ROLLBACK");
            Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "2", "3", "4" }));
            owner.Exec("BEGIN EXCLUSIVE");
            Assert.That(peer.TryExec("BEGIN EXCLUSIVE") & 255, Is.EqualTo(5));
            owner.Exec("ROLLBACK");
            if (engine == "puma")
            {
                var result = Database.TryOpen("file:" + path + "?nolock=1", new() { Uri = true });
                result.Database?.Dispose();
                Assert.That(result.Code, Is.EqualTo(ResultCode.Error));
                Assert.That(result.Error?.Message, Does.StartWith("PUMA_NOLOCK_UNSUPPORTED"));
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [Test]
    public void NativeWindowsNoLockVfsRetainsAllThreeMixedLockingCombinations()
    {
        Windows("win32nolock");
        string folder = M19HostDatabase.DirectoryFor("native-nolock"), path = Path.Combine(folder, "test.db");
        try
        {
            using (var db = new M19HostDatabase("native", path, Durability.Full, wal: false))
                db.Exec("CREATE TABLE t1(a,b); INSERT INTO t1 VALUES(1,2),(3,4)");
            foreach (var (first, second) in new (string?, string?)[] { ("win32-none", null), (null, "win32-none"), ("win32-none", "win32-none") })
            {
                using var owner = new M19HostDatabase("native", path, Durability.Full, nativeVfs: first, wal: false);
                using var peer = new M19HostDatabase("native", path, Durability.Full, nativeVfs: second, wal: false);
                owner.Exec("BEGIN EXCLUSIVE"); peer.Exec("BEGIN EXCLUSIVE");
                peer.Exec("ROLLBACK"); owner.Exec("ROLLBACK");
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void MandatoryWindowsFileLocksFailReadsAndReleaseCleanly(string engine, Durability mode)
    {
        Windows("win32lock");
        string folder = M19HostDatabase.DirectoryFor("mandatory-lock"), path = Path.Combine(folder, "test.db");
        string[] expected = ["1", "100000", "2", "50000", "3", "25000", "4", "12500"];
        try
        {
            using (var db = new M19HostDatabase(engine, path, mode))
                db.Exec("PRAGMA cache_size=10; CREATE TABLE t1(x,y); INSERT INTO t1 VALUES" +
                    "(1,randomblob(100000)),(2,randomblob(50000)),(3,randomblob(25000)),(4,randomblob(12500))");
            using (var db = new M19HostDatabase(engine, path, mode))
            using (var file = PlatformVfs.Default.Open(path, create: false))
            {
                db.Exec("PRAGMA cache_size=10; PRAGMA shrink_memory");
                Assert.That(file.TryLock(0, 1 << 20, exclusive: true), Is.True);
                try
                {
                    Assert.That(db.TryQuery("SELECT x,length(y) FROM t1 ORDER BY rowid", out _) & 255, Is.EqualTo(10));
                }
                finally { file.Unlock(0, 1 << 20); }
                Assert.That(db.Query("SELECT x,length(y) FROM t1 ORDER BY rowid"), Is.EqualTo(expected));
                Assert.That(db.Query("PRAGMA integrity_check"), Is.EqualTo(new[] { "ok" }));
            }
            string writers = Path.Combine(folder, "writers.db");
            using var owner = new M19HostDatabase(engine, writers, mode);
            using var peer = new M19HostDatabase(engine, writers, mode);
            owner.Exec("CREATE TABLE t1(x); INSERT INTO t1 VALUES(1),(2),(3); BEGIN EXCLUSIVE; INSERT INTO t1 VALUES(4)");
            Assert.That(peer.TryExec("BEGIN EXCLUSIVE; INSERT INTO t1 VALUES(5); COMMIT") & 255, Is.EqualTo(5));
            owner.Exec("COMMIT");
            Assert.That(peer.Query("SELECT * FROM t1"), Is.EqualTo(new[] { "1", "2", "3", "4" }));
        }
        finally { Directory.Delete(folder, true); }
    }
}
