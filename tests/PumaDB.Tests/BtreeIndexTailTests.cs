using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeIndexTailTests
{
    [TestCase(false), TestCase(true)]
    public void LeavingTheFinalLeafPreservesDuplicatePrefixesAndLaterAppends(bool descending)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 1 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex();
        KeyField[] fields = [new(BuiltinCollation.NoCase, descending), default];
        SqlValue[] Key(int id) => [SqlValue.FromText((id % 2 == 0 ? "K" : "k") +
            (descending ? 500 - id / 3 : id / 3).ToString("D4")), SqlValue.FromInteger(id)];
        byte[] Record(int id) => RecordCodec.Encode(Key(id));
        for (int id = 0; id < 600; id++) tree.InsertIndex(root, Record(id), Key(id), fields);
        pager.Commit(); pager.Savepoint("before");
        for (int id = 600; id < 624; id++)
        {
            // Revisit the final leaf, leave it, then perform a uniqueness seek
            // and append. Collated duplicate prefixes must remain leftmost.
            foreach (int seek in new[] { id - 1, 7, 280, 0 })
                Assert.That(tree.SeekIndex(root, Key(seek).AsSpan(0, 1), fields),
                    Is.EqualTo(Record(seek - seek % 3)));
            byte[]? found = tree.SeekIndexForInsert(root, Key(id).AsSpan(0, 1), fields);
            Assert.That(found, id % 3 == 0 ? Is.Null : Is.EqualTo(Record(id - id % 3)));
            tree.InsertIndex(root, Record(id), Key(id), fields);
        }
        Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(Enumerable.Range(0, 624).Select(Record)));
        pager.RollbackTo("before");
        Assert.That(tree.SeekIndex(root, Key(623), fields), Is.Null);
        Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(Enumerable.Range(0, 600).Select(Record)));
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
    }

    [TestCase(512, false, false), TestCase(512, true, true)]
    [TestCase(4096, true, false), TestCase(65536, false, false)]
    public void AbsentPrefixPositionsAcceptShuffledKeysAcrossSplitsOtherWritesAndRollback(int pageSize, bool descending, bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 2,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex(), table = tree.CreateTable();
        KeyField[] fields = [new(BuiltinCollation.NoCase, descending), default];
        var random = new Random(48233);
        int[] order = Enumerable.Range(0, 300).OrderBy(_ => random.Next()).ToArray();
        var expected = new HashSet<int>();
        for (int i = 0; i < 200; i++) Insert(i);
        pager.Savepoint("s");
        using var pinned = pager.ReadPage(root); byte[] before = pinned.Span.ToArray();
        for (int i = 200; i < order.Length; i++) Insert(i);
        Check(); Assert.That(pinned.Span.ToArray(), Is.EqualTo(before));
        pager.RollbackTo("s"); expected = new(order.Take(200)); Check();
        for (int i = 200; i < order.Length; i++) Insert(i);
        pager.ReleaseSavepoint("s"); Check();

        void Insert(int position)
        {
            int id = order[position]; SqlValue[] key = Key(id);
            Assert.That(tree.SeekIndexForInsert(root, key.AsSpan(0, 1), fields), Is.Null);
            // An intervening private-page mutation invalidates the slot proof.
            if (position % 11 == 0) tree.UpsertTable(table, position, [(byte)position]);
            tree.InsertIndex(root, RecordCodec.Encode(key), key, fields); expected.Add(id);
            if (position % 37 == 0) Check();
        }
        void Check()
        {
            IEnumerable<int> ids = descending ? expected.OrderDescending() : expected.Order();
            Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(ids.Select(id => RecordCodec.Encode(Key(id)))));
            Assert.That(tree.IntegrityCheck([root, table]), Is.Empty);
        }
        static SqlValue[] Key(int id) => [SqlValue.FromText((id % 2 == 0 ? "K" : "k") + id.ToString("D4")), SqlValue.FromInteger(id)];
    }

    [TestCase(512, false), TestCase(4096, false), TestCase(512, true), TestCase(4096, true)]
    public void IncreasingIndexKeysKeepLeftmostDuplicatesThroughSplitsOtherRootEditsAndRollback(int pageSize, bool descending)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 1 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateIndex(), table = tree.CreateTable();
        KeyField[] fields = [new(BuiltinCollation.Binary, descending), default];
        byte[] Record(int i) => RecordCodec.Encode([SqlValue.FromInteger((descending ? -1 : 1) * (i / 3)), SqlValue.FromInteger(i)]);
        void Insert(int i)
        {
            SqlValue[] key = RecordCodec.Decode(Record(i));
            byte[]? found = tree.SeekIndexForInsert(root, key.AsSpan(0, 1), fields);
            Assert.That(found, i % 3 == 0 ? Is.Null : Is.EqualTo(Record(i - i % 3)));
            tree.InsertIndex(root, Record(i), key, fields);
            tree.UpsertTable(table, i, [(byte)i]);
        }
        for (int i = 0; i < 1200; i++) Insert(i);
        pager.Savepoint("before");
        for (int i = 1200; i < 1500; i++) Insert(i);
        pager.RollbackTo("before");
        for (int i = 1200; i < 1500; i++) Insert(i);
        Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(Enumerable.Range(0, 1500).Select(Record).ToArray()));
        Assert.That(tree.IntegrityCheck([1, root, table]), Is.Empty);
        // A change from another tree instance invalidates the remembered tail.
        var otherTree = new BtreeDatabase(pager);
        Assert.That(otherTree.DeleteIndex(root, Record(1499), fields), Is.True);
        Assert.That(tree.SeekIndex(root, RecordCodec.Decode(Record(1499)), fields), Is.Null);
        tree.InsertIndex(root, Record(1499), RecordCodec.Decode(Record(1499)), fields);
        Assert.That(tree.ReadIndex(root, fields), Has.Count.EqualTo(1500));
    }

    [Test]
    public void EndProofRefreshesForNewWalSnapshotsAndHonorsInterrupts()
    {
        var vfs = new MemoryVfs();
        using var writer = PagePager.Open("/index-tail-snapshot", new() { PageSize = 512, CachePages = 1, AutoCheckpointPages = 0 }, vfs);
        var writeTree = new BtreeDatabase(writer); uint root = writeTree.CreateIndex();
        KeyField[] fields = [default];
        for (int i = 1; i <= 200; i++) writeTree.InsertIndex(root, RecordCodec.Encode([SqlValue.FromInteger(i)]));
        writer.Commit();
        using var reader = PagePager.Open("/index-tail-snapshot", new() { CachePages = 1, AutoCheckpointPages = 0 }, vfs);
        var readTree = new BtreeDatabase(reader);
        Assert.That(readTree.SeekIndexForInsert(root, [SqlValue.FromInteger(201)], fields), Is.Null);
        byte[] added = RecordCodec.Encode([SqlValue.FromInteger(201)]);
        writeTree.InsertIndex(root, added); writer.Commit();
        Assert.That(readTree.SeekIndexForInsert(root, [SqlValue.FromInteger(201)], fields), Is.Null);
        reader.Rollback();
        Assert.That(readTree.SeekIndexForInsert(root, [SqlValue.FromInteger(201)], fields), Is.EqualTo(added));
        reader.Interrupt();
        Assert.That(Assert.Throws<EngineException>(() => readTree.SeekIndexForInsert(root, [SqlValue.FromInteger(202)], fields))!.Code,
            Is.EqualTo(ResultCode.Interrupt));
    }

    [Test]
    public void DirectPageWritesInvalidateTailAndOverflowKeysRetainTheirFullComparison()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 1 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex();
        KeyField[] fields = [new(BuiltinCollation.NoCase), default];
        SqlValue[] Key(int i) => [SqlValue.FromText(new string((char)('a' + i), 3000)), SqlValue.FromInteger(i)];
        for (int i = 0; i < 12; i++)
        {
            Assert.That(tree.SeekIndexForInsert(root, Key(i).AsSpan(0, 1), fields), Is.Null);
            tree.InsertIndex(root, RecordCodec.Encode(Key(i)), Key(i), fields);
        }
        Assert.That(tree.SeekIndexForInsert(root, Key(11).AsSpan(0, 1), fields), Is.EqualTo(RecordCodec.Encode(Key(11))));
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
        byte[] original;
        using (var lease = pager.ReadPage(root)) original = lease.Span.ToArray();
        byte[] broken = original.ToArray(); broken[0] = 0;
        pager.WritePage(root, broken);
        Assert.That(Assert.Throws<EngineException>(() => tree.SeekIndexForInsert(root, Key(12).AsSpan(0, 1), fields))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
    }
}
