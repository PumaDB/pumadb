using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeLocalMutationTests
{
    [TestCase(512, false), TestCase(4096, false), TestCase(65536, false)]
    [TestCase(512, true), TestCase(65536, true)]
    public void ResizedCellsPreserveFragmentedPagesPinsAndNestedRollback(int pageSize, bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        var expected = new SortedDictionary<long, byte[]>();
        for (int id = 1; id <= 12; id++)
        {
            byte[] record = RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Repeat((byte)id, 24).ToArray())]);
            tree.UpsertTable(root, id, record); expected.Add(id, record);
        }
        foreach (long id in new long[] { 2, 5, 8, 11 })
        { Assert.That(tree.DeleteTable(root, id), Is.True); expected.Remove(id); }
        var initial = new SortedDictionary<long, byte[]>(expected);
        pager.Savepoint("outer");
        using (var pinned = pager.ReadPage(root))
        {
            byte[] before = pinned.Span.ToArray();
            var random = new Random(73021); var nested = new SortedDictionary<long, byte[]>();
            long[] keys = expected.Keys.ToArray();
            for (int step = 0; step < 160; step++)
            {
                if (step == 32) { pager.Savepoint("inner"); nested = new(expected); }
                if (step == 80) { pager.RollbackTo("inner"); pager.ReleaseSavepoint("inner"); expected = nested; }
                long key = keys[random.Next(keys.Length)];
                int length = pageSize == 65536 && step % 9 == 0 ? 9000 : random.Next(0, 80);
                byte[] record = RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Repeat((byte)step, length).ToArray())]);
                tree.UpsertTable(root, key, record); expected[key] = record;
                Assert.That(tree.SeekTable(root, key)!.Value.Record, Is.EqualTo(record));
                Assert.That(pinned.Span.ToArray(), Is.EqualTo(before));
                if (step % 11 == 0) Assert.That(tree.IntegrityCheck([root]), Is.Empty, $"step {step}");
            }
        }
        Assert.That(tree.ReadTable(root).Select(row => row.Record), Is.EqualTo(expected.Values));
        pager.RollbackTo("outer"); pager.ReleaseSavepoint("outer");
        Assert.That(tree.ReadTable(root).Select(row => row.Record), Is.EqualTo(initial.Values));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    [TestCase(false, false), TestCase(true, false), TestCase(false, true), TestCase(true, true)]
    public void LargeLocalDeletionCoalescesFreeblocksWithoutChangingRetainedPages(bool index, bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 65536, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = index ? tree.CreateIndex() : tree.CreateTable();
        byte[][] records = Enumerable.Range(1, 4).Select(id => RecordCodec.Encode([
            SqlValue.FromInteger(id), SqlValue.FromBlob(Enumerable.Repeat((byte)(id * 51), 12000).ToArray())])).ToArray();
        for (int i = 0; i < records.Length; i++)
            if (index) tree.InsertIndex(root, records[i]); else tree.UpsertTable(root, i + 1, records[i]);
        pager.Savepoint("restore");
        using (var retained = pager.ReadPage(root))
        {
            byte[] original = retained.Span.ToArray();
            // Delete nonadjacent cells, then join both freeblocks through the
            // middle cell. Large local payloads exercise clearing and coalescing
            // both private page replicas without changing this retained image.
            foreach (int i in new[] { 0, 2, 1 })
            {
                Assert.That(index ? tree.DeleteIndex(root, records[i]) : tree.DeleteTable(root, i + 1), Is.True);
                Assert.That(tree.IntegrityCheck([root]), Is.Empty);
                Assert.That(retained.Span.ToArray(), Is.EqualTo(original));
            }
        }
        Assert.That(index ? tree.ReadIndex(root) : tree.ReadTable(root).Select(row => row.Record).ToArray(),
            Is.EqualTo(new[] { records[3] }));
        pager.RollbackTo("restore");
        Assert.That(index ? tree.ReadIndex(root) : tree.ReadTable(root).Select(row => row.Record).ToArray(), Is.EqualTo(records));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    [TestCase(512, false), TestCase(4096, false), TestCase(65536, false), TestCase(512, true)]
    public void PositionedOverwritePreservesPinnedBytesSavepointsAndSpilledVersions(int pageSize, bool spill)
    {
        // Capacity includes the pinned old root, its replacement and page 1.
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 3,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        byte[] original = RecordCodec.Encode([SqlValue.FromBlob(new byte[24])]);
        byte[] changed = RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Repeat((byte)251, 24).ToArray())]);
        foreach (long id in new[] { long.MinValue, 1L, long.MaxValue }) tree.UpsertTable(root, id, original);
        pager.Savepoint("before");
        using (var pinned = pager.ReadPage(root))
        {
            byte[] snapshot = pinned.Span.ToArray();
            foreach (long id in new[] { long.MinValue, 1L, long.MaxValue })
            {
                Assert.That(tree.SeekTable(root, id)!.Value.Record, Is.EqualTo(original));
                tree.UpsertTable(root, id, changed);
                Assert.That(tree.SeekTable(root, id)!.Value.Record, Is.EqualTo(changed));
                tree.UpsertTable(root, id, changed); // Identical payload keeps transaction semantics.
            }
            Assert.That(pinned.Span.ToArray(), Is.EqualTo(snapshot));
        }
        pager.RollbackTo("before");
        foreach (long id in new[] { long.MinValue, 1L, long.MaxValue })
            Assert.That(tree.SeekTable(root, id)!.Value.Record, Is.EqualTo(original));
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
    }

    [Test]
    public void IndexRecordValidationCannotSurviveDirectWritesRollbackOrRecycledPages()
    {
        using var pager = PagePager.CreateMemory(new() { CachePages = 1 }); var tree = new BtreeDatabase(pager);
        uint root = tree.CreateIndex();
        byte[] record = RecordCodec.Encode([SqlValue.FromInteger(1), SqlValue.FromInteger(2)]);
        tree.InsertIndex(root, record); pager.Savepoint("valid");
        Assert.That(tree.SeekIndex(root, [SqlValue.FromInteger(1)]), Is.EqualTo(record));
        byte[] corrupt;
        using (var page = pager.ReadPage(root)) corrupt = page.Span.ToArray();
        int cell = BinaryPrimitives.ReadUInt16BigEndian(corrupt.AsSpan(8));
        SqliteVarint.Read(corrupt.AsSpan(cell), out int prefix);
        corrupt[cell + prefix + 2] = 10; // Same page layout, invalid trailing serial type.
        pager.WritePage(root, corrupt);
        Assert.That(Assert.Throws<EngineException>(() => tree.SeekIndex(root, [SqlValue.FromInteger(99)]))!.Code, Is.EqualTo(ResultCode.Corrupt));
        pager.RollbackTo("valid"); pager.ReleaseSavepoint("valid");
        using (var header = pager.ReadPage(1)) Assert.That(header.PageNumber, Is.EqualTo(1)); // Recycle the sole cache slot.
        Assert.That(tree.SeekIndex(root, [SqlValue.FromInteger(1)]), Is.EqualTo(record));
        Assert.That(Assert.Throws<EngineException>(() => tree.InsertIndex(root, new byte[] { 3, 8, 10 }))!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(tree.ReadIndex(root), Is.EqualTo(new[] { record }));
    }

    [TestCase(512, false), TestCase(4096, false), TestCase(65536, false)]
    [TestCase(512, true), TestCase(4096, true), TestCase(65536, true)]
    public void LocalInsertDeleteAndReuseKeepFreeblocksAndSnapshotsValid(int pageSize, bool index)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 8, CheckpointOnClose = false });
        var tree = new BtreeDatabase(pager);
        uint root = index ? tree.CreateIndex() : tree.CreateTable();
        var expected = new SortedDictionary<long, byte[]>();
        var random = new Random(9521);
        for (int i = 0; i < 500; i++)
        {
            long key = random.Next(1, 90);
            if (expected.Remove(key, out byte[]? original))
                Assert.That(index ? tree.DeleteIndex(root, original) : tree.DeleteTable(root, key), Is.True);
            else
            {
                byte[] value = RecordCodec.Encode([SqlValue.FromInteger(key), SqlValue.FromBlob(new byte[(int)(key % 19)])]);
                expected[key] = value;
                if (index) tree.InsertIndex(root, value); else tree.UpsertTable(root, key, value);
            }
            if (i % 23 == 0)
            {
                // Capture/restore and a held public page lease must invalidate
                // mutable-layout state without modifying the retained bytes.
                pager.Savepoint("restore");
                using var pinned = pager.ReadPage(root);
                byte[] snapshot = pinned.Span.ToArray();
                byte[] value = RecordCodec.Encode([SqlValue.FromInteger(1000)]);
                if (index) tree.InsertIndex(root, value); else tree.UpsertTable(root, 1000, value);
                Assert.That(pinned.Span.ToArray(), Is.EqualTo(snapshot));
                pager.RollbackTo("restore"); pager.ReleaseSavepoint("restore");
            }
            Assert.That(tree.IntegrityCheck([root]), Is.Empty, $"step {i}");
        }
        var actual = index ? tree.ReadIndex(root) : tree.ReadTable(root).Select(row => row.Record).ToArray();
        Assert.That(actual, Is.EqualTo(expected.Values.ToArray()));
    }

    [TestCase(false), TestCase(true)]
    public void DirectPageWritesInvalidatePreviouslyValidatedMutationLayout(bool index)
    {
        using var pager = PagePager.CreateMemory(); var tree = new BtreeDatabase(pager);
        uint root = index ? tree.CreateIndex() : tree.CreateTable();
        byte[] a = RecordCodec.Encode([SqlValue.FromInteger(1)]), b = RecordCodec.Encode([SqlValue.FromInteger(2)]);
        if (index) tree.InsertIndex(root, a); else tree.UpsertTable(root, 1, a);
        byte[] corrupt;
        using (var page = pager.ReadPage(root)) corrupt = page.Span.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(corrupt.AsSpan(8), 1); // Cell points into the header.
        pager.WritePage(root, corrupt);
        var error = Assert.Throws<EngineException>(() => { if (index) tree.InsertIndex(root, b); else tree.UpsertTable(root, 2, b); });
        Assert.That(error!.Code, Is.EqualTo(ResultCode.Corrupt));
    }
}
