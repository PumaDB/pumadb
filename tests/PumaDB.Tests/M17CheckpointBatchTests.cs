using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class M17CheckpointBatchTests
{
    private static PagerOptions Options(int size,Durability durability=Durability.Normal)=>new()
    {PageSize=size,Durability=durability,AutoCheckpointPages=0,CheckpointOnClose=false,CachePages=1,UndoMemoryBytes=1024};
    private static void Put(PagePager pager,uint page,int version)
    {
        byte[] bytes=new byte[pager.PageSize];bytes.AsSpan().Fill((byte)page);
        BinaryPrimitives.WriteInt32BigEndian(bytes,version);pager.WritePage(page,bytes);
    }
    private static int Get(PagePager pager,uint page)
    {using var lease=pager.ReadPage(page);return BinaryPrimitives.ReadInt32BigEndian(lease.Span);}

    [TestCase(512)][TestCase(1024)][TestCase(4096)][TestCase(65536)]
    public void ContiguousCheckpointKeepsLatestPagesAndOldReaderBoundary(int size)
    {
        var fs=new MemoryVfs();using var writer=PagePager.Open("/db",Options(size),fs);
        for(uint page=2;page<=140;page++)Put(writer,page,1);
        writer.Commit();fs.ClearOperations();
        Assert.That(writer.Checkpoint(CheckpointMode.Truncate, batchPages: true).Code,Is.EqualTo(ResultCode.Ok));
        var writes=fs.Operations.Where(o=>o.Kind==VfsOperationKind.Write && o.Path==System.IO.Path.GetFullPath("/db")).ToArray();
        Assert.That(writes.All(o=>o.Length<=65536 && o.Length%size==0),Is.True);
        if(size<65536)Assert.That(writes.Length,Is.LessThan(35),"Contiguous pages should use bounded I/O runs.");
        for(uint page=2;page<=140;page++)Put(writer,page,2);
        writer.Commit();
        using var reader=PagePager.Open("/db",Options(size),fs);
        Assert.That(Get(reader,8),Is.EqualTo(2));
        // Duplicate frames, gaps and a pinned read mark must not admit a
        // newer page or combine nonadjacent WAL images.
        for(uint page=2;page<=140;page+=3)Put(writer,page,3);
        writer.Commit();
        var partial=writer.Checkpoint(CheckpointMode.Passive, batchPages: true);
        Assert.That(partial.CheckpointedFrames,Is.LessThan(partial.LogFrames));
        for(uint page=2;page<=140;page++)Assert.That(Get(reader,page),Is.EqualTo(2));
        reader.Rollback();
        Assert.That(writer.Checkpoint(CheckpointMode.Truncate, batchPages: true).Code,Is.EqualTo(ResultCode.Ok));
        for(uint page=2;page<=140;page++)Assert.That(Get(reader,page),Is.EqualTo((page-2)%3==0?3:2));
        reader.Rollback();
    }

    [TestCase(Durability.Normal)][TestCase(Durability.Full)]
    public void ShortReadsTornBatchWritesAndSyncFailuresRetainDurableWal(Durability durability)
    {
        (MemoryVfs Fs,PagePager Pager) Fixture()
        {
            var fs=new MemoryVfs();var pager=PagePager.Open("/db",Options(512,durability) with{FullFileSync=true},fs);
            for(uint page=2;page<=280;page++)Put(pager,page,71);
            pager.Commit();fs.ClearOperations();return(fs,pager);
        }
        var (traceFs,tracePager)=Fixture();VfsOperation[] trace;
        using(tracePager){tracePager.Checkpoint(CheckpointMode.Truncate, batchPages: true);trace=traceFs.Operations.ToArray();}
        var targets=trace.Where(o=>(o.Kind==VfsOperationKind.Read && o.Path==System.IO.Path.GetFullPath("/db-wal") && o.Length>512) ||
            (o.Kind==VfsOperationKind.Write && o.Path==System.IO.Path.GetFullPath("/db")) || (o.Kind==VfsOperationKind.Sync && o.Path==System.IO.Path.GetFullPath("/db"))).ToArray();
        Assert.That(targets.Count(o=>o.Kind==VfsOperationKind.Write),Is.GreaterThan(1));
        foreach(var target in targets)
        foreach(bool after in new[]{false,true})
        {
            var (fs,pager)=Fixture();
            int skip=trace.TakeWhile(o=>o.Number!=target.Number).Count(o=>o.Kind==target.Kind && o.Path==target.Path);
            var kind=target.Kind==VfsOperationKind.Read?VfsFaultKind.ShortRead:
                target.Kind==VfsOperationKind.Write && !after?VfsFaultKind.TornWrite:VfsFaultKind.Error;
            fs.EnqueueFault(new(target.Kind,kind,ByteCount:Math.Max(0,Math.Min(target.Length-1,549)),Skip:skip,After:after,Path:target.Path));
            Assert.Catch(()=>pager.Checkpoint(CheckpointMode.Truncate, batchPages: true));
            fs.ClearFaults();fs.PersistPendingWrites();fs.Crash();try{pager.Dispose();}catch(IOException){}
            using var recovered=PagePager.Open("/db",Options(512),fs);
            Assert.That(recovered.PageCount,Is.EqualTo(280));
            for(uint page=2;page<=280;page++)Assert.That(Get(recovered,page),Is.EqualTo(71));
            recovered.Rollback();
            Assert.That(recovered.Checkpoint(CheckpointMode.Truncate, batchPages: true).Code,Is.EqualTo(ResultCode.Ok));
        }
    }
}
