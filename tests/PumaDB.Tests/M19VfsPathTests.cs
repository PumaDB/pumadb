using NUnit.Framework;
using PumaDB.Platform;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19VfsPathTests
{
    [Test]
    public void ExistenceIncludesDirectoriesAndEmptyFilesButFollowsUnixLinks()
    {
        string folder = Path.Combine(Path.GetTempPath(), "puma-vfs-exists-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        IVfs vfs = PlatformVfs.Default;
        try
        {
            string empty = Path.Combine(folder, "empty");
            File.WriteAllBytes(empty, []);
            Assert.That(vfs.Exists(folder), Is.True);
            Assert.That(vfs.Exists(empty), Is.True);
            Assert.That(vfs.Exists(Path.Combine(folder, "missing")), Is.False);
            Assert.Throws<ArgumentException>(() => vfs.Exists("invalid\0path"));
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
            {
                string link = Path.Combine(folder, "link");
                File.CreateSymbolicLink(link, empty);
                Assert.That(vfs.Exists(link), Is.True);
                File.Delete(empty);
                Assert.That(vfs.Exists(link), Is.False, "A dangling link does not name an existing target");
            }
        }
        finally { Directory.Delete(folder, true); }
    }
}
