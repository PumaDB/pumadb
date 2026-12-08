using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeIndexReplaceTests
{
    [TestCase(512, false, false), TestCase(4096, false, true), TestCase(65536, false, false)]
    [TestCase(512, true, true), TestCase(4096, true, false), TestCase(65536, true, true)]
    public void RootLeafReorderingPreservesPinsAndNestedRollback(int pageSize, bool spill, bool descending)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex();
        KeyField[] fields = [new(Descending: descending), default];
        long[] values = Enumerable.Range(0, 12).Select(i => 1000L + i * 10).ToArray();
        long[] initial = (long[])values.Clone();
        for (int i = 0; i < values.Length; i++) tree.InsertIndex(root, RecordCodec.Encode(Key(i, values[i])), fields);
        pager.Savepoint("outer");
        using (var pinned = pager.ReadPage(root))
        {
            byte[] before = pinned.Span.ToArray();
            Change(0); long[] inner = (long[])values.Clone(); pager.Savepoint("inner");
            Change(1); pager.RollbackTo("inner"); values = inner; Check(); pager.ReleaseSavepoint("inner");
            Assert.That(pinned.Span.ToArray(), Is.EqualTo(before));
        }
        pager.RollbackTo("outer"); values = initial; Check(); pager.ReleaseSavepoint("outer");
        // Growth can reuse a freeblock while moving to the opposite end.
        Assert.That(tree.TryReplaceEncodedIndex(root, Key(0, values[0]),
            RecordCodec.Encode(Key(0, long.MaxValue)), Key(0, long.MaxValue), fields), Is.True);
        values[0] = long.MaxValue;
        SqlValue[] overflow = [SqlValue.FromBlob(new byte[pageSize]), SqlValue.FromInteger(1)];
        Assert.That(tree.TryReplaceEncodedIndex(root, Key(0, values[0]),
            RecordCodec.Encode(overflow), overflow, fields), Is.False);
        Check();

        void Change(int seed)
        {
            var random = new Random(8721 + seed);
            for (int n = 0; n < 40; n++)
            {
                int i = random.Next(values.Length); long next = random.Next(300, 30000);
                SqlValue[] key = Key(i, next);
                Assert.That(tree.TryReplaceEncodedIndex(root, Key(i, values[i]), RecordCodec.Encode(key), key, fields), Is.True);
                values[i] = next; Check();
            }
        }
        void Check()
        {
            var expected = values.Select((v, i) => (Value: v, Id: (long)i + 1));
            expected = descending ? expected.OrderByDescending(x => x.Value).ThenBy(x => x.Id) : expected.OrderBy(x => x.Value).ThenBy(x => x.Id);
            Assert.That(tree.ReadIndex(root, fields).Select(record => RecordCodec.Decode(record))
                .Select(row => (row[0].Integer, row[1].Integer)), Is.EqualTo(expected));
            Assert.That(tree.IntegrityCheck([root]), Is.Empty);
        }
        static SqlValue[] Key(int i, long value) => [SqlValue.FromInteger(value), SqlValue.FromInteger(i + 1)];
    }

    [TestCase(false), TestCase(true)]
    public void LargeLocalReplacementsUseExactCellExtentsAndInvalidateDirectWrites(bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 65536, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex();
        KeyField[] fields = [default, default];
        SqlValue[] first = Key(3), middle = Key(6), last = Key(9);
        foreach (var key in new[] { first, middle, last }) tree.InsertIndex(root, RecordCodec.Encode(key), fields);
        pager.Savepoint("s");
        Assert.That(tree.TryReplaceEncodedIndex(root, first, RecordCodec.Encode(Key(12)), Key(12), fields), Is.True);
        Assert.That(tree.TryReplaceEncodedIndex(root, last, RecordCodec.Encode(Key(1)), Key(1), fields), Is.True);
        Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(new[] { Key(1), middle, Key(12) }.Select(key => RecordCodec.Encode(key))));
        byte[] corrupted; using (var lease = pager.ReadPage(root)) corrupted = lease.Span.ToArray();
        corrupted[8] = 0; corrupted[9] = 1; pager.WritePage(root, corrupted);
        Assert.That(Assert.Throws<EngineException>(() => tree.TryReplaceEncodedIndex(root, middle,
            RecordCodec.Encode(Key(7)), Key(7), fields))!.Code, Is.EqualTo(ResultCode.Corrupt));
        pager.RollbackTo("s");
        Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(new[] { first, middle, last }.Select(key => RecordCodec.Encode(key))));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);

        static SqlValue[] Key(byte value) => [SqlValue.FromBlob(Enumerable.Repeat(value, 9000).ToArray()), SqlValue.FromInteger(2)];
    }
}
