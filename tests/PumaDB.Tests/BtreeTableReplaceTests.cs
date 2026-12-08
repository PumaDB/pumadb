using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeTableReplaceTests
{
    [TestCase(512, false, 8), TestCase(4096, false, 8), TestCase(65536, false, 9000)]
    [TestCase(512, true, 8), TestCase(65536, true, 9000)]
    public void MovingLocalRowsPreservesPinsRollbackAndCellBoundaries(int pageSize, bool spill, int payloadSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        var expected = new SortedDictionary<long, byte[]>();
        for (int i = 0; i < 4; i++)
        { byte[] value = Record(i); tree.UpsertTable(root, 1000 + i, value); expected.Add(1000 + i, value); }
        var initial = new SortedDictionary<long, byte[]>(expected); pager.Savepoint("outer");
        using (var pinned = pager.ReadPage(root))
        {
            byte[] before = pinned.Span.ToArray();
            Change(0); var inner = new SortedDictionary<long, byte[]>(expected); pager.Savepoint("inner");
            Change(1); pager.RollbackTo("inner"); expected = inner; Check(); pager.ReleaseSavepoint("inner");
            Assert.That(pinned.Span.ToArray(), Is.EqualTo(before));
        }
        pager.RollbackTo("outer"); expected = initial; Check(); pager.ReleaseSavepoint("outer");
        Assert.That(tree.TryReplaceTableRow(root, 1000, 1001, Record(5)), Is.False, "duplicate rowid");
        byte[] resized = Record(5);
        Assert.That(tree.TryReplaceTableRow(root, 1000, long.MaxValue, resized), Is.True, "changed rowid width");
        expected.Remove(1000); expected.Add(long.MaxValue, resized);
        Assert.That(tree.TryReplaceTableRow(root, long.MaxValue, 1, new byte[pageSize]), Is.False, "overflow requires fallback");
        Check();

        byte[] Record(int value) => RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Repeat((byte)value, payloadSize).ToArray())]);
        void Change(int seed)
        {
            var random = new Random(9133 + seed);
            for (int n = 0; n < 40; n++)
            {
                long old = expected.Keys.ElementAt(random.Next(expected.Count)), next;
                do { next = random.Next(128, 16000); } while (expected.ContainsKey(next));
                byte[] record = Record(n);
                Assert.That(tree.TryReplaceTableRow(root, old, next, record), Is.True);
                expected.Remove(old); expected.Add(next, record); Check();
            }
        }
        void Check()
        {
            Assert.That(tree.ReadTable(root).Select(row => row.RowId), Is.EqualTo(expected.Keys));
            foreach (var (key, value) in expected) Assert.That(tree.SeekTable(root, key)!.Value.Record, Is.EqualTo(value));
            Assert.That(tree.IntegrityCheck([root]), Is.Empty);
        }
    }
}
