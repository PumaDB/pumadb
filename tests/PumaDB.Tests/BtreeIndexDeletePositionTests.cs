using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeIndexDeletePositionTests
{
    [TestCase(false, false), TestCase(true, false), TestCase(false, true), TestCase(true, true)]
    public void PredecessorReuseChecksWholeKeysAndSurvivesSpilledRollback(bool descending, bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 1,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex(), other = tree.CreateTable();
        KeyField[] fields = [new(Descending: descending), default];
        foreach (int i in Enumerable.Range(1, 300)) tree.InsertIndex(root, RecordCodec.Encode(Key(i)), fields);
        pager.Savepoint("before");
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 270; i >= 80; i--)
            {
                Assert.That(tree.DeleteIndex(root, Key(i), fields), Is.True);
                tree.UpsertTable(other, i, RecordCodec.Encode([SqlValue.FromInteger(i)]));
                // A matching prefix never proves the unique suffix matches.
                Assert.That(tree.DeleteIndex(root, [SqlValue.FromInteger(i / 4), SqlValue.FromInteger(i + 10000)], fields), Is.False);
            }
            Assert.That(tree.ReadIndex(root, fields).Select(record => (int)RecordCodec.Decode(record)[1].Integer),
                Is.EquivalentTo(Enumerable.Range(1, 300).Where(i => i < 80 || i > 270)));
            Assert.That(tree.IntegrityCheck([1, root, other]), Is.Empty);
            pager.RollbackTo("before");
            Assert.That(tree.ReadIndex(root, fields), Has.Count.EqualTo(300));
        }
        static SqlValue[] Key(int i) => [SqlValue.FromInteger(i / 4), SqlValue.FromInteger(i)];
    }

    [TestCase(1, false), TestCase(8, false), TestCase(8, true)]
    public void DeletedLeafPositionsExpireWhenTheRootIsRebuilt(int cachePages, bool spill)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = cachePages,
            UndoMemoryBytes = spill ? 0 : 1024 * 1024 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex();
        KeyField[] fields = [default, default];
        tree.ReplaceIndex(root, Enumerable.Range(1, 240).Select(i => RecordCodec.Encode(Key(i))), fields);
        Assert.That(tree.DeleteIndex(root, Key(1), fields), Is.True);
        pager.Savepoint("rebuild");
        // The old successor leaf may still be resident after it leaves the
        // tree. A resident-byte proof alone cannot establish tree membership.
        tree.ReplaceIndex(root, [RecordCodec.Encode(Key(2))], fields);
        Assert.That(tree.TryReplaceEncodedIndex(root, Key(2), RecordCodec.Encode(Key(3)), Key(3), fields), Is.True);
        Assert.That(tree.ReadIndex(root, fields), Is.EqualTo(new[] { RecordCodec.Encode(Key(3)) }));
        Assert.That(tree.DeleteIndex(root, Key(3), fields), Is.True);
        Assert.That(tree.ReadIndex(root, fields), Is.Empty);
        pager.RollbackTo("rebuild");
        Assert.That(tree.DeleteIndex(root, Key(2), fields), Is.True);
        Assert.That(tree.ReadIndex(root, fields), Has.Count.EqualTo(238));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
        static SqlValue[] Key(int i) => [SqlValue.FromInteger(i * 3), SqlValue.FromInteger(i)];
    }

    [TestCase(false), TestCase(true)]
    public void SuccessorReuseSurvivesOtherTableWritesAndFallsBackForDifferentKeys(bool descending)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 16 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex(), other = tree.CreateTable();
        KeyField[] fields = [new(Descending: descending), default];
        var remaining = new HashSet<int>(Enumerable.Range(1, 240));
        foreach (int i in remaining) tree.InsertIndex(root, RecordCodec.Encode(Key(i)), fields);
        foreach (int i in Enumerable.Range(1, 120).Select(n => n % 7 == 0 ? 241 - n : n))
        {
            Assert.That(tree.DeleteIndex(root, Key(i), fields), Is.EqualTo(remaining.Remove(i)));
            tree.UpsertTable(other, i, RecordCodec.Encode([SqlValue.FromInteger(i)]));
            Assert.That(tree.DeleteIndex(root, Key(5000 + i), fields), Is.False);
        }
        Assert.That(tree.ReadIndex(root, fields).Select(record => (int)RecordCodec.Decode(record)[1].Integer), Is.EquivalentTo(remaining));
        Assert.That(tree.IntegrityCheck([root, other]), Is.Empty);
        static SqlValue[] Key(int i) => [SqlValue.FromInteger(i * 3), SqlValue.FromInteger(i)];
    }
}
