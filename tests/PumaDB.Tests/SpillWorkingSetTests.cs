using NUnit.Framework;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SpillWorkingSetTests
{
    [TestCase(512), TestCase(1024), TestCase(4096)]
    public void RepeatedEditsCoalesceWritesWithoutExceedingThePrivateBudget(int budget)
    {
        var fs=new MemoryVfs();using var undo=new UndoStore(fs,"/working-set",512,budget);
        byte[] bytes=new byte[512],read=new byte[512];
        for(uint page=1;page<=32;page++)undo.Write(page,bytes);
        Assert.That(undo.HasSpilled,Is.True);fs.ClearOperations();
        Assert.That(undo.TryReference(32,out var original),Is.True);
        for(int i=0;i<1000;i++)Assert.That(undo.TryPatch(32,new SinglePagePatch(0,[(byte)i])),Is.True);
        Assert.That(original.IsCurrent,Is.False);
        Assert.That(fs.Operations,Is.Empty,"Resident edits must not write a spill page per cell.");
        Assert.That(undo.RetainedBytes,Is.LessThanOrEqualTo(budget));
        undo.Read(32,read);Assert.That(read[0],Is.EqualTo(unchecked((byte)999)));
        // Eviction must persist the final edited image, even if never captured.
        for(uint page=40;page<=56;page++)undo.Write(page,bytes);
        undo.Read(32,read);Assert.That(read[0],Is.EqualTo(unchecked((byte)999)));
        undo.ConfigureMemoryLimit(0);Assert.That(undo.RetainedBytes,Is.Zero);
        undo.Read(56,read);Assert.That(read,Is.All.Zero);
        undo.Reset();Assert.That(undo.RetainedBytes,Is.Zero);
    }

    [TestCase(0), TestCase(511), TestCase(512), TestCase(1536), TestCase(4096)]
    public void SpilledSnapshotsRestoreIndependentlyThroughEvictionAndTruncation(int budget)
    {
        var fs=new MemoryVfs();using var undo=new UndoStore(fs,"/snapshots",512,budget);
        byte[] bytes=new byte[512],read=new byte[512];
        for(uint page=1;page<=32;page++)Write(page,(byte)page);
        var first=undo.Capture();
        Write(32,41);Write(31,42);
        var second=undo.Capture();
        Write(32,51);Write(31,52);Write(33,53);
        undo.Restore(first);
        Check(32,32);Check(31,31);Assert.That(undo.Contains(33),Is.False);
        // Restoring first captured second's intervening current view. The
        // two handles are independent, including after releasing the older one.
        undo.ReleaseSnapshot(first);undo.Restore(second);
        Check(32,41);Check(31,42);Assert.That(undo.Contains(33),Is.False);
        Write(32,61);undo.TruncateImage(16);
        undo.Restore(second);Check(32,41);Check(31,42);
        undo.ReleaseSnapshot(second);
        for(uint page=40;page<=70;page++)Write(page,71);
        Check(32,41);Check(31,42);
        Assert.That(undo.RetainedBytes,Is.LessThanOrEqualTo(budget));
        void Write(uint page,byte value){bytes.AsSpan().Fill(value);undo.Write(page,bytes);}
        void Check(uint page,byte value){Assert.That(undo.Read(page,read),Is.True);Assert.That(read,Is.All.EqualTo(value));}
    }

    [TestCase(false), TestCase(true)]
    public void FailedEvictionOrSnapshotFlushKeepsCompleteResidentImages(bool captured)
    {
        var fs=new MemoryVfs();using var undo=new UndoStore(fs,"/fault",512,512);
        byte[] bytes=new byte[512],read=new byte[512];
        undo.Write(1,bytes);bytes.AsSpan().Fill(7);undo.Write(2,bytes);
        Assert.That(undo.HasSpilled,Is.True);
        var saved=captured?undo.Capture():null;
        fs.EnqueueFault(new(VfsOperationKind.Write,VfsFaultKind.TornWrite,ByteCount:17));
        bytes.AsSpan().Fill(8);
        Assert.Throws<VfsException>(()=>undo.Write(captured?2u:3u,bytes));
        undo.Read(2,read);Assert.That(read,Is.All.EqualTo(7));
        Assert.That(undo.TryReference(2,out var preserved),Is.True);
        undo.Write(captured?2u:3u,bytes);
        Assert.That(preserved.IsCurrent,Is.False);
        if(saved is not null){undo.Restore(saved);undo.ReleaseSnapshot(saved);}
        undo.Read(2,read);Assert.That(read,Is.All.EqualTo(7));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void PinnedPublicCopiesAndSavepointsSurviveSpillEditsAndCommit(Durability mode)
    {
        using var pager=PagePager.CreateMemory(new(){PageSize=512,CachePages=4,UndoMemoryBytes=512,Durability=mode});
        byte[] bytes=new byte[512];bytes[0]=7;
        pager.WritePage(2,bytes);pager.WritePage(3,bytes);
        using var pinned=pager.ReadPage(3);
        var original=pager.ReferencePage(3);
        pager.Savepoint("before");pager.PatchPage(3,0,new byte[]{8});
        Assert.That(original.IsCurrent,Is.False);Assert.That(pinned.Span[0],Is.EqualTo(7));
        pager.RollbackTo("before");pager.ReleaseSavepoint("before");
        Assert.That(pager.ReferencePage(3).Span[0],Is.EqualTo(7));
        pager.PatchPage(3,0,new byte[]{9});pager.Commit();
        Assert.That(pager.ReferencePage(3).Span[0],Is.EqualTo(9));Assert.That(pinned.Span[0],Is.EqualTo(7));
        pager.Rollback();
    }
}
