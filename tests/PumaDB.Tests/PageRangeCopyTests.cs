using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PageRangeCopyTests
{
    [TestCase(1, false), TestCase(2, false), TestCase(1, true), TestCase(2, true)]
    public void CallerBuffersSurvivePrivateWritesEvictionAndRollback(int cachePages, bool spill)
    {
        using var pager = PagePager.CreateMemory(new()
        { PageSize = 512, CachePages = cachePages, UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        byte[] original = Enumerable.Range(0, 512).Select(i => (byte)i).ToArray();
        byte[] changed = Enumerable.Repeat((byte)0xe3, 512).ToArray();
        pager.WritePage(2, original); pager.WritePage(3, changed); pager.Commit();
        byte[] copied = new byte[64]; pager.CopyPageRange(2, 100, copied);
        using PageReadLease? pin = cachePages > 1 ? pager.ReadPage(2) : null;
        pager.BeginWrite(); pager.Savepoint("before");
        pager.WritePage(2, changed);
        byte[] current = new byte[64]; pager.CopyPageRange(2, 100, current);
        Assert.That(current, Is.EqualTo(changed.AsSpan(100, 64).ToArray()));
        // A different resident page may evict the unpinned source. The caller's
        // copies, and any independently pinned old image, remain their own views.
        pager.CopyPageRange(3, 0, current);
        Assert.That(copied, Is.EqualTo(original.AsSpan(100, 64).ToArray()));
        if (pin is not null) Assert.That(pin.Span.ToArray(), Is.EqualTo(original));
        pager.RollbackTo("before"); pager.CopyPageRange(2, 100, current);
        Assert.That(current, Is.EqualTo(copied));
        pager.Rollback(); pager.CopyPageRange(2, 100, current);
        Assert.That(current, Is.EqualTo(copied));
    }

    [Test]
    public void RangesPreserveDestinationBoundsAndPagerErrors()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        byte[] page = Enumerable.Range(0, 512).Select(i => (byte)(i * 37)).ToArray();
        pager.WritePage(2, page);
        byte[] output = Enumerable.Repeat((byte)0xad, 520).ToArray();
        pager.CopyPageRange(2, 0, output.AsSpan(4, 512));
        Assert.That(output.AsSpan(4, 512).ToArray(), Is.EqualTo(page));
        Assert.That(output[..4], Is.All.EqualTo(0xad));
        Assert.That(output[516..], Is.All.EqualTo(0xad));
        pager.CopyPageRange(2, 511, output.AsSpan(4, 1));
        Assert.That(output[4], Is.EqualTo(page[511]));
        pager.CopyPageRange(2, 512, Span<byte>.Empty);
        byte[] before = output.ToArray();
        Assert.Throws<ArgumentOutOfRangeException>(() => pager.CopyPageRange(2, -1, output.AsSpan(4, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => pager.CopyPageRange(2, 512, output.AsSpan(4, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => pager.CopyPageRange(2, int.MaxValue, Span<byte>.Empty));
        Assert.That(Assert.Throws<EngineException>(() => pager.CopyPageRange(3, 0, output.AsSpan(4, 1)))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
        pager.Interrupt();
        Assert.That(Assert.Throws<EngineException>(() => pager.CopyPageRange(2, 0, output.AsSpan(4, 1)))!.Code,
            Is.EqualTo(ResultCode.Interrupt));
        Assert.That(output, Is.EqualTo(before));
        pager.ClearInterrupt(); pager.Dispose();
        Assert.Throws<ObjectDisposedException>(() => pager.CopyPageRange(2, 0, output.AsSpan(4, 1)));
    }
}
