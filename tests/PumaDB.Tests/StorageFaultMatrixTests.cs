using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Fault")]
public sealed class StorageFaultMatrixTests
{
    private static PagerOptions Options(Durability mode) => new()
    { Durability = mode, CheckpointOnClose = false, AutoCheckpointPages = 0, CachePages = 1, UndoMemoryBytes = 4096 };

    [TestCase(Durability.Normal,false,false), TestCase(Durability.Full,false,false)]
    [TestCase(Durability.Normal,true,false), TestCase(Durability.Full,true,false)]
    [TestCase(Durability.Normal,false,true), TestCase(Durability.Full,false,true)]
    [TestCase(Durability.Normal,true,true), TestCase(Durability.Full,true,true)]
    public void EveryObservedMultiPageCommitAndCheckpointMutationSurvivesBeforeAndAfterFaults(Durability mode,bool observer,bool batchPages)
    {
        // These three pages form a real native schema with two empty table leaves.
        // Marker bytes on leaves are in unused space; user_version marks page one.
        string dir = StorageTests.NewDirectory();
        byte[] fixture;
        try
        {
            string path = System.IO.Path.Combine(dir, "fixture.db");
            using (var native = new StorageTests.NativeChild(path))
                native.Run("PRAGMA page_size=4096; PRAGMA journal_mode=WAL; CREATE TABLE a(x); CREATE TABLE b(x); PRAGMA wal_checkpoint(TRUNCATE);");
            fixture = File.ReadAllBytes(path);
        }
        finally { Directory.Delete(dir, true); }
        Assert.That(fixture.Length, Is.EqualTo(3 * 4096));

        var traceFs = Setup(fixture, mode, observer, out var tracePager);
        VfsOperation[] trace;
        using (tracePager)
        {
            Stage(tracePager, 20); traceFs.ClearOperations();
            tracePager.Commit(); tracePager.Checkpoint(CheckpointMode.Truncate, batchPages);
            trace = traceFs.Operations.Where(o => o.Kind is VfsOperationKind.Write or VfsOperationKind.Sync or VfsOperationKind.Truncate or VfsOperationKind.DirectorySync).ToArray();
        }
        var writes=trace.Where(o=>o.Kind==VfsOperationKind.Write && o.Path==System.IO.Path.GetFullPath("/db")).ToArray();
        if(observer || !batchPages)Assert.That(writes.Length,Is.EqualTo(3),"Ordinary checkpoints and observers retain one boundary per page.");
        Assert.That(writes.All(o=>o.Offset%4096==0 && o.Length%4096==0),Is.True);
        Assert.That(writes.SelectMany(o=>Enumerable.Range((int)(o.Offset/4096),o.Length/4096)).Order(),
            Is.EqualTo(new[]{0,1,2}),"Every committed page must be copied exactly once, including batched writes.");
        foreach (bool after in new[] { false, true })
        for (int index = 0; index < trace.Length; index++)
        {
            var fs = Setup(fixture, mode, observer, out var p);
            Stage(p, 20); fs.ClearOperations();
            VfsOperation point = trace[index];
            // Undo names vary per transaction. Their writes also belong in the matrix.
            bool undo = point.Path.Contains("puma-undo-");
            int skip = trace.Take(index).Count(o => o.Kind == point.Kind && (undo || o.Path == point.Path));
            fs.EnqueueFault(new(point.Kind, Skip: skip, After: after, Path: undo ? null : point.Path));
            bool committed = false, injected = false;
            try { p.Commit(); committed = true; p.Checkpoint(CheckpointMode.Truncate, batchPages); }
            catch (VfsException) { injected = true; }
            Assert.That(injected, Is.True, $"Missed injection {mode} {point.Kind} {point.Path} after={after} occurrence={skip}");
            fs.ClearFaults(); fs.Crash();
            try { p.Dispose(); } catch (IOException) { }
            using var recovered = PagePager.Open("/db", Options(mode), fs);
            uint version = StorageTests.Version(recovered);
            Assert.That(version, Is.EqualTo(10U).Or.EqualTo(20U), $"{mode} {point.Kind} {point.Path} after={after}");
            for (uint page = 2; page <= 3; page++)
            {
                using var lease = recovered.ReadPage(page);
                Assert.That(lease.Span[100], Is.EqualTo((byte)version), $"Partial transaction on page {page}, {mode} {point.Kind} {point.Path} after={after}");
            }
            if (mode == Durability.Full && committed) Assert.That(version, Is.EqualTo(20));
            recovered.Rollback();
        }
        TestContext.WriteLine($"{mode}: injected before/after {trace.Length} observed mutations ({trace.Length * 2} histories).");
    }

    private static MemoryVfs Setup(byte[] fixture, Durability mode, bool observer, out PagePager p)
    {
        var fs = new MemoryVfs();
        using (var file = fs.Open("/db")) { file.Write(0, fixture); file.Sync(); }
        fs.SyncDirectory("/");
        p = PagePager.Open("/db", Options(mode) with{Observer=observer?static _=>{}:null}, fs);
        Stage(p, 10); p.Commit(); p.Checkpoint(CheckpointMode.Truncate);
        return fs;
    }

    private static void Stage(PagePager p, byte version)
    {
        StorageTests.SetVersion(p, version);
        for (uint number = 2; number <= 3; number++)
        {
            byte[] page;
            using (var lease = p.ReadPage(number)) page = lease.Span.ToArray();
            page[100] = version; p.WritePage(number, page);
        }
    }
}
