using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreePayloadTests
{
    [TestCase(512, 0), TestCase(4096, 0), TestCase(65536, 0)]
    [TestCase(512, 1 << 20), TestCase(4096, 1 << 20)]
    public void RangesCrossLocalAndOverflowBoundariesAndRestoreAfterSavepoint(int pageSize, int undoMemory)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 8, UndoMemoryBytes = undoMemory });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        byte[] record = RecordCodec.Encode([SqlValue.FromBlob(new byte[pageSize * 4 + 37])]);
        tree.UpsertTable(root, 42, record); pager.Commit();
        var cursor = tree.OpenTablePayload(root, 42);
        byte[] expected = record.ToArray();
        pager.Savepoint("ranges");
        using (var pin = pager.ReadPage(root))
        {
            byte[] held = pin.Span.ToArray();
            expected.AsSpan(9).Fill(137); cursor.Write(9, expected.AsSpan(9));
            for (int i = 9; i < expected.Length; i += Math.Max(113, pageSize / 16))
            {
                byte[] changed = Enumerable.Repeat((byte)(i % 251), Math.Min(139, expected.Length - i)).ToArray();
                cursor.Write(i, changed); changed.CopyTo(expected, i);
            }
            Assert.That(pin.Span.ToArray(), Is.EqualTo(held));
        }
        byte[] actual = new byte[record.Length]; cursor.Read(0, actual);
        Assert.That(actual, Is.EqualTo(expected));
        Assert.That(tree.SeekTable(root, 42)!.Value.Record, Is.EqualTo(expected));
        pager.RollbackTo("ranges"); cursor.Read(0, actual);
        Assert.That(actual, Is.EqualTo(record));
        pager.ReleaseSavepoint("ranges");
        cursor.Write(record.Length, []); cursor.Read(record.Length, []);
        Assert.That(tree.IntegrityCheck([root]), Is.Empty);
    }

    [Test]
    public void CorruptOverflowChainIsRejectedBeforeAnyRangeWrite()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        tree.UpsertTable(root, 1, RecordCodec.Encode([SqlValue.FromBlob(new byte[3000])]));
        var cursor = tree.OpenTablePayload(root, 1);
        byte[] leaf;
        using (var page = pager.ReadPage(root)) leaf = page.Span.ToArray();
        int cell = BinaryPrimitives.ReadUInt16BigEndian(leaf.AsSpan(8));
        // The overflow pointer terminates the sole cell at the end of the page.
        uint first = BinaryPrimitives.ReadUInt32BigEndian(leaf.AsSpan(508));
        Assert.That(cell, Is.GreaterThan(8));
        byte[] overflow;
        using (var page = pager.ReadPage(first)) overflow = page.Span.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(overflow, first); pager.WritePage(first, overflow);
        Assert.That(Assert.Throws<EngineException>(() => cursor.Write(10, [9]))!.Code, Is.EqualTo(ResultCode.Corrupt));
        using var unchanged = pager.ReadPage(root);
        Assert.That(unchanged.Span.ToArray(), Is.EqualTo(leaf));
    }

    [TestCase(512), TestCase(4096)]
    public void BlobRelocatesAfterOtherRowsSplitAndNativeReopensRangeEdits(int pageSize)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-blob-range-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); string path = Path.Combine(directory, "test.db");
        byte[] expected = new byte[20000];
        try
        {
            using (var db = Database.Open(path, new() { Storage = new() { PageSize = pageSize, CachePages = 8, Durability = Durability.Normal } }))
            {
                db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v AS(id+1),b BLOB,s TEXT); INSERT INTO t(id,b,s) VALUES(1,zeroblob(20000),'tail'); BEGIN");
                using (var blob = db.OpenBlob("t", "b", 1, writable: true))
                {
                    using var insert = db.Prepare("INSERT INTO t(id,b,s) VALUES(?1,zeroblob(80),'other')").Statement!;
                    for (int i = 2; i < 150; i++)
                    {
                        Assert.That(insert.Bind(1, i), Is.EqualTo(ResultCode.Ok));
                        Assert.That(insert.Step(), Is.EqualTo(ResultCode.Done)); insert.Reset();
                        int offset = i * 113 % (expected.Length - 200);
                        byte[] bytes = Enumerable.Repeat((byte)i, 200).ToArray();
                        blob.Write(offset, bytes); bytes.CopyTo(expected, offset);
                    }
                    Assert.That(blob.ReadAll(), Is.EqualTo(expected));
                }
                db.Execute("COMMIT");
            }
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("SELECT b FROM t WHERE id=1").Rows[0][0].Blob, Is.EqualTo(expected));
            Assert.That(native.Query("SELECT s FROM t WHERE id=1").Rows[0][0].Text, Is.EqualTo("tail"));
            Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Test]
    public void RepeatedSmallWritesDoNotAllocateProportionalToBlobLength()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB); INSERT INTO t VALUES(1,zeroblob(262144)); BEGIN");
        using (var blob = db.OpenBlob("t", "b", 1, writable: true))
        {
            byte[] bytes = new byte[32]; blob.Write(0, bytes);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 256; i++) blob.Write(i * 127, bytes);
            Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.LessThan(256 * 1024));
        }
        db.Execute("ROLLBACK");
    }
}
