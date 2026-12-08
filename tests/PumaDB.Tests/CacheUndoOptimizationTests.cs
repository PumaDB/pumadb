using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class CacheUndoOptimizationTests
{
    [Test]
    public void CacheLeaseRetirementAndConcurrentDisposeReleaseExactlyOnePin()
    {
        using var cache = new PageCache(512, 1);
        var lease = cache.Get(1, static (_, memory) => memory.Span.Fill(11));
        var otherLease = cache.Get(1, static (_, _) => throw new AssertionException("Unexpected reload"));
        cache.Invalidate(1);
        Parallel.For(0, 1000, _ => lease.Dispose());
        Assert.That(cache.UsedBytes, Is.EqualTo(512));
        Assert.That(otherLease.Span[0], Is.EqualTo(11));
        Assert.That(Assert.Throws<EngineException>(() => cache.Get(2, static (_, _) => { }))!.Code,
            Is.EqualTo(ResultCode.NoMemory));
        otherLease.Dispose();
        Assert.That(cache.UsedBytes, Is.Zero);
        Assert.Throws<ObjectDisposedException>(() => _ = lease.Memory);
        Assert.Throws<ObjectDisposedException>(() => _ = lease.PageNumber);
    }

    [Test]
    public void StorePreservesPinnedVersionsAndSkipsInsertionWhenBudgetIsPinned()
    {
        using var cache = new PageCache(512, 1);
        using var old = cache.Get(1, static (_, memory) => memory.Span.Fill(11));
        byte[] replacement = Enumerable.Repeat((byte)22, 512).ToArray();
        Assert.That(cache.Store(1, replacement), Is.False);
        Assert.That(old.Span[0], Is.EqualTo(11));
        Assert.That(cache.TryCopy(1, new byte[512]), Is.False);
        old.Dispose();
        Assert.That(cache.Store(1, replacement), Is.True);
        using var current = cache.Get(1, static (_, _) => throw new AssertionException("Unexpected reload"));
        Assert.That(current.Span[0], Is.EqualTo(22));
    }

    [Test]
    public void StoreAndCopyPreserveLruOrderAndReuseUnpinnedBuffer()
    {
        using var cache = new PageCache(512, 2);
        using (cache.Get(1, static (_, memory) => memory.Span.Fill(1))) { }
        using (cache.Get(2, static (_, memory) => memory.Span.Fill(2))) { }
        byte[] copy = new byte[512];
        Assert.That(cache.TryCopy(1, copy), Is.True);
        Assert.That(copy[0], Is.EqualTo(1));
        using (cache.Get(3, static (_, memory) => memory.Span.Fill(3))) { }
        Assert.That(cache.TryCopy(2, copy), Is.False);
        Array.Fill(copy, (byte)9);
        Assert.That(cache.Store(1, copy), Is.True);
        using var read = cache.Get(1, static (_, _) => throw new AssertionException("Unexpected reload"));
        Assert.That(read.Span[0], Is.EqualTo(9));
        Assert.That(cache.UsedBytes, Is.EqualTo(1024));
    }

    [Test]
    public void LruEvictsOldestUnpinnedEntryAcrossMiddleTailAndHeadRemoval()
    {
        using var cache = new PageCache(512, 3);
        using var pinned = cache.Get(1, Load);
        using (cache.Get(2, Load)) { }
        using (cache.Get(3, Load)) { }
        using (cache.Get(2, Load)) { }
        using (cache.Get(4, Load)) { } // Page 1 is oldest but pinned; page 3 is evicted.
        byte[] copy = new byte[512];
        Assert.That(cache.TryCopy(3, copy), Is.False);
        cache.Invalidate(2); // Remove the middle entry.
        using (cache.Get(5, Load)) { }
        cache.Invalidate(1); // Retire the pinned tail without returning its bytes.
        using (cache.Get(6, Load)) { } // The retired pin still forces page 4's eviction.
        Assert.That(cache.TryCopy(4, copy), Is.False);
        Assert.That(pinned.Span[0], Is.EqualTo(1));
        Assert.That(cache.UsedBytes, Is.EqualTo(1536));
        pinned.Dispose(); cache.Clear();
        Assert.That(cache.UsedBytes, Is.Zero);
        using var only = cache.Get(7, Load);
        Assert.That(only.Span[0], Is.EqualTo(7));
        static void Load(uint page, Memory<byte> memory) => memory.Span.Fill((byte)page);
    }

    [Test]
    public void CacheHitsOnlyAllocateOneSmallLease()
    {
        using var cache = new PageCache(512, 1);
        using (cache.Get(1, static (_, _) => { })) { }
        // Warm the same call site; the timer/allocation assertions stay outside the hot loop.
        for (int i = 0; i < 100; i++) using (cache.Get(1, NoLoad)) { }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) using (cache.Get(1, NoLoad)) { }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.LessThanOrEqualTo(32_000));
        static void NoLoad(uint _, Memory<byte> __) => throw new AssertionException("Unexpected reload");
    }

    [Test]
    public void RewritingCurrentVersionStaysWithinOnePageBudgetWithoutIoOrAllocations()
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/db", 512, 512);
        byte[] page = new byte[512];
        undo.Write(1, page);
        Assert.That(undo.TryGetMemory(1, out var first), Is.True);
        Assert.That(MemoryMarshal.TryGetArray(first, out var firstArray), Is.True);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { page[0] = (byte)i; undo.Write(1, page); }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero);
        Assert.That(undo.TryGetMemory(1, out var current), Is.True);
        MemoryMarshal.TryGetArray(current, out var currentArray);
        Assert.That(currentArray.Array, Is.SameAs(firstArray.Array));
        Assert.That(current.Span[0], Is.EqualTo(unchecked((byte)999)));
        Assert.That(undo.HasSpilled, Is.False);
        Assert.That(fs.Operations, Is.Empty);
    }

    [Test]
    public void NestedSnapshotsKeepBeforeImagesAndReleaseAllowsBoundedSlotReuse()
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/db", 512, 1536);
        byte[] page = new byte[512];
        page[0] = 1; undo.Write(1, page);
        var outer = undo.Capture();
        page[0] = 2; undo.Write(1, page);
        var inner = undo.Capture();
        page[0] = 3; undo.Write(1, page);
        undo.Restore(inner); AssertPage(undo, 1, 2);
        undo.ReleaseSnapshot(inner);
        for (int i = 0; i < 100; i++)
        {
            var snapshot = undo.Capture();
            page[0] = 4; undo.Write(1, page);
            undo.Restore(snapshot); undo.ReleaseSnapshot(snapshot);
            AssertPage(undo, 1, 2);
        }
        undo.Restore(outer); undo.ReleaseSnapshot(outer);
        AssertPage(undo, 1, 1);
        page[0] = 9; undo.Write(1, page); AssertPage(undo, 1, 9);
        Assert.That(undo.HasSpilled, Is.False);
        Assert.That(fs.Operations, Is.Empty);
    }

    [Test]
    public void TruncationReclaimsUncapturedBuffersAndCapturesProtectRemovedPages()
    {
        using var undo = new UndoStore(new MemoryVfs(), "/db", 512, 1024);
        byte[] page = new byte[512]; page[0] = 1;
        undo.Write(1, page); page[0] = 2; undo.Write(2, page);
        var snapshot = undo.Capture();
        undo.TruncateImage(1);
        undo.Restore(snapshot); AssertPage(undo, 2, 2);
        undo.ReleaseSnapshot(snapshot); undo.TruncateImage(1);
        page[0] = 3; undo.Write(3, page);
        Assert.That(undo.HasSpilled, Is.False);
        Span<uint> pages = stackalloc uint[undo.Count];
        Assert.That(undo.CopyPages(pages), Is.EqualTo(2));
        Assert.That(pages.ToArray(), Is.EquivalentTo(new uint[] { 1, 3 }));
        AssertPage(undo, 3, 3);
    }

    [Test]
    public void FailedSpillRetainsSnapshotsThenSuccessfulRetryMigratesAndDeletesPrivateFile()
    {
        var fs = new MemoryVfs();
        var undo = new UndoStore(fs, "/db", 512, 512);
        byte[] page = new byte[512]; page[0] = 1;
        undo.Write(1, page); var snapshot = undo.Capture();
        fs.EnqueueFault(new(VfsOperationKind.Write, VfsFaultKind.TornWrite, ByteCount: 20));
        page[0] = 2;
        Assert.Throws<VfsException>(() => undo.Write(1, page));
        Assert.That(undo.HasSpilled, Is.False); AssertPage(undo, 1, 1);
        undo.Write(1, page);
        Assert.That(undo.HasSpilled, Is.True);
        Assert.That(undo.TryGetMemory(1, out _), Is.True); AssertPage(undo, 1, 2);
        undo.Restore(snapshot); AssertPage(undo, 1, 1); undo.ReleaseSnapshot(snapshot);
        string spillPath = fs.Operations.Last(x => x.Kind == VfsOperationKind.Open).Path;
        Assert.That(spillPath, Does.StartWith(System.IO.Path.GetFullPath("/db-puma-undo-")));
        Assert.That(fs.Exists(spillPath), Is.True);
        undo.Dispose(); undo.Dispose();
        Assert.That(fs.Exists(spillPath), Is.False);
    }

    [TestCase(0), TestCase(1536), TestCase(524288)]
    public void RandomizedVersionOwnershipMatchesIndependentSnapshotModel(int memoryLimit)
    {
        using var undo = new UndoStore(new MemoryVfs(), "/db", 512, memoryLimit);
        var expected = new Dictionary<uint, byte>();
        var snapshots = new List<(Dictionary<uint, long> Actual, Dictionary<uint, byte> Expected)>();
        var random = new Random(2749);
        byte[] page = new byte[512];
        for (int step = 0; step < 300; step++)
        {
            switch (random.Next(6))
            {
                case 0:
                    snapshots.Add((undo.Capture(), new(expected)));
                    break;
                case 1 when snapshots.Count != 0:
                    var snapshot = snapshots[random.Next(snapshots.Count)];
                    undo.Restore(snapshot.Actual); expected = new(snapshot.Expected);
                    break;
                case 2 when snapshots.Count != 0:
                    int index = random.Next(snapshots.Count);
                    undo.ReleaseSnapshot(snapshots[index].Actual); snapshots.RemoveAt(index);
                    break;
                case 3:
                    uint size = (uint)random.Next(1, 7);
                    undo.TruncateImage(size);
                    foreach (uint key in expected.Keys.Where(key => key > size).ToArray()) expected.Remove(key);
                    break;
                default:
                    uint number = (uint)random.Next(1, 7);
                    byte value = (byte)random.Next(256);
                    Array.Fill(page, value); undo.Write(number, page); expected[number] = value;
                    break;
            }
            Assert.That(undo.Count, Is.EqualTo(expected.Count), $"Step {step}");
            for (uint number = 1; number <= 6; number++)
            {
                bool exists = expected.TryGetValue(number, out byte value);
                Assert.That(undo.Read(number, page), Is.EqualTo(exists), $"Step {step}, page {number}");
                if (exists) Assert.That(page.All(item => item == value), Is.True, $"Step {step}, page {number}");
            }
        }
    }

    private static void AssertPage(UndoStore undo, uint number, byte first)
    {
        byte[] bytes = new byte[512];
        Assert.That(undo.Read(number, bytes), Is.True);
        Assert.That(bytes[0], Is.EqualTo(first));
    }
}
