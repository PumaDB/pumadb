using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19NoFollowTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void NoFollowRejectsFileParentAndDanglingLinksAndAppliesToAttach(Durability mode)
    {
        if (OperatingSystem.IsWindows()) Assert.Ignore("SQLite's Windows VFS ignores NOFOLLOW; this is the Unix rejection contract.");
        string owned = StorageTests.NewDirectory();
        try
        {
            string path;
            using (var seed = Database.Open(Path.Combine(owned, "real.db")))
            {
                seed.Execute("CREATE TABLE t(x); INSERT INTO t VALUES(42)");
                path = seed.GetDatabases().Single(d => d.Schema == "main").Filename;
            }
            // Get the real pathname: a host temporary directory may itself
            // be reached through /var -> /private/var on macOS.
            string directory = Path.GetDirectoryName(path)!;
            string alias = Path.Combine(directory, "alias.db");
            string parent = Path.Combine(directory, "alias-dir");
            string dangling = Path.Combine(directory, "dangling.db");
            string target = Path.Combine(directory, "must-not-exist.db");
            File.CreateSymbolicLink(alias, "real.db");
            Directory.CreateSymbolicLink(parent, directory);
            File.CreateSymbolicLink(dangling, target);
            var options = new DatabaseOptions { Uri = true, Storage = new()
                { Durability = mode, NoFollowLinks = true } };
            foreach (string name in new[] { alias, Path.Combine(parent, "real.db"),
                parent + "/../real.db", dangling, "file:" + alias + "?mode=rw" })
            {
                OpenResult result = Database.TryOpen(name, options);
                result.Database?.Dispose();
                Assert.That(result.Code, Is.EqualTo(ResultCode.CannotOpenSymlink), name);
            }
            Assert.That(File.Exists(target), Is.False, "A rejected dangling link must not create its target");
            using (var db = Database.Open(path, options))
            {
                Assert.That(db.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
                Assert.That((int)db.TryExecute("ATTACH '" + alias.Replace("'", "''") + "' AS aux") & 255,
                    Is.EqualTo((int)ResultCode.CannotOpen));
                Assert.That(db.LastError?.Message, Is.EqualTo("unable to open database: " + alias));
                Assert.That(db.LastError?.Code, Is.EqualTo(ResultCode.CannotOpenSymlink));
                if (OperatingSystem.IsMacOS()) Assert.That(db.LastError?.NativeError, Is.EqualTo(62));
                Assert.That(db.GetDatabases().Any(d => d.Schema == "aux"), Is.False);
                db.Execute("CREATE TEMP TABLE tt(x); INSERT INTO tt VALUES(1)");
                Assert.That(db.Query("SELECT x FROM tt")[0][0].Integer, Is.EqualTo(1));
            }
            using var following = Database.Open(alias);
            Assert.That(following.GetDatabases().Single(d => d.Schema == "main").Filename, Is.EqualTo(path));
            Assert.That(following.Query("SELECT x FROM t")[0][0].Integer, Is.EqualTo(42));
        }
        finally { Directory.Delete(owned, true); }
    }

    [Test]
    public void VirtualMemoryPathsHaveNoLinksAndUnqualifiedCustomVfsRejectsTheFlag()
    {
        var memory = new MemoryVfs();
        using (var db = Database.Open("/no-links.db", new() { Vfs = memory, Storage = new() { NoFollowLinks = true } }))
            db.Execute("CREATE TABLE t(x);INSERT INTO t VALUES(1)");
        var result = Database.TryOpen("/no-links.db", new() { Vfs = new OrdinaryVfs(memory), Storage = new() { NoFollowLinks = true } });
        result.Database?.Dispose();
        Assert.That(result.Code, Is.EqualTo(ResultCode.CannotOpen));
    }

    private sealed class OrdinaryVfs(IVfs inner) : IVfs
    {
        public IVfsFile Open(string path, bool readOnly = false, bool create = true) => inner.Open(path, readOnly, create);
        public bool Exists(string path) => inner.Exists(path);
        public void Delete(string path) => inner.Delete(path);
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities => inner.Capabilities;
    }
}
