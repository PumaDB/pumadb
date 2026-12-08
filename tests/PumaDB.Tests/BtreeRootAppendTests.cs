using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class BtreeRootAppendTests
{
    [TestCase(512), TestCase(4096), TestCase(65536)]
    public void DirectAppendConsumesBorrowedPayloadsBeforePublicationAndPreservesUndo(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 2 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        byte[] expected = RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Range(0, pageSize / 16).Select(i => (byte)i).ToArray())]);
        long last = -1; tree.UpsertTable(root, last, expected);
        using var pinned = pager.ReadPage(root); byte[] original = pinned.Span.ToArray();
        foreach (long next in new long[] { 1, 127, 128, 16383, 16384, long.MaxValue })
        {
            pager.Savepoint("append");
            Append();
            Assert.That(tree.SeekTable(root, next)!.Value.Record, Is.EqualTo(expected));
            Assert.That(pinned.Span.ToArray(), Is.EqualTo(original));
            pager.RollbackTo("append");
            Assert.That(tree.ContainsTableRow(root, next), Is.False);
            Append(); pager.ReleaseSavepoint("append"); last = next;
            Assert.That(tree.IntegrityCheck([root]), Is.Empty);

            void Append()
            {
                Assert.That(tree.TryBorrowTableRecord(root, last, out ReadOnlySpan<byte> borrowed), Is.True);
                Assert.That(tree.ContainsTableRow(root, next), Is.False);
                tree.UpsertTable(root, next, borrowed);
            }
        }
        Assert.That(tree.ReadTable(root).Select(row => row.Record), Is.All.EqualTo(expected));
    }

    [TestCase(512)]
    [TestCase(4096)]
    [TestCase(65536)]
    public void DeepeningFullRootCopiesExistingOverflowCellsAndPreservesUndoAndPins(int pageSize)
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-root-append-" + Guid.NewGuid().ToString("N") + ".db");
        long last = 0;
        try
        {
            uint root;
            using (var native = new NativeDatabase(path))
            {
                native.Execute($"PRAGMA page_size={pageSize}; PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,v BLOB)");
                root = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Rows[0][0].Integer;
            }
            using (var pager = PagePager.Open(path, new() { CachePages = 2, UndoMemoryBytes = pageSize * 4L, AutoCheckpointPages = 0 }))
            {
                var tree = new BtreeDatabase(pager);
                tree.UpsertTable(root, 1, RecordCodec.Encode([SqlValue.Null, SqlValue.FromBlob(new byte[pageSize * 2])]));
                byte[] record = RecordCodec.Encode([SqlValue.Null, SqlValue.FromBlob(new byte[pageSize / 16])]);
                for (long id = 2; id < 100; id++)
                {
                    using var pinned = pager.ReadPage(root);
                    byte[] before = pinned.Span.ToArray();
                    pager.Savepoint("before"); tree.UpsertTable(root, id, record);
                    byte[] after;
                    using (var current = pager.ReadPage(root)) after = current.Span.ToArray();
                    if (after[0] != 5) { pager.ReleaseSavepoint("before"); continue; }
                    last = id;
                    int separator = BinaryPrimitives.ReadUInt16BigEndian(after.AsSpan(12));
                    uint left = BinaryPrimitives.ReadUInt32BigEndian(after.AsSpan(separator));
                    using (var child = pager.ReadPage(left)) Assert.That(child.Span.ToArray(), Is.EqualTo(before));
                    Assert.That(pinned.Span.ToArray(), Is.EqualTo(before), "The old root lease must keep its original bytes.");
                    Assert.That(tree.IntegrityCheck(), Is.Empty);
                    pager.RollbackTo("before");
                    using (var restored = pager.ReadPage(root)) Assert.That(restored.Span.ToArray(), Is.EqualTo(before));
                    tree.UpsertTable(root, id, record); pager.ReleaseSavepoint("before");
                    Assert.That(tree.IntegrityCheck(), Is.Empty);
                    break;
                }
                Assert.That(last, Is.GreaterThan(1));
                pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                var rows = native.Query("SELECT id,length(v) FROM t ORDER BY id").Rows;
                Assert.That(rows.Length, Is.EqualTo(last));
                for (int i = 0; i < rows.Length; i++)
                {
                    Assert.That(rows[i][0].Integer, Is.EqualTo(i + 1));
                    Assert.That(rows[i][1].Integer, Is.EqualTo(i == 0 ? pageSize * 2 : pageSize / 16));
                }
            }
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
