using NUnit.Framework;
using PumaDB.Storage;
using PumaDB.Memory;
using System.Runtime.InteropServices;

namespace PumaDB.Tests;

[TestFixture]
public sealed class CacheContentVersionTests
{
    [Test]
    public void ResidentArraySlicesPreserveOffsetsAndReleaseRetiredStorage()
    {
        byte[] first = Enumerable.Range(0, 40).Select(i => (byte)i).ToArray();
        var resident = new ResidentPage(7, first.AsMemory(3, 17));
        Assert.That(resident.Span.ToArray(), Is.EqualTo(first.AsSpan(3, 17).ToArray()));
        Assert.That(resident.Memory.Length, Is.EqualTo(17));
        PageReference reference = new(resident);
        Assert.That(reference.TryGetSpan(out var span), Is.True);
        Assert.That(span.Length, Is.EqualTo(17));
        resident.ContentVersion++;
        resident.Memory = first.AsMemory(19, 9);
        Assert.That(reference.TryGetSpan(out _), Is.False);
        Assert.That(resident.Span.ToArray(), Is.EqualTo(first.AsSpan(19, 9).ToArray()));
        resident.Retired = true;
        resident.Memory = default;
        Assert.That(resident.Span.IsEmpty, Is.True);
        Assert.That(resident.Memory.IsEmpty, Is.True);
    }

    private static void Load(uint page, Memory<byte> bytes) => bytes.Span.Fill((byte)page);

    [TestCase(false), TestCase(true)]
    public void RetiredMetadataDropsItsBufferOnlyAfterTheFinalPin(bool pinned)
    {
        var budget = new ResourceBudget(512);
        using BufferLease buffer = BufferLease.Rent(512, budget);
        buffer.Span.Fill(27);
        var entry = new PageCache.Entry(1, buffer) { Pins = pinned ? 1 : 0 };
        PageReference reference = new(entry);
        entry.Retired = true;
        entry.DisposeRetiredBufferIfUnpinned();
        Assert.That(reference.TryGetSpan(out _), Is.False);
        if (pinned)
        {
            Assert.That(entry.Memory.Span[0], Is.EqualTo(27));
            Assert.That(budget.UsedBytes, Is.EqualTo(512));
            entry.Release();
        }
        Assert.That(entry.Memory.IsEmpty, Is.True);
        Assert.That(budget.UsedBytes, Is.Zero);
        entry.DisposeRetiredBufferIfUnpinned();
        Assert.That(budget.UsedBytes, Is.Zero, "Retirement and final release may both observe zero pins.");
    }

    [Test]
    public void BorrowedSpansRejectExpiredRecycledAndReplacedImages()
    {
        using var cache = new PageCache(512, 1);
        PageReference first = cache.Reference(1, Load);
        Assert.That(first.TryGetSpan(out ReadOnlySpan<byte> bytes), Is.True);
        byte[] owned = bytes.ToArray();
        cache.Expire(1);
        Assert.That(first.TryGetSpan(out bytes), Is.False);
        Assert.That(bytes.IsEmpty, Is.True);
        PageReference reloaded = cache.Reference(1, (_, data) => data.Span.Fill(7));
        Assert.That(reloaded.TryGetSpan(out bytes), Is.True);
        Assert.That(bytes[0], Is.EqualTo(7));
        Assert.That(first.TryGetSpan(out _), Is.False);
        _ = cache.Reference(2, Load); // The single cache slot is recycled.
        Assert.That(reloaded.TryGetSpan(out bytes), Is.False);
        Assert.That(bytes.IsEmpty, Is.True);
        PageReference current = cache.Reference(1, Load);
        Assert.That(cache.TryStoreExisting(1, new byte[512]), Is.True);
        Assert.That(current.TryGetSpan(out bytes), Is.False);
        Assert.That(bytes.IsEmpty, Is.True);
        Assert.That(owned.All(value => value == 1), Is.True);
        PageReference empty = default;
        Assert.That(empty.TryGetSpan(out bytes), Is.False);
        Assert.That(bytes.IsEmpty, Is.True);
    }

    [Test]
    public void StaleCopiesReuseBuffersButNeverPublishOldBytesOrLayoutProofs()
    {
        using var cache = new PageCache(512, 1);
        ArraySegment<byte> originalArray;
        using (var page = cache.Get(1, Load)) MemoryMarshal.TryGetArray(page.Memory, out originalArray);
        PageReference reference = cache.RememberBtreeLayout(1, 1, 512);
        cache.Expire(1);
        Assert.That(reference.IsCurrent, Is.False);
        Assert.That(cache.RememberBtreeLayout(1, 1, 512).IsCurrent, Is.False);
        Assert.That(cache.TryCopy(1, new byte[512]), Is.False);
        Assert.That(cache.UsedBytes, Is.EqualTo(512));
        using (var fresh = cache.Get(1, (_, bytes) => bytes.Span.Fill(8)))
        {
            MemoryMarshal.TryGetArray(fresh.Memory, out ArraySegment<byte> reloadedArray);
            Assert.That(reloadedArray.Array, Is.SameAs(originalArray.Array));
            Assert.That(fresh.Span[0], Is.EqualTo(8));
        }
        cache.Expire(1);
        byte[] committed = new byte[512]; committed.AsSpan().Fill(9);
        Assert.That(cache.KeepOrStore(1, committed), Is.True);
        using var current = cache.Get(1, (_, _) => throw new AssertionException("Commit must refresh the copy."));
        Assert.That(current.Span[0], Is.EqualTo(9));
        cache.Expire(1);
        Assert.That(current.Span[0], Is.EqualTo(9), "Expiration must retire pinned bytes without overwriting them.");
    }

