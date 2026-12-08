using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeRootResizeTests
{
    [TestCase(512, false, false), TestCase(512, false, true)]
    [TestCase(512, true, false), TestCase(512, true, true)]
    [TestCase(65536, false, false), TestCase(65536, false, true)]
    [TestCase(65536, true, false), TestCase(65536, true, true)]
    public void ResizingAndMovingFragmentedCellsPreservesSnapshotsAndPinnedPages(int pageSize, bool index, bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager);
        uint root = index ? tree.CreateIndex() : tree.CreateTable();
        KeyField[] fields = [default, default];
        var expected = new SortedDictionary<long, byte[]>();
        for (int i = 1; i <= 4; i++)
        {
            byte[] blob = Enumerable.Repeat((byte)i, pageSize / 24).ToArray();
            expected.Add(i, blob); Insert(i, blob);
        }
        var initial = new SortedDictionary<long, byte[]>(expected);
        pager.Savepoint("outer");
        using var pinned = pager.ReadPage(root); byte[] pinnedBytes = pinned.Span.ToArray();
        var random = new Random(13637); int combined = 0;
        var nested = new SortedDictionary<long, byte[]>();
        for (int step = 0; step < 160; step++)
        {
            if (step == 40) { pager.Savepoint("inner"); nested = new(expected); }
            if (step == 90) { pager.RollbackTo("inner"); pager.ReleaseSavepoint("inner"); expected = nested; }
            long old = expected.Keys.ElementAt(random.Next(expected.Count)), next;
            do { next = step % 3 == 0 ? long.MinValue + step : step % 3 == 1 ? long.MaxValue - step : random.Next(1, 200); }
            while (expected.ContainsKey(next));
            byte[] blob = Enumerable.Repeat((byte)step, random.Next(0, pageSize / 12)).ToArray();
            SqlValue[] newKey = Key(next, blob);
            byte[] record = index ? RecordCodec.Encode(newKey) : RecordCodec.Encode([SqlValue.FromBlob(blob)]);
            ulong before = pager.ImageVersion;
            bool replaced = index ? tree.TryReplaceEncodedIndex(root, Key(old, expected[old]), record, newKey, fields)
                : tree.TryReplaceTableRow(root, old, next, record);
            if (replaced) combined++;
            else
            {
                Assert.That(pager.ImageVersion, Is.EqualTo(before), "A declined resize must not publish partial freeblock changes.");
                Check();
                if (index) Assert.That(tree.DeleteIndex(root, Key(old, expected[old]), fields), Is.True);
                else Assert.That(tree.DeleteTable(root, old), Is.True);
                Insert(next, blob);
            }
            expected.Remove(old); expected.Add(next, blob); Check();
            Assert.That(pinned.Span.ToArray(), Is.EqualTo(pinnedBytes));
        }
        Assert.That(combined, Is.GreaterThan(100));
        pager.RollbackTo("outer"); pager.ReleaseSavepoint("outer"); expected = initial; Check();

        void Insert(long id, byte[] blob)
        {
            if (index) tree.InsertIndex(root, RecordCodec.Encode(Key(id, blob)), fields);
            else tree.UpsertTable(root, id, RecordCodec.Encode([SqlValue.FromBlob(blob)]));
        }
        void Check()
        {
            if (index) Assert.That(tree.ReadIndex(root, fields),
                Is.EqualTo(expected.Select(pair => RecordCodec.Encode(Key(pair.Key, pair.Value)))));
            else
            {
                var rows = tree.ReadTable(root);
                Assert.That(rows.Select(row => row.RowId), Is.EqualTo(expected.Keys));
                Assert.That(rows.Select(row => RecordCodec.Decode(row.Record)[0].Bytes.ToArray()), Is.EqualTo(expected.Values));
            }
            Assert.That(tree.IntegrityCheck([root]), Is.Empty);
        }
    }

    [TestCase(false), TestCase(true)]
    public void InsufficientSpaceDeclinesWithoutChangingThePage(bool index)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        var tree = new BtreeDatabase(pager); uint root = index ? tree.CreateIndex() : tree.CreateTable();
        KeyField[] fields = [default, default];
        byte[] oldBlob = new byte[index ? 60 : 130], newBlob = new byte[index ? 90 : 260];
        int count = index ? 7 : 3;
        for (int i = 0; i < count; i++)
            if (index) tree.InsertIndex(root, RecordCodec.Encode(Key(1000 + i, oldBlob)), fields);
            else tree.UpsertTable(root, 1000 + i, RecordCodec.Encode([SqlValue.FromBlob(oldBlob)]));
        using var pinned = pager.ReadPage(root); byte[] before = pinned.Span.ToArray();
        Assert.That(before[0], Is.EqualTo(index ? 10 : 13));
        ulong version = pager.ImageVersion;
        SqlValue[] key = Key(800000, newBlob);
        bool replaced = index ? tree.TryReplaceEncodedIndex(root, Key(1000, oldBlob), RecordCodec.Encode(key), key, fields)
            : tree.TryReplaceTableRow(root, 1000, 800000, RecordCodec.Encode([SqlValue.FromBlob(newBlob)]));
        Assert.That(replaced, Is.False);
        using var current = pager.ReadPage(root);
        Assert.That(current.Span.ToArray(), Is.EqualTo(before));
        Assert.That(pager.ImageVersion, Is.EqualTo(version));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    private static SqlValue[] Key(long id, byte[] blob) => [SqlValue.FromInteger(id), SqlValue.FromBlob(blob)];
}
