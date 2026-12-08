using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class LeafCommitTests
{
    [TestCase(Durability.Normal, false), TestCase(Durability.Full, false)]
    [TestCase(Durability.Normal, true), TestCase(Durability.Full, true)]
    public void LeafCommitPreservesHeaderAndInvalidatesReadersIncludingAfterSpill(Durability mode, bool spill)
    {
        string directory = StorageTests.NewDirectory();
        try
        {
            string path = Path.Combine(directory, "db");
            using (var native = new StorageTests.NativeChild(path))
                native.Run("PRAGMA page_size=4096; PRAGMA journal_mode=WAL; CREATE TABLE t(x); INSERT INTO t VALUES('one'); PRAGMA wal_checkpoint(TRUNCATE);");
            var options = new PagerOptions { Durability = mode, AutoCheckpointPages = 0, CheckpointOnClose = false };
            using var writer = PagePager.Open(path, options);
            using var reader = PagePager.Open(path, options with { ReadOnly = true });
            using var nativeObserver = new StorageTests.NativeChild(path);
            Assert.That(nativeObserver.Run("SELECT x FROM t;"), Is.EqualTo(new[] { "one" }));
            byte[] header;
            using (var page = writer.ReadPage(1)) header = page.Span.ToArray();
            writer.Rollback();
            using (var page = reader.ReadPage(2)) Assert.That(page.Span[^3..].ToArray(), Is.EqualTo("one"u8.ToArray()));
            reader.Rollback();
            byte[] leaf;
            using (var page = writer.ReadPage(2)) leaf = page.Span.ToArray();
            "two"u8.CopyTo(leaf.AsSpan(leaf.Length - 3));
            writer.WritePage(2, leaf);
            if (spill)
            {
                writer.Savepoint("s");
                "bad"u8.CopyTo(leaf.AsSpan(leaf.Length - 3)); writer.WritePage(2, leaf); writer.Spill();
                writer.RollbackTo("s"); writer.Spill();
            }
            writer.Commit();
            using (var page = writer.ReadPage(1)) Assert.That(page.Span.ToArray(), Is.EqualTo(header));
            writer.Rollback();
            using (var page = reader.ReadPage(2)) Assert.That(page.Span[^3..].ToArray(), Is.EqualTo("two"u8.ToArray()));
            reader.Rollback();

            // Windows enforces the requested sharing mode against existing
            // writer handles even for a test-only reader of the committed WAL.
            byte[] wal;
            using (var file = new FileStream(path + "-wal", FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            { wal = new byte[file.Length]; file.ReadExactly(wal); }
            if (!spill && mode == Durability.Normal) Assert.That(wal.Length, Is.EqualTo(32 + 24 + 4096));
            for (int offset = 32; offset + 24 + 4096 <= wal.Length; offset += 24 + 4096)
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(wal.AsSpan(offset)), Is.EqualTo(2), "Leaf-only commits must not add page 1, including padding/spill frames.");
            Assert.That(nativeObserver.Run("SELECT x FROM t; PRAGMA integrity_check;"), Is.EqualTo(new[] { "two", "ok" }));
            Assert.That(writer.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            using (var native = new StorageTests.NativeChild(path))
                Assert.That(native.Run("SELECT x FROM t; PRAGMA integrity_check;"), Is.EqualTo(new[] { "two", "ok" }));
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void GrowthAndTruncationStillPublishHeaderSizeAndChangeCounter(Durability mode)
    {
        using var pager = PagePager.CreateMemory(new() { Durability = mode, AutoCheckpointPages = 0 });
        uint original;
        using (var page = pager.ReadPage(1)) original = BinaryPrimitives.ReadUInt32BigEndian(page.Span[24..]);
        pager.Rollback();
        pager.WritePage(2, new byte[4096]); pager.Commit();
        CheckHeader(2, original + 1);
        pager.TruncateImage(1); pager.Commit();
        CheckHeader(1, original + 2);
        void CheckHeader(uint size, uint counter)
        {
            Assert.That(pager.PageCount, Is.EqualTo(size));
            using (var page = pager.ReadPage(1))
            {
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(page.Span[28..]), Is.EqualTo(size));
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(page.Span[24..]), Is.EqualTo(counter));
                Assert.That(BinaryPrimitives.ReadUInt32BigEndian(page.Span[92..]), Is.EqualTo(counter));
            }
            pager.Rollback();
        }
    }
}
