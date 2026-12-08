using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PageCacheHashTests
{
    [Test]
    public void CollidingPagesSurviveGrowthRetirementAndRecycling()
    {
        using var cache = new PageCache(512, 768);
        uint[] pages = Enumerable.Range(0, 600).Select(i => (uint)(7 + 4096 * i)).ToArray();
        // These pages collide even after growing from 256 to 512 to 1024 buckets.
        foreach (uint page in pages) using (var lease = cache.Get(page, Load)) AssertPage(lease.Span, page);
        using (var old = cache.Get(pages[20], Load))
        {
            var replacement = new byte[512]; BinaryPrimitives.WriteUInt32BigEndian(replacement, 123456);
            Assert.That(cache.Store(pages[20], replacement), Is.True);
            AssertPage(old.Span, pages[20]);
            using (var current = cache.Get(pages[20], Load)) AssertPage(current.Span, 123456);
            // Remove entries at different chain positions, then refill them.
            foreach (int at in new[] { 0, 299, 599 })
            {
                cache.Invalidate(pages[at]); Assert.That(cache.VersionOf(pages[at]), Is.Zero);
                using var current = cache.Get(pages[at], Load); AssertPage(current.Span, pages[at]);
            }
            // Exceed capacity repeatedly. Neither recycling nor a hash collision
            // may expose an old entry under its previous page number.
            for (int i = 600; i < 3000; i++)
            {
                uint page = (uint)(7 + 4096 * i);
                using var current = cache.Get(page, Load); AssertPage(current.Span, page);
            }
            AssertPage(old.Span, pages[20]);
        }
        foreach (uint page in pages.Reverse()) using (var current = cache.Get(page, Load)) AssertPage(current.Span, page);
        cache.Clear(); Assert.That(cache.UsedBytes, Is.Zero);
        foreach (uint page in new[] { uint.MaxValue, 0U, 64U, 128U })
            using (var current = cache.Get(page, Load)) AssertPage(current.Span, page);
    }

    [Test]
    public void FailedLoadsCannotLeaveARecycledEntryInTheHash()
    {
        using var cache = new PageCache(512, 2);
        using (var first = cache.Get(1, Load)) { }
        using (var second = cache.Get(17, Load)) { }
        Assert.Throws<IOException>(() => cache.Get(33, (_, _) => throw new IOException("read failed")));
        Assert.That(cache.VersionOf(1), Is.Zero);
        Assert.That(cache.VersionOf(33), Is.Zero);
        using (var second = cache.Get(17, Load)) AssertPage(second.Span, 17);
        using (var retried = cache.Get(33, Load)) AssertPage(retried.Span, 33);
        cache.Expire(17);
        Assert.Throws<IOException>(() => cache.Get(17, (_, _) => throw new IOException("reload failed")));
        Assert.That(cache.VersionOf(17), Is.Zero);
        using var restored = cache.Get(17, Load); AssertPage(restored.Span, 17);
    }

    private static void Load(uint page, Memory<byte> target)
    { target.Span.Clear(); BinaryPrimitives.WriteUInt32BigEndian(target.Span, page); }
    private static void AssertPage(ReadOnlySpan<byte> bytes, uint page)
        => Assert.That(BinaryPrimitives.ReadUInt32BigEndian(bytes), Is.EqualTo(page));
}
