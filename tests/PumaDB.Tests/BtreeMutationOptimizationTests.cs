using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Interop")]
public sealed class BtreeMutationOptimizationTests
{
    private static PagerOptions Options => new() { PageSize = 512, Durability = Durability.Normal, CachePages = 2, AutoCheckpointPages = 0, CheckpointOnClose = false };

    [TestCase(false, 0), TestCase(false, 1), TestCase(false, 2), TestCase(false, 3), TestCase(false, 4), TestCase(false, 12)]
    [TestCase(true, 0), TestCase(true, 1), TestCase(true, 2), TestCase(true, 3), TestCase(true, 4), TestCase(true, 12)]
    public void InsertionReusesNativeFreeblocksAndPreservesExistingCellLocations(bool index, int remainder)
    {
        string path = TemporaryPath();
        try
        {
            uint root;
            using (var native = new NativeDatabase(path))
            {
                native.Execute("PRAGMA page_size=512; PRAGMA journal_mode=WAL; PRAGMA secure_delete=OFF; " +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB)" + (index ? " WITHOUT ROWID;" : ";") +
                    "INSERT INTO t VALUES(10,zeroblob(20)),(30,zeroblob(20)),(50,zeroblob(20)); DELETE FROM t WHERE id=30;");
                root = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Rows[0][0].Integer;
            }
            using (var pager = PagePager.Open(path, Options))
            {
                var tree = new BtreeDatabase(pager);
                byte[] before = Page(pager, root); int beforeFree = UInt16(before, 1);
                Assert.That(beforeFree, Is.GreaterThan(0), "Native deletion left an internal freeblock.");
                int[] offsets = CellOffsets(before);
                Add(tree, root, 20, 20 - remainder, index);
                byte[] after = Page(pager, root);
                Assert.That(UInt16(after, 1), Is.EqualTo(remainder < 4 ? 0 : beforeFree));
                Assert.That(UInt16(after, 5), Is.EqualTo(UInt16(before, 5)), "Reuse must not consume the contiguous gap.");
                Assert.That(after[7], Is.EqualTo(remainder < 4 ? remainder : 0));
                Assert.That(CellOffsets(after)[0], Is.EqualTo(offsets[0]));
                Assert.That(CellOffsets(after)[1], Is.EqualTo(beforeFree + (remainder < 4 ? 0 : remainder)));
                Assert.That(CellOffsets(after)[2], Is.EqualTo(offsets[1]));
                Assert.That(tree.IntegrityCheck(), Is.Empty);
                pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
            }
            VerifyNative(path, [10, 20, 50], [20, 20 - remainder, 20]);
        }
        finally { Delete(path); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void FragmentedLeafCompactsWithoutSplittingAndRetainsEveryPayload(bool index)
    {
        string path = TemporaryPath();
        try
        {
            uint root;
            using (var native = new NativeDatabase(path))
            {
                native.Execute("PRAGMA page_size=512; PRAGMA journal_mode=WAL; PRAGMA secure_delete=OFF; " +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB)" + (index ? " WITHOUT ROWID;" : ";") +
                    "WITH RECURSIVE x(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM x WHERE n<8) INSERT INTO t SELECT n,zeroblob(40) FROM x; " +
                    "DELETE FROM t WHERE id IN(2,4,6);");
                root = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Rows[0][0].Integer;
            }
            using (var pager = PagePager.Open(path, Options))
            {
                var tree = new BtreeDatabase(pager); byte[] before = Page(pager, root);
                Assert.That(before[0], Is.EqualTo(index ? 10 : 13));
                Assert.That(UInt16(before, 1), Is.GreaterThan(0));
                uint pages = pager.PageCount;
                // Index payloads above their smaller local threshold spill, so
                // two smaller keys exhaust the gap before needing compaction.
                if (index)
                {
                    Add(tree, root, 2, 40, true); Add(tree, root, 4, 40, true); Add(tree, root, 6, 40, true);
                }
                else Add(tree, root, 9, 160, false);
                Assert.That(pager.PageCount, Is.EqualTo(pages));
                Assert.That(UInt16(Page(pager, root), 1), Is.Zero, "Packing consumes existing freeblocks once the contiguous gap is exhausted.");
                Assert.That(tree.IntegrityCheck(), Is.Empty);
                pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
            }
            VerifyNative(path, index ? [1, 2, 3, 4, 5, 6, 7, 8] : [1, 3, 5, 7, 8, 9], index ? [40, 40, 40, 40, 40, 40, 40, 40] : [40, 40, 40, 40, 40, 160]);
        }
        finally { Delete(path); }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SchemaOverflowReplacementPreservesFreelistAndSavepointImage(bool autoVacuum)
    {
        string path = TemporaryPath();
        try
        {
            using (var pager = PagePager.Open(path, Options))
            {
                var tree = new BtreeDatabase(pager); tree.ConfigureAutoVacuum(autoVacuum, incremental: true);
                uint root = tree.CreateTable();
                byte[] large = Schema(root, "CREATE TABLE t(v BLOB) /*" + new string('x', 1800) + "*/");
                byte[] small = Schema(root, "CREATE TABLE t(v BLOB)");
                tree.UpsertTable(1, 1, large); tree.SchemaCookie++;
                Assert.That(Page(pager, 1)[100], Is.EqualTo(13), "Overflow schema remains a single root leaf.");
                pager.Commit(); pager.Savepoint("schema");
                tree.UpsertTable(1, 1, small);
                Assert.That(tree.FreePageCount, Is.GreaterThan(0));
                Assert.That(tree.IntegrityCheck(), Is.Empty);
                pager.Spill(); pager.RollbackTo("schema");
                Assert.That(tree.ReadTable(1)[0].Record, Is.EqualTo(large));
                Assert.That(tree.FreePageCount, Is.Zero);
                pager.ReleaseSavepoint("schema");
                tree.UpsertTable(1, 1, small);
                Assert.That(tree.FreePageCount, Is.GreaterThan(0));
                Assert.That(tree.IntegrityCheck(), Is.Empty);
                pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
            }
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(native.Query("SELECT sql FROM sqlite_schema WHERE name='t'").Rows[0][0].Text, Is.EqualTo("CREATE TABLE t(v BLOB)"));
            Assert.That(native.Query("PRAGMA freelist_count").Rows[0][0].Integer, Is.GreaterThan(0));
        }
        finally { Delete(path); }
    }

    [Test]
    public void EqualSizedReplacementKeepsCellLocationAndVariableSizedDeleteCompacts()
    {
        using var pager = PagePager.CreateMemory(Options);
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        foreach (long id in new[] { 10L, 20L, 30L }) Add(tree, root, id, 20, false);
        int[] before = CellOffsets(Page(pager, root));
        byte[] changed = RecordCodec.Encode([SqlValue.Null, SqlValue.FromBlob(Enumerable.Repeat((byte)37, 20).ToArray())]);
        tree.UpsertTable(root, 20, changed);
        Assert.That(CellOffsets(Page(pager, root)), Is.EqualTo(before));
        Assert.That(tree.SeekTable(root, 20)!.Value.Record, Is.EqualTo(changed));
        Add(tree, root, 20, 90, false);
        Assert.That(tree.DeleteTable(root, 10), Is.True);
        Assert.That(tree.ReadTable(root).Select(r => r.RowId), Is.EqualTo(new long[] { 20, 30 }));
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    private static void Add(BtreeDatabase tree, uint root, long id, int bytes, bool index)
    {
        byte[] record = RecordCodec.Encode([index ? SqlValue.FromInteger(id) : SqlValue.Null, SqlValue.FromBlob(new byte[bytes])]);
        if (index) tree.InsertIndex(root, record); else tree.UpsertTable(root, id, record);
    }
    private static byte[] Schema(uint root, string sql) => RecordCodec.Encode([SqlValue.FromText("table"), SqlValue.FromText("t"), SqlValue.FromText("t"), SqlValue.FromInteger(root), SqlValue.FromText(sql)]);
    private static byte[] Page(PagePager pager, uint page) { using var lease = pager.ReadPage(page); return lease.Span.ToArray(); }
    private static int UInt16(byte[] page, int offset) => BinaryPrimitives.ReadUInt16BigEndian(page.AsSpan(offset));
    private static int[] CellOffsets(byte[] page) => Enumerable.Range(0, UInt16(page, 3)).Select(i => UInt16(page, 8 + i * 2)).ToArray();
    private static void VerifyNative(string path, long[] ids, long[] lengths)
    {
        using var native = new NativeDatabase(path);
        Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        NativeValue[][] rows = native.Query("SELECT id,length(v) FROM t ORDER BY id").Rows;
        Assert.That(rows.Select(row => row[0].Integer), Is.EqualTo(ids));
        Assert.That(rows.Select(row => row[1].Integer), Is.EqualTo(lengths));
    }
    private static string TemporaryPath() => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-leaf-edit-" + Guid.NewGuid().ToString("N") + ".db");
    private static void Delete(string path) { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
}
