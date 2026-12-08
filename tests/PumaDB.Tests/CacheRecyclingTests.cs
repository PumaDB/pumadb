using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Memory;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class CacheRecyclingTests
{
    [Test]
    public void EvictionReusesUnpinnedStorageAndOnlyAllocatesThePublicReadLease()
    {
        using var cache = new PageCache(512, 1);
        var first = cache.Get(1, Load);
        MemoryMarshal.TryGetArray(first.Memory, out var original);
        first.Dispose();
        for (uint page = 2; page <= 101; page++) using (cache.Get(page, Load)) { }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (uint page = 102; page <= 1101; page++) using (cache.Get(page, Load)) { }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.That(allocated, Is.LessThanOrEqualTo(32_000));
        using var current = cache.Get(1101, NoLoad);
        MemoryMarshal.TryGetArray(current.Memory, out var recycled);
        Assert.That(recycled.Array, Is.SameAs(original.Array));
        Assert.That(current.Span.ToArray(), Is.All.EqualTo(unchecked((byte)1101)));
        Assert.That(current.PageNumber, Is.EqualTo(1101));
        Assert.That(cache.UsedBytes, Is.EqualTo(512));
        Assert.That(cache.TryCopy(1, new byte[512]), Is.False);
        Assert.Throws<ObjectDisposedException>(() => _ = first.PageNumber);
    }

    [Test]
    public void RecycledStoreKeepsTheBudgetAndPerformsNoOwnerAllocations()
    {
        using var cache = new PageCache(512, 1);
        byte[] content = new byte[512];
        Array.Fill(content, (byte)19);
        Assert.That(cache.Store(1, content), Is.True);
        for (uint page = 2; page <= 101; page++) cache.Store(page, content);
        long before = GC.GetAllocatedBytesForCurrentThread();
        bool stored = true;
        for (uint page = 102; page <= 1101; page++) stored &= cache.Store(page, content);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(stored, Is.True);
        Assert.That(allocated, Is.Zero);
        using var current = cache.Get(1101, NoLoad);
        Assert.That(current.Span.ToArray(), Is.All.EqualTo(19));
        Assert.That(cache.UsedBytes, Is.EqualTo(512));
    }

    [Test]
    public void RecyclingSkipsPinnedPagesAndRetainsTheirIdentityAndBytes()
    {
        using var cache = new PageCache(512, 2);
        using var pinned = cache.Get(1, Load);
        byte[]? recyclable;
        using (var other = cache.Get(2, Load))
        {
            MemoryMarshal.TryGetArray(other.Memory, out var segment);
            recyclable = segment.Array;
        }
        using var replacement = cache.Get(3, Load);
        MemoryMarshal.TryGetArray(replacement.Memory, out var recycled);
        Assert.That(recycled.Array, Is.SameAs(recyclable));
        Assert.That(pinned.PageNumber, Is.EqualTo(1));
        Assert.That(pinned.Span.ToArray(), Is.All.EqualTo(1));
        Assert.That(replacement.PageNumber, Is.EqualTo(3));
        Assert.That(replacement.Span.ToArray(), Is.All.EqualTo(3));
        Assert.That(cache.UsedBytes, Is.EqualTo(1024));
    }

    [TestCase(false), TestCase(true)]
    public void FailedCompletePageLoadDoesNotPublishPartialBytesOrKeepItsBudget(bool recycle)
    {
        using var cache = new PageCache(512, 1);
        if (recycle) using (cache.Get(1, Load)) { }
        Assert.Throws<IOException>(() => cache.Get(2, static (_, memory) =>
        {
            memory.Span[..17].Fill(99);
            throw new IOException("Injected page load failure.");
        }));
        Assert.That(cache.UsedBytes, Is.Zero);
        byte[] copy = new byte[512];
        Assert.That(cache.TryCopy(1, copy), Is.False);
        Assert.That(cache.TryCopy(2, copy), Is.False);
        using var recovered = cache.Get(3, Load);
        Assert.That(recovered.Span.ToArray(), Is.All.EqualTo(3));
        Assert.That(cache.UsedBytes, Is.EqualTo(512));
    }

    [Test]
    public void DelayedZeroPinCleanupRechecksPinsAfterTheEntryIsRetired()
    {
        var budget = new ResourceBudget(512);
        using var buffer = BufferLease.Rent(512, budget);
        buffer.Span.Fill(31);
        var entry = new PageCache.Entry(1, buffer) { Pins = 1 };
        // The old release reaches zero, then pauses before retirement cleanup.
        Assert.That(Interlocked.Decrement(ref entry.Pins), Is.Zero);
        // The serialized cache owner repins this resident entry, then retires it.
        Assert.That(Interlocked.Increment(ref entry.Pins), Is.EqualTo(1));
        Volatile.Write(ref entry.Retired, true);
        entry.DisposeRetiredBufferIfUnpinned();
        Assert.That(budget.UsedBytes, Is.EqualTo(512));
        Assert.That(buffer.Span[0], Is.EqualTo(31));
        entry.Release();
        Assert.That(budget.UsedBytes, Is.Zero);
        Assert.Throws<ObjectDisposedException>(() => _ = buffer.Memory);
    }

    [Test]
    public void ConcurrentOldLeaseReleasePreservesARepinnedThenRetiredVersion()
    {
        using var cache = new PageCache(512, 1);
        for (int iteration = 0; iteration < 256; iteration++)
        {
            var old = cache.Get(1, Load);
            Task release = Task.Run(old.Dispose);
            using (var current = cache.Get(1, NoLoad))
            {
                cache.Invalidate(1);
                release.GetAwaiter().GetResult();
                Assert.That(current.Span[0], Is.EqualTo(1));
                Assert.That(cache.UsedBytes, Is.EqualTo(512));
            }
            Assert.That(cache.UsedBytes, Is.Zero);
        }
    }

    private static void Load(uint page, Memory<byte> memory) => memory.Span.Fill(unchecked((byte)page));
    private static void NoLoad(uint _, Memory<byte> __) => throw new AssertionException("Unexpected page reload.");
}
