using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PrivateResidentPageTests
{
    [TestCase(0, 32), TestCase(512 * 64, 32), TestCase(512 * 128, 32)]
    [TestCase(0, 160), TestCase(512 * 256, 160), TestCase(512 * 512, 160)]
    public void OverlappingSnapshotsRetainLowAndHighSlotsAfterOutOfOrderRelease(int budget, int pages)
    {
        using var undo = new UndoStore(new MemoryVfs(), "/private-overlap", 512, budget);
        byte[] bytes = new byte[512], read = new byte[512];
        for (uint page = 1; page <= pages; page++) { bytes[0] = (byte)page; undo.Write(page, bytes); }
        var outer = undo.Capture();
        for (uint page = 1; page <= pages; page += 2) { bytes[0] = 41; undo.Write(page, bytes); }
        var inner = undo.Capture();
        for (uint page = 1; page <= pages; page++) { bytes[0] = 42; undo.Write(page, bytes); }
        // Both snapshots own the even pages' original images. Releasing the
        // older snapshot must retain those bytes for the younger one, including
        // when the last writes migrated all private versions into a spill file.
        undo.ReleaseSnapshot(outer);
        undo.Restore(inner); undo.ReleaseSnapshot(inner);
        for (uint page = 1; page <= pages; page++)
        {
            Assert.That(undo.Read(page, read), Is.True);
            Assert.That(read[0], Is.EqualTo((page & 1) != 0 ? (byte)41 : (byte)page));
        }
        undo.TruncateImage(16);
        for (uint page = 17; page <= 48; page++) { bytes[0] = 43; undo.Write(page, bytes); }
        for (uint page = 17; page <= 48; page++)
        {
            Assert.That(undo.Read(page, read), Is.True); Assert.That(read[0], Is.EqualTo(43));
        }
        Assert.That(undo.RetainedBytes, Is.LessThanOrEqualTo(budget));
    }

    [Test]
    public void ReferencesExpireAcrossWritesNestedRestoreTruncationAndSlotReuse()
    {
        using var undo = new UndoStore(new MemoryVfs(), "/private-references", 512, 512 * 16);
        byte[] bytes = new byte[512]; bytes[0] = 1; undo.Write(2, bytes);
        PageReference first = Read(2, 1);
        first.RememberBtreeLayout(3, 512); first.RememberIndexRecords();
        var outer = undo.Capture();
        Patch(2, 2); Assert.That(first.IsCurrent, Is.False);
        PageReference second = Read(2, 2);
        Assert.That(second.HasBtreeLayout(3, 512), Is.False);
        Assert.That(second.HasIndexRecords, Is.False);
        var inner = undo.Capture();
        Patch(2, 3); PageReference third = Read(2, 3);
        undo.Restore(inner); undo.ReleaseSnapshot(inner);
        Assert.That(third.IsCurrent, Is.False);
        Assert.That(second.IsCurrent, Is.False, "Restoration must not revive an old reference.");
        PageReference restored = Read(2, 2);
        Patch(2, 4); Assert.That(restored.IsCurrent, Is.False);
        undo.Restore(outer); undo.ReleaseSnapshot(outer);
        Assert.That(first.IsCurrent, Is.False);
        PageReference original = Read(2, 1);
        undo.TruncateImage(1); Assert.That(original.IsCurrent, Is.False);
        bytes[0] = 5; undo.Write(10, bytes); PageReference recycled = Read(10, 5);
        bytes[0] = 6; undo.Write(10, bytes); Assert.That(recycled.IsCurrent, Is.False);
        PageReference overwritten = Read(10, 6);
        undo.Reset(); Assert.That(overwritten.IsCurrent, Is.False);
        undo.Write(10, bytes); _ = Read(10, 6);
        Assert.That(overwritten.IsCurrent, Is.False);

        PageReference Read(uint number, byte expected)
        {
            Assert.That(undo.TryReference(number, out PageReference reference), Is.True);
            Assert.That(reference.IsCurrent, Is.True);
            Assert.That(reference.Span[0], Is.EqualTo(expected));
            return reference;
        }
        void Patch(uint page, byte value) =>
            Assert.That(undo.TryPatch(page, new SinglePagePatch(0, new byte[] { value })), Is.True);
    }

    [Test]
    public void FailedMigrationPreservesCurrentBytesAndSuccessfulMigrationRetiresReferences()
    {
        var fs = new MemoryVfs();
        using var undo = new UndoStore(fs, "/private-spill", 512, 512);
        byte[] bytes = new byte[512]; bytes[0] = 9; undo.Write(2, bytes);
        Assert.That(undo.TryReference(2, out PageReference reference), Is.True);
        var before = undo.Capture();
        fs.EnqueueFault(new(VfsOperationKind.Write, VfsFaultKind.TornWrite, ByteCount: 20));
        bytes[0] = 10;
        Assert.Throws<VfsException>(() => undo.Write(2, bytes));
        Assert.That(reference.IsCurrent, Is.True); Assert.That(reference.Span[0], Is.EqualTo(9));
        undo.Write(2, bytes);
        Assert.That(undo.HasSpilled, Is.True); Assert.That(reference.IsCurrent, Is.False);
        Assert.That(undo.TryReference(2, out var spilled), Is.True);
        Assert.That(spilled.Span[0], Is.EqualTo(10));
        undo.Restore(before); undo.ReleaseSnapshot(before);
        Assert.That(spilled.IsCurrent, Is.False);
        Assert.That(undo.Read(2, bytes), Is.True); Assert.That(bytes[0], Is.EqualTo(9));
    }

    [Test]
    public void InternalReadsUsePrivateImagesWhilePublicPinsRemainIndependent()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 1, UndoMemoryBytes = 512 * 32 });
        byte[] bytes = new byte[512]; bytes[0] = 7; pager.WritePage(2, bytes);
        using var pinned = pager.ReadPage(2);
        PageReference original = pager.ReferencePage(2);
        for (uint page = 3; page <= 16; page++)
        {
            bytes[0] = (byte)page; pager.WritePage(page, bytes);
            Assert.That(pager.ReferencePage(page).Span[0], Is.EqualTo((byte)page));
            Assert.That(pager.CachedBytes, Is.EqualTo(512));
        }
        pager.PatchPage(2, 0, new byte[] { 8 });
        Assert.That(original.IsCurrent, Is.False);
        Assert.That(pager.ReferencePage(2).Span[0], Is.EqualTo(8));
        Assert.That(pinned.Span[0], Is.EqualTo(7));
        PageReference latest = pager.ReferencePage(2);
        pager.Rollback(); Assert.That(latest.IsCurrent, Is.False);
        Assert.That(pinned.Span[0], Is.EqualTo(7));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CommitRetiresPrivateReferencesWithoutChangingPublicCommittedCopies(Durability mode)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 4, Durability = mode });
        byte[] bytes = new byte[512]; bytes[0] = 21; pager.WritePage(2, bytes);
        PageReference staged = pager.ReferencePage(2);
        staged.RememberBtreeLayout(2, 512); staged.RememberIndexRecords();
        // A read lease may already hold an independent current copy. Its
        // immutable bytes and initialized metadata can both survive commit.
        using var pinned = pager.ReadPage(2);
        pager.Commit(); Assert.That(staged.IsCurrent, Is.False);
        PageReference committedProof = pager.ReferencePage(2);
        Assert.That(committedProof.HasBtreeLayout(2, 512), Is.True);
        Assert.That(committedProof.HasIndexRecords, Is.True);
        pager.PatchPage(2, 0, new byte[] { 22 });
        PageReference current = pager.ReferencePage(2);
        Assert.That(current.Span[0], Is.EqualTo(22)); Assert.That(pinned.Span[0], Is.EqualTo(21));
        pager.Rollback(); Assert.That(current.IsCurrent, Is.False);
        using var committed = pager.ReadPage(2);
        Assert.That(committed.Span[0], Is.EqualTo(21)); Assert.That(pinned.Span[0], Is.EqualTo(21));
    }

    [Test]
    public void CommitTransfersValidationOnlyFromTheExactCurrentPrivateImage()
    {
        using var undo = new UndoStore(new MemoryVfs(), "/private-proof", 512, 512 * 4);
        using var cache = new PageCache(512, 2);
        byte[] bytes = new byte[512]; bytes[0] = 17; undo.Write(2, bytes);
        Assert.That(undo.TryReference(2, out PageReference proof), Is.True);
        proof.RememberBtreeLayout(2, 512); proof.RememberIndexRecords();
        Assert.That(undo.TryGetMemory(2, out var source), Is.True);
        cache.KeepOrStore(2, source.Span, proof);
        PageReference published = cache.Reference(2, (_, _) => throw new AssertionException("Already published."));
        Assert.That(published.HasBtreeLayout(2, 512), Is.True);
        Assert.That(published.HasIndexRecords, Is.True);
        undo.Reset();
        Assert.That(proof.IsCurrent, Is.False);
        Assert.That(published.IsCurrent, Is.True);
        Assert.That(published.Span[0], Is.EqualTo(17));

        cache.Expire(2);
        cache.KeepOrStore(2, bytes, proof);
        PageReference staleProof = cache.Reference(2, (_, _) => throw new AssertionException("Already copied."));
        Assert.That(staleProof.HasBtreeLayout(2, 512), Is.False);
        undo.Write(2, bytes); undo.TryReference(2, out proof);
        proof.RememberBtreeLayout(2, 512); proof.RememberIndexRecords();
        cache.Expire(2);
        cache.KeepOrStore(2, bytes, proof); // Independent caller bytes have no proof.
        Assert.That(cache.Reference(2, (_, _) => { }).HasBtreeLayout(2, 512), Is.False);
        undo.TryGetMemory(2, out source);
        cache.KeepOrStore(3, source.Span, proof); // A different page has no proof.
        Assert.That(cache.Reference(3, (_, _) => { }).HasBtreeLayout(3, 512), Is.False);
    }
}
