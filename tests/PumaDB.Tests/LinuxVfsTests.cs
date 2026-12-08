using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class LinuxVfsTests
{
    [SetUp]
    public void RequireLinux()
    {
        if (!OperatingSystem.IsLinux()) Assert.Ignore("Linux adapter qualification.");
    }

    [Test]
    public void FixedAbiCarriesLargeFileOffsetsAndInodeIdentity()
    {
        Assert.That(Marshal.SizeOf<LinuxNative.Stat>(), Is.EqualTo(32));
        Assert.That(Marshal.SizeOf<LinuxNative.Flock>(), Is.EqualTo(24));
        Assert.That(PlatformVfs.Default, Is.TypeOf<LinuxVfs>());
        string path = Path.Combine(Path.GetTempPath(), "puma-linux-" + Guid.NewGuid().ToString("N"));
        try
        {
            using IVfsFile file = PlatformVfs.Default.Open(path);
            const long offset = (1L << 32) + 37;
            file.WriteGathered(offset, [1, 2, 3], [4, 5]);
            Assert.That(file.Length, Is.EqualTo(offset + 5));
            Span<byte> read = stackalloc byte[8];
            Assert.That(file.Read(offset, read), Is.EqualTo(5));
            Assert.That(read.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3, 4, 5, 0, 0, 0 }));
            using (IVfsMapping map = file.Map(offset + 1, 3, true))
            { Assert.That(map.Bytes.ToArray(), Is.EqualTo(new byte[] { 2, 3, 4 })); map.Bytes[1] = 9; map.Barrier(); }
            file.Sync(); file.Sync(true);
            Assert.That(file.HasMoved, Is.False);
            File.Move(path, path + ".old");
            using (IVfsFile replacement = PlatformVfs.Default.Open(path)) replacement.Write(0, [6]);
            Assert.That(file.HasMoved, Is.True);
            Assert.That(file.Read(offset + 2, read[..1]), Is.EqualTo(1));
            Assert.That(read[0], Is.EqualTo(9));
        }
        finally { File.Delete(path); File.Delete(path + ".old"); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void LongUnicodeSymlinkUsesCanonicalWalSidecarsAndReopens(Durability durability)
    {
        string root = Path.Combine(Path.GetTempPath(), "puma-linux-path-" + Guid.NewGuid().ToString("N"));
        string folder = root;
        for (int i = 0; i < 12; i++) folder = Path.Combine(folder, new string('a', 100) + i);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "日本語-Δ.db"), alias = Path.Combine(root, "alias.db");
        var options = new DatabaseOptions { Storage = new() { Durability = durability, AutoCheckpointPages = 0, CheckpointOnClose = false } };
        try
        {
            using (var seed = Database.Open(path, options)) seed.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY, v TEXT); INSERT INTO t VALUES(1,'before')");
            File.CreateSymbolicLink(alias, path);
            using (IVfsFile file = PlatformVfs.Default.Open(alias)) Assert.That(file.Path, Is.EqualTo(path));
            using (var db = Database.Open(alias, options)) db.Execute("UPDATE t SET v='after' WHERE id=1");
            Assert.That(File.Exists(alias + "-wal"), Is.False);
            Assert.That(File.Exists(path + "-wal"), Is.True);
            using var reopened = Database.Open(path, options);
            using var query = reopened.Prepare("SELECT v FROM t WHERE id=1").Statement!;
            Assert.That(query.Step(), Is.EqualTo(ResultCode.Row));
            Assert.That(query.GetText(0), Is.EqualTo("after"));
        }
        finally { Directory.Delete(root, true); }
    }
}
