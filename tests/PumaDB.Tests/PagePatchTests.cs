using NUnit.Framework;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PagePatchTests
{
    [TestCase(512, false, false), TestCase(512, false, true)]
    [TestCase(512, true, false), TestCase(512, true, true)]
    [TestCase(8192, false, false), TestCase(8192, false, true)]
    [TestCase(8192, true, false), TestCase(8192, true, true)]
    public void OrderedPatchesPreservePinsNestedUndoAndUntouchedBytes(int size, bool spill, bool triple)
    {
        using var pager = PagePager.CreateMemory(new()
        {
            PageSize = size, CachePages = 8, UndoMemoryBytes = spill ? 0 : size * 8,
        });
        byte[] original = Enumerable.Repeat((byte)17, size).ToArray();
        pager.WritePage(2, original); pager.Commit();
        Apply(23);
        byte[] first = Expected(original, 23);
        using var pin = pager.ReadPage(2);
        pager.Savepoint("outer");
        Apply(31); AssertPage(Expected(first, 31));
        pager.Savepoint("inner");
        Apply(47); AssertPage(Expected(first, 47));
        Assert.That(pin.Span.ToArray(), Is.EqualTo(first));
        pager.RollbackTo("inner"); AssertPage(Expected(first, 31));
        pager.ReleaseSavepoint("inner");
        Apply(53); AssertPage(Expected(first, 53));
        pager.RollbackTo("outer"); AssertPage(first);
        pager.ReleaseSavepoint("outer");
        Apply(61); AssertPage(Expected(first, 61));
        Assert.That(pin.Span.ToArray(), Is.EqualTo(first));
        pager.Rollback(); AssertPage(original);

        void Apply(byte value)
        {
            byte[] a = [value, value, value, value], b = [(byte)(value + 1), (byte)(value + 2)];
            if (triple) pager.PatchPage(2, size - 8, a, size - 6, b, 0, b);
            else pager.PatchPage(2, size - 8, a);
        }
        byte[] Expected(byte[] previous, byte value)
        {
            byte[] result = previous.ToArray(); result.AsSpan(size - 8, 4).Fill(value);
            if (triple)
            {
                result[size - 6] = result[0] = (byte)(value + 1);
                result[size - 5] = result[1] = (byte)(value + 2);
            }
            return result;
        }
        void AssertPage(byte[] expected)
        {
            using var current = pager.ReadPage(2);
            Assert.That(current.Span.ToArray(), Is.EqualTo(expected));
        }
    }

    [TestCase(false), TestCase(true)]
    public void InvalidRangeDoesNotPublishAnyOfThePatch(bool triple)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        byte[] original = Enumerable.Repeat((byte)17, 512).ToArray();
        pager.WritePage(2, original); pager.Commit();
        if (triple)
            Assert.Throws<ArgumentOutOfRangeException>(() => pager.PatchPage(2, 0, new byte[] { 1 },
                511, new byte[] { 2 }, 512, new byte[] { 3 }));
        else Assert.Throws<ArgumentOutOfRangeException>(() => pager.PatchPage(2, 512, new byte[] { 3 }));
        Assert.That(pager.AutoCommit, Is.True);
        using var current = pager.ReadPage(2);
        Assert.That(current.Span.ToArray(), Is.EqualTo(original));
    }
}
