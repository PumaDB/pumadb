using NUnit.Framework;
using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class UndoReuseTests
{
    [Test]
    public void AlternatingPagePatchesSurviveSnapshotRestoreAndReusedBufferSlots()
    {
        using var undo = new UndoStore(new MemoryVfs(), "/alternating-patches", 512, 512 * 32);
        uint[] pages = [2, 3, 4, 10, 11, 12]; byte[] bytes = new byte[512], read = new byte[512];
        foreach (uint page in pages) { bytes.AsSpan().Fill((byte)page); undo.Write(page, bytes); }
        foreach (uint page in pages) Patch(page, (byte)page);
        var outer = undo.Capture();
        foreach (uint page in pages) Patch(page, 51);
        var inner = undo.Capture();
        foreach (uint page in pages.Reverse()) Patch(page, 62);
        undo.Restore(inner); undo.ReleaseSnapshot(inner);
        foreach (uint page in pages) Check(page, 51);
        bytes.AsSpan().Fill(73); undo.Write(2, bytes); Patch(10, 84);
        undo.Restore(outer); undo.ReleaseSnapshot(outer);
        foreach (uint page in pages) Check(page, (byte)page);
        undo.TruncateImage(4);
        foreach (uint page in pages.Where(page => page > 4)) { undo.Write(page, bytes); Patch(page, 95); }
        foreach (uint page in pages) Check(page, page > 4 ? (byte)95 : (byte)page);
        undo.Reset();
        foreach (uint page in pages) Assert.That(undo.TryPatch(page, new SinglePagePatch(0, bytes)), Is.False);

        void Patch(uint page, byte value) => Assert.That(undo.TryPatch(page, new SinglePagePatch(0, new byte[] { value })), Is.True);
        void Check(uint page, byte value)
        { Assert.That(undo.Read(page, read), Is.True); Assert.That(read[0], Is.EqualTo(value), $"page {page}"); }
    }

    [Test]
    public void RecentPatchBufferDoesNotOutliveCapturedRestoredTruncatedOrResetImages()
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/recent-patch", 512, 512 * 8);
        byte[] page = new byte[512];
        undo.Write(2, page);
        Patch(2, 1);
        var saved = undo.Capture();
        Patch(2, 2); Patch(2, 3);
        AssertByte(2, 3);
        undo.Restore(saved); AssertByte(2, 1);
        Patch(2, 4); AssertByte(2, 4);
        undo.Restore(saved); AssertByte(2, 1);
        undo.ReleaseSnapshot(saved);
        Patch(2, 5);
        undo.TruncateImage(1);
        Assert.That(undo.TryPatch(2, new SinglePagePatch(0, new byte[] { 6 })), Is.False);
        undo.Write(2, page); Patch(2, 7); AssertByte(2, 7);
        undo.Reset();
        Assert.That(undo.TryPatch(2, new SinglePagePatch(0, new byte[] { 8 })), Is.False);
        undo.Write(2, page); Patch(2, 9); AssertByte(2, 9);

        void Patch(uint number, byte value) => Assert.That(undo.TryPatch(number, new SinglePagePatch(0, new byte[] { value })), Is.True);
        void AssertByte(uint number, byte value)
        {
            byte[] read = new byte[512];
            Assert.That(undo.Read(number, read), Is.True);
            Assert.That(read[0], Is.EqualTo(value));
            Assert.That(read.Skip(1), Is.All.Zero);
        }
    }

    [TestCase(1536), TestCase(3072), TestCase(12288)]
    public void RepeatedMultiPageSnapshotsRespectThePrivateMemoryBudget(int budget)
    {
        using var undo = new UndoStore(new MemoryVfs(), "/multi-page-snapshots", 512, budget);
        byte[] page = new byte[512], read = new byte[512];
        undo.Write(1, page); undo.Write(2, page);
        for (int i = 1; i <= 40; i++)
        {
            var before = undo.Capture();
            for (uint number = 1; number <= 2; number++)
            {
                page.AsSpan().Fill((byte)i); undo.Write(number, page);
                Assert.That(undo.RetainedBytes, Is.LessThanOrEqualTo(budget));
            }
            if ((i & 1) == 0) undo.Restore(before);
            undo.ReleaseSnapshot(before);
            for (uint number = 1; number <= 2; number++)
            {
                Assert.That(undo.Read(number, read), Is.True);
                Assert.That(read, Is.All.EqualTo((byte)((i & 1) == 0 ? i - 1 : i)));
            }
            Assert.That(undo.RetainedBytes, Is.LessThanOrEqualTo(budget));
        }
        undo.Reset(); Assert.That(undo.RetainedBytes, Is.Zero);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CommitKeepsCurrentPinnedLeafButRefreshesHeaderAndLaterMutations(Durability mode)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 4, Durability = mode });
        byte[] page = Enumerable.Repeat((byte)7, 512).ToArray();
        pager.WritePage(2, page);
        using var staged = pager.ReadPage(2);
        MemoryMarshal.TryGetArray(staged.Memory, out ArraySegment<byte> stagedArray);
        pager.Commit();
        using (var committed = pager.ReadPage(2))
        {
            MemoryMarshal.TryGetArray(committed.Memory, out ArraySegment<byte> committedArray);
            Assert.That(committedArray.Array, Is.SameAs(stagedArray.Array));
            Assert.That(committed.Span.ToArray(), Is.All.EqualTo((byte)7));
        }
        using (var header = pager.ReadPage(1))
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(header.Span[28..]), Is.EqualTo(2));
        Array.Fill(page, (byte)8); pager.WritePage(2, page);
        Assert.That(staged.Span.ToArray(), Is.All.EqualTo((byte)7));
        pager.Savepoint("before");
        Array.Fill(page, (byte)9); pager.WritePage(2, page);
        pager.RollbackTo("before"); pager.Commit();
        using var restored = pager.ReadPage(2);
        Assert.That(restored.Span.ToArray(), Is.All.EqualTo((byte)8));
        Assert.That(staged.Span.ToArray(), Is.All.EqualTo((byte)7));
        pager.Rollback();
    }

    [Test]
    public void RepeatedSmallTransactionsReuseMetadataButReturnPageBuffers()
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/reuse", 512, 512);
        byte[] page = new byte[512];
        for (int i = 0; i < 100; i++) { undo.Write(1, page); undo.Reset(); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) { undo.Write(1, page); undo.Reset(); }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero);
        Assert.That(undo.Count, Is.Zero);
        Assert.That(undo.Read(1, page), Is.False);
        Assert.That(fs.Operations, Is.Empty);
    }

    [Test]
    public void RestoringAnUnchangedEmptySnapshotDoesNotAllocateButStillDropsLaterWrites()
    {
        using var undo = new UndoStore(new MemoryVfs(), "/empty-restore", 512, 512);
        var snapshot = undo.Capture();
        for (int i = 0; i < 100; i++) undo.Restore(snapshot);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) undo.Restore(snapshot);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero);

        byte[] page = Enumerable.Repeat((byte)13, 512).ToArray();
        undo.Write(1, page);
        undo.Restore(snapshot);
        Assert.That(undo.Count, Is.Zero);
        Assert.That(undo.Read(1, page), Is.False);
        undo.Write(2, page);
        Assert.That(undo.HasSpilled, Is.False, "Restoring the empty snapshot must return the old page buffer.");
        Assert.That(undo.Read(2, page), Is.True);
        Assert.That(page, Is.All.EqualTo((byte)13));
        undo.ReleaseSnapshot(snapshot);
    }

    [TestCase(0), TestCase(512), TestCase(4096)]
    public void ResetDropsSnapshotsAndRestartsSpillOffsetsAcrossTransactions(int memoryLimit)
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/reuse", 512, memoryLimit);
        byte[] page = new byte[512], read = new byte[512];
        for (int transaction = 0; transaction < 8; transaction++)
        {
            Array.Fill(page, (byte)(transaction + 1));
            undo.Write(1, page);
            var saved = undo.Capture();
            Array.Fill(page, (byte)99); undo.Write(1, page);
            for (uint number = 2; number <= 12; number++) undo.Write(number, page);
            Assert.That(undo.HasSpilled, Is.True);
            undo.Restore(saved);
            Assert.That(undo.Read(1, read), Is.True);
            Assert.That(read, Is.All.EqualTo((byte)(transaction + 1)));
            string spill = fs.Operations.Last(x => x.Kind == VfsOperationKind.Open).Path;
            undo.Reset();
            Assert.That(undo.Count, Is.Zero);
            Assert.That(undo.HasSpilled, Is.False);
            Assert.That(fs.Exists(spill), Is.False);
            fs.ClearOperations();
            undo.Write(20, page);
            if (memoryLimit == 0)
                Assert.That(fs.Operations.Single(x => x.Kind == VfsOperationKind.Write).Offset, Is.Zero);
            Assert.That(undo.Read(1, read), Is.False);
            Assert.That(undo.Read(20, read), Is.True);
            Assert.That(read, Is.All.EqualTo((byte)99));
            undo.Reset();
        }
    }

    [TestCase(false), TestCase(true)]
    public void FailedSpillDeletionDoesNotReuseTheUndoStore(bool afterDelete)
    {
        var fs = new MemoryVfs();
        using var pager = PagePager.Open("/reuse-failure", new()
        {
            PageSize = 512, UndoMemoryBytes = 0, AutoCheckpointPages = 0, CheckpointOnClose = false,
        }, fs);
        StorageTests.SetVersion(pager, 10);
        string failedSpill = fs.Operations.Last(x => x.Kind == VfsOperationKind.Open && x.Path.Contains("-puma-undo-")).Path;
        fs.EnqueueFault(new(VfsOperationKind.Delete, Path: failedSpill, After: afterDelete));
        try
        {
            Assert.Throws<VfsException>(pager.Rollback);
            Assert.That(pager.AutoCommit, Is.True);
            Assert.That(pager.UndoSpilled, Is.False);
            Assert.That(StorageTests.Version(pager), Is.Zero);
            fs.ClearOperations();

            StorageTests.SetVersion(pager, 20);
            string newSpill = fs.Operations.Last(x => x.Kind == VfsOperationKind.Open && x.Path.Contains("-puma-undo-")).Path;
            // A successfully reset store retains its private spill pathname.
            // A different pathname establishes that this failed store was discarded.
            Assert.That(newSpill, Is.Not.EqualTo(failedSpill));
            Assert.That(fs.Operations.First(x => x.Kind == VfsOperationKind.Write && x.Path == newSpill).Offset, Is.Zero);
            pager.Commit();
            Assert.That(fs.Exists(newSpill), Is.False);
            Assert.That(StorageTests.Version(pager), Is.EqualTo(20));
            pager.Rollback();
        }
        finally
        {
            fs.ClearFaults();
            fs.Delete(failedSpill);
        }
    }

    [Test]
    public void ResetDropsOversizedBookkeepingAfterALargeTransaction()
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/large-reuse", 512, 512 * 1024);
        byte[] page = new byte[512];
        for (uint number = 1; number <= 256; number++) undo.Write(number, page);
        var snapshots = new List<Dictionary<uint, long>>();
        for (int i = 0; i < 20; i++) snapshots.Add(undo.Capture());
        for (uint number = 1; number <= 256; number++) undo.Write(number, page);
        foreach (var snapshot in snapshots) undo.ReleaseSnapshot(snapshot);

        Assert.That(Field<List<byte[]?>>("_memory")!.Capacity, Is.GreaterThan(128));
        Assert.That(Field<Dictionary<uint, long>>("_offsets")!.EnsureCapacity(0), Is.GreaterThan(128));
        Assert.That(Field<Stack<int>>("_freeSlots")!.EnsureCapacity(0), Is.GreaterThan(128));
        Assert.That(Field<Dictionary<long, int>>("_snapshotReferences")!.EnsureCapacity(0), Is.GreaterThan(128));
        Assert.That(Field<HashSet<Dictionary<uint, long>>>("_snapshots")!.EnsureCapacity(0), Is.GreaterThan(16));

        undo.Reset();
        Assert.That(undo.Count, Is.Zero);
        Assert.That(Field<List<byte[]?>>("_memory")!.Capacity, Is.LessThanOrEqualTo(128));
        Assert.That(Field<Dictionary<uint, long>>("_offsets")!.EnsureCapacity(0), Is.LessThanOrEqualTo(128));
        Assert.That(Field<Stack<int>>("_freeSlots")?.EnsureCapacity(0) ?? 0, Is.LessThanOrEqualTo(128));
        Assert.That(Field<Dictionary<long, int>>("_snapshotReferences")?.EnsureCapacity(0) ?? 0, Is.LessThanOrEqualTo(128));
        Assert.That(Field<HashSet<Dictionary<uint, long>>>("_snapshots")?.EnsureCapacity(0) ?? 0, Is.LessThanOrEqualTo(16));
        Array.Fill(page, (byte)27);
        undo.Write(7, page);
        Assert.That(undo.Read(8, page), Is.False);
        Assert.That(undo.Read(7, page), Is.True);
        Assert.That(page, Is.All.EqualTo((byte)27));
        Assert.That(fs.Operations, Is.Empty);

        // Inspect ownership capacity without adding production diagnostic state.
        T? Field<T>(string name) where T : class =>
            (T?)typeof(UndoStore).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(undo);
    }
}
