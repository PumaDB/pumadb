using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using NUnit.Framework;
using PumaDB.Maintenance;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

public sealed class PrivateMemoryLifetimeTests
{
    [Test]
    public void ReusedPrivateWalStorageNeverExposesPriorFileBytes()
    {
        byte[] payload=new byte[131079];Array.Fill(payload,(byte)0xD7);
        for(int attempt=0;attempt<4;attempt++)
        {
            var vfs=MemoryVfs.CreateEphemeral();
            using(var file=vfs.Open("/reuse-wal"))
            {
                file.Truncate(payload.Length);
                byte[] actual=new byte[payload.Length];file.Read(0,actual);
                Assert.That(actual,Is.All.Zero);
                file.Write(0,payload);
            }
            vfs.ReleasePrivateStorage();vfs.ReleasePrivateStorage();
        }
    }
    [TestCase(false)][TestCase(true)]
    public void PrivateWalChunksPreserveCrossBoundaryReadsHolesTruncationAndMapping(bool map)
    {
        var vfs=MemoryVfs.CreateEphemeral(3*65536);using var file=vfs.Open("/chunked-wal");
        byte[] expected=new byte[131089],payload=Enumerable.Range(0,100).Select(i=>(byte)i).ToArray();
        file.Write(65530,payload);payload.CopyTo(expected,65530);
        file.Write(131070,payload.AsSpan(0,19));payload.AsSpan(0,19).CopyTo(expected.AsSpan(131070));
        byte[] actual=new byte[expected.Length+17];Assert.That(file.Read(0,actual),Is.EqualTo(expected.Length));
        Assert.That(actual.AsSpan(0,expected.Length).ToArray(),Is.EqualTo(expected));Assert.That(actual.AsSpan(expected.Length).ToArray(),Is.All.Zero);
        file.Truncate(65533);expected.AsSpan(65533).Clear();file.Truncate(expected.Length);
        if(map){using var mapping=file.Map(0,16384,true);mapping.Bytes[25]=91;expected[25]=91;}
        Assert.That(file.Read(0,actual),Is.EqualTo(expected.Length));Assert.That(actual.AsSpan(0,expected.Length).ToArray(),Is.EqualTo(expected));
        file.Dispose();vfs.ReleasePrivateStorage();
    }
    private static SafeHandle[] Mappings(MemoryVfs vfs)
    {
        var files=(IDictionary)typeof(MemoryVfs).GetField("_files",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(vfs)!;
        return files.Values.Cast<object>().Select(node=>(SafeHandle?)node.GetType().GetField("_mappingStorage",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(node)).OfType<SafeHandle>().Distinct().ToArray();
    }

    [TestCase(false)][TestCase(true)]
    public void OwnedPagerAndDeserializedImageReleaseNativeMappingsOnClose(bool deserialize)
    {
        using var source=PagePager.CreateMemory();StorageTests.SetVersion(source,123);source.Commit();
        var pager=deserialize?DatabaseImage.Deserialize(DatabaseImage.Serialize(source)):PagePager.CreateMemory();
        try
        {
            StorageTests.SetVersion(pager,456);pager.Commit();
            var vfs=(MemoryVfs)pager.Vfs;
            Assert.That(Mappings(vfs),Is.Empty,"Private WAL indexes should rent only their heap blocks.");
            // Exercise any other native mapping owned by this private filesystem.
            using(var file=vfs.Open("/extra-mapping"))using(var mapping=file.Map(0,4096,true))mapping.Bytes[0]=1;
            var handles=Mappings(vfs);
            Assert.That(handles,Is.Not.Empty);Assert.That(handles.All(h=>!h.IsClosed),Is.True);
            pager.Dispose();pager.Dispose();
            Assert.That(handles.All(h=>h.IsClosed),Is.True,"Close must release native storage without waiting for GC/finalization.");
            Assert.Throws<ObjectDisposedException>(()=>vfs.Open("/reopened"));
            GC.KeepAlive(pager);GC.KeepAlive(vfs);
        }
        finally{pager.Dispose();}
    }

    [Test]
    public void PrivateHeapIndexGrowsAcrossRegionsAndRetainsRollbackAndCheckpointSemantics()
    {
        using var pager=PagePager.CreateMemory(new(){AutoCheckpointPages=0});
        for(uint i=1;i<=4070;i++){StorageTests.SetVersion(pager,i);pager.Commit();}
        Assert.That(StorageTests.Version(pager),Is.EqualTo(4070));pager.Rollback();
        StorageTests.SetVersion(pager,9999);pager.Rollback();
        Assert.That(StorageTests.Version(pager),Is.EqualTo(4070));pager.Rollback();
        Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code,Is.EqualTo(PumaDB.Core.ResultCode.Ok));
        Assert.That(StorageTests.Version(pager),Is.EqualTo(4070));
        Assert.That(Mappings((MemoryVfs)pager.Vfs),Is.Empty);
    }

    [Test]
    public void PrivateUnlinkedMappingSurvivesOwnerAndFileUntilItsLastLeaseCloses()
    {
        var pager=PagePager.CreateMemory();StorageTests.SetVersion(pager,1);pager.Commit();
        var vfs=(MemoryVfs)pager.Vfs;var file=vfs.Open("/held-map");var mapping=file.Map(0,4096,true);
        var handles=Mappings(vfs);
        try
        {
            mapping.Bytes[17]=91;vfs.Delete("/held-map");pager.Dispose();
            Assert.That(mapping.Bytes[17],Is.EqualTo(91));file.Dispose();
            Assert.That(mapping.Bytes[17],Is.EqualTo(91));Assert.That(handles.Any(h=>!h.IsClosed),Is.True);
            mapping.Dispose();mapping.Dispose();
            Assert.That(handles.All(h=>h.IsClosed),Is.True);
        }
        finally{mapping.Dispose();file.Dispose();pager.Dispose();}
    }

    [Test]
    public void CallerOwnedMemoryFilesystemRetainsMappingsAndContentsAcrossPagerCloses()
    {
        var vfs=new MemoryVfs();SafeHandle[] handles;
        using(var pager=PagePager.Open("/shared",new(){CheckpointOnClose=false},vfs))
        {StorageTests.SetVersion(pager,789);pager.Commit();handles=Mappings(vfs);Assert.That(handles,Is.Not.Empty);}
        Assert.That(handles.All(h=>!h.IsClosed),Is.True);
        using(var reopened=PagePager.Open("/shared",new(){CheckpointOnClose=false},vfs))
            Assert.That(StorageTests.Version(reopened),Is.EqualTo(789));
        // Public crash semantics still own invalidation and native-map release.
        vfs.Crash();Assert.That(handles.All(h=>h.IsClosed),Is.True);
    }
}