    [Test]
    public void FailedStaleReloadDiscardsPartialBytesAndTheirValidation()
    {
        using var cache = new PageCache(512, 1);
        using (cache.Get(1, Load)) { }
        PageReference before = cache.RememberBtreeLayout(1, 1, 512);
        cache.Expire(1);
        Assert.Throws<IOException>(() => cache.Get(1, (_, bytes) =>
        { bytes.Span.Fill(99); throw new IOException("partial reload"); }));
        Assert.That(before.IsCurrent, Is.False);
        Assert.That(cache.UsedBytes, Is.Zero);
        using var recovered = cache.Get(1, Load);
        Assert.That(recovered.Span[0], Is.EqualTo(1));
    }

    [Test]
    public void RecyclingAStaleBufferPublishesOneFreshLoad()
    {
        using var cache = new PageCache(512, 1);
        using (cache.Get(1, Load)) { }
        cache.Expire(1); int loads = 0;
        using (cache.Get(2, (page, bytes) => { loads++; Load(page, bytes); })) { }
        PageReference fresh = cache.Reference(2, (_, _) => throw new AssertionException("Recycled bytes are current."));
        Assert.That(fresh.Span[0], Is.EqualTo(2));
        Assert.That(loads, Is.EqualTo(1));
        Assert.That(cache.TryCopy(2, new byte[512]), Is.True);
    }

    [Test]
    public void HitsAndRetainedCommitBytesKeepTheirVersion()
    {
        using var cache = new PageCache(512, 2);
        using var first = cache.Get(1, Load);
        using var again = cache.Get(1, Load);
        Assert.That(again.ContentVersion, Is.EqualTo(first.ContentVersion));
        cache.KeepOrStore(1, first.Span);
        using var committed = cache.Get(1, Load);
        Assert.That(committed.ContentVersion, Is.EqualTo(first.ContentVersion));
    }

    [Test]
    public void RecycledAndReloadedBytesNeverReuseAnOldVersion()
    {
        using var cache = new PageCache(512, 1);
        ulong one, two, reloaded;
        using (var page = cache.Get(1, Load)) one = page.ContentVersion;
        using (var page = cache.Get(2, Load)) two = page.ContentVersion;
        using (var page = cache.Get(1, Load)) reloaded = page.ContentVersion;
        Assert.That(new[] { one, two, reloaded }.Distinct().Count(), Is.EqualTo(3));
        cache.Clear();
        using var afterClear = cache.Get(1, Load);
        Assert.That(afterClear.ContentVersion, Is.GreaterThan(reloaded));
    }

    [Test]
    public void StoresInvalidateVersionsWithoutChangingPinnedOldBytes()
    {
        using var cache = new PageCache(512, 2);
        byte[] data = new byte[512];
        using var original = cache.Get(1, Load);
        ulong old = original.ContentVersion;
        Array.Fill(data, (byte)9);
        Assert.That(cache.Store(1, data), Is.True);
        using (var current = cache.Get(1, Load))
        {
            Assert.That(current.ContentVersion, Is.Not.EqualTo(old));
            Assert.That(current.Span[0], Is.EqualTo(9));
        }
        Assert.That(original.ContentVersion, Is.EqualTo(old));
        Assert.That(original.Span[0], Is.EqualTo(1));
        ulong beforeUpdate;
        using (var current = cache.Get(1, Load)) beforeUpdate = current.ContentVersion;
        Array.Fill(data, (byte)10);
        Assert.That(cache.TryStoreExisting(1, data), Is.True);
        using var updated = cache.Get(1, Load);
        Assert.That(updated.ContentVersion, Is.Not.EqualTo(beforeUpdate));
        Assert.That(updated.Span[0], Is.EqualTo(10));
    }

    [Test]
    public void FailedLoadsPublishNoReusableValidationIdentity()
    {
        using var cache = new PageCache(512, 1);
        ulong version;
        using (var page = cache.Get(1, Load)) version = page.ContentVersion;
        Assert.Throws<IOException>(() => cache.Get(2, (_, memory) =>
        {
            memory.Span.Fill(99);
            throw new IOException("incomplete load");
        }));
        var recovered = cache.Get(1, Load);
        Assert.That(recovered.ContentVersion, Is.Not.EqualTo(version));
        Assert.That(recovered.Span[0], Is.EqualTo(1));
        recovered.Dispose();
        Assert.Throws<ObjectDisposedException>(() => _ = recovered.ContentVersion);
    }
}
