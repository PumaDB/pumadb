using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture,NonParallelizable]
public sealed class M17UndoMigrationTests
{
    [TestCase(512,Durability.Normal)][TestCase(4096,Durability.Full)]
    public void BatchedMigrationPreservesSnapshotsAndRollsBackTornPrivateWrites(int size,Durability durability)
    {
        var options=new PagerOptions{PageSize=size,Durability=durability,UndoMemoryBytes=65536,
            CachePages=1,CheckpointOnClose=false,AutoCheckpointPages=0};
        void Put(PagePager pager,uint page,int value)
        {var bytes=new byte[size];BinaryPrimitives.WriteInt32BigEndian(bytes,value);pager.WritePage(page,bytes);}
        int Get(PagePager pager,uint page)
        {using var lease=pager.ReadPage(page);return BinaryPrimitives.ReadInt32BigEndian(lease.Span);}
        (MemoryVfs Fs,PagePager Pager) Fixture()
        {
            var fs=new MemoryVfs();var pager=PagePager.Open("/db",options,fs);
            for(uint page=2;page<=200;page++)Put(pager,page,1);
            pager.Commit();pager.Checkpoint(CheckpointMode.Truncate);fs.ClearOperations();return(fs,pager);
        }
        var (traceFs,tracePager)=Fixture();VfsOperation[] trace;
        using(tracePager)
        {
            for(uint page=2;page<=200;page++)Put(tracePager,page,2);
            trace=traceFs.Operations.ToArray();tracePager.Rollback();
        }
        var migration=trace.First(o=>o.Kind==VfsOperationKind.Write && o.Path.Contains("puma-undo-") && o.Length>size);
        int skip=trace.TakeWhile(o=>o.Number!=migration.Number).Count(o=>o.Kind==VfsOperationKind.Write);
        foreach(bool after in new[]{false,true})
        {
            var (fs,pager)=Fixture();using(pager)
            {
                fs.EnqueueFault(new(VfsOperationKind.Write,after?VfsFaultKind.Error:VfsFaultKind.TornWrite,
                    ByteCount:size+31,Skip:skip,After:after));
                Assert.Catch(()=>{for(uint page=2;page<=200;page++)Put(pager,page,2);});
                fs.ClearFaults();pager.Rollback();
                for(uint page=2;page<=200;page++)Assert.That(Get(pager,page),Is.EqualTo(1));
                pager.Rollback();
                for(uint page=2;page<=10;page++)Put(pager,page,2);
                pager.Savepoint("saved");
                for(uint page=2;page<=200;page++)Put(pager,page,3);
                Assert.That(pager.UndoSpilled,Is.True);
                pager.RollbackTo("saved");pager.ReleaseSavepoint("saved");pager.Commit();
                for(uint page=2;page<=200;page++)Assert.That(Get(pager,page),Is.EqualTo(page<=10?2:1));
                pager.Rollback();Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));
            }
        }
    }
}
