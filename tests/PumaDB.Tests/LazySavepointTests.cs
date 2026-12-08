using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class LazySavepointTests
{
    [Test]
    public void SavepointCreationCostDoesNotGrowWithTheDirtyTransaction()
    {
        using var undo = new UndoStore(new MemoryVfs(), "/lazy-savepoint", 512, 8 * 1024 * 1024);
        byte[] page = new byte[512];
        for (uint i = 1; i <= 4096; i++) { page[0] = (byte)i; undo.Write(i, page); }
        for (int i = 0; i < 10; i++) { var warmup = undo.Capture(); undo.ReleaseSnapshot(warmup); }
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) { var saved = undo.Capture(); undo.ReleaseSnapshot(saved); }
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - start, Is.LessThan(32_000),
            "An unchanged savepoint must not allocate a copy of thousands of dirty-page entries.");
        Assert.That(undo.Count, Is.EqualTo(4096));
    }

    [TestCase(0), TestCase(4096)]
    public void RestoringAnOlderSnapshotKeepsAnUnmodifiedLaterSnapshotIndependent(int memoryLimit)
    {
        using var undo = new UndoStore(new MemoryVfs(), "/lazy-restore", 512, memoryLimit);
        byte[] page = new byte[512]; page[0] = 1; undo.Write(1, page);
        var old = undo.Capture();
        page[0] = 2; undo.Write(1, page); undo.Write(2, page);
        var later = undo.Capture();
        undo.Restore(old);
        Assert.That(undo.Read(1, page), Is.True); Assert.That(page[0], Is.EqualTo(1));
        Assert.That(undo.Read(2, page), Is.False);
        undo.ReleaseSnapshot(old);
        undo.Restore(later);
        Assert.That(undo.Read(1, page), Is.True); Assert.That(page[0], Is.EqualTo(2));
        Assert.That(undo.Read(2, page), Is.True); Assert.That(page[0], Is.EqualTo(2));
        undo.ReleaseSnapshot(later);
        page[0] = 3; undo.Write(1, page);
        Assert.That(undo.Read(1, page), Is.True); Assert.That(page[0], Is.EqualTo(3));
    }
}
