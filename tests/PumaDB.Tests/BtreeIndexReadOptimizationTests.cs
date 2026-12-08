using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeIndexReadOptimizationTests
{
    [Test]
    public void FormatMetadataFollowsWalSnapshotsAndSavepointRestore()
    {
        var fs = new MemoryVfs();
        var options = new PagerOptions { PageSize = 512, CachePages = 8, AutoCheckpointPages = 0, CheckpointOnClose = false };
        using var reader = PagePager.Open("/format-snapshots", options, fs);
        var tree = new BtreeDatabase(reader);
        uint root = tree.CreateTable();
        tree.UpsertTable(root, 1, RecordCodec.Encode([SqlValue.FromInteger(7)])); reader.Commit();
        Assert.That(tree.Encoding, Is.EqualTo(TextEncoding.Utf8)); reader.Rollback();
        using (var writer = PagePager.Open("/format-snapshots", options, fs))
        {
            var other = new BtreeDatabase(writer) { Encoding = TextEncoding.Utf16BigEndian };
            writer.Commit();
        }
        Assert.That(tree.Encoding, Is.EqualTo(TextEncoding.Utf16BigEndian));
        reader.Savepoint("format");
        tree.Encoding = TextEncoding.Utf16LittleEndian;
        Assert.That(tree.Encoding, Is.EqualTo(TextEncoding.Utf16LittleEndian));
        tree.UpsertTable(root, 2, RecordCodec.Encode([SqlValue.FromInteger(8)]));
        Assert.That(tree.Encoding, Is.EqualTo(TextEncoding.Utf16LittleEndian));
        reader.RollbackTo("format");
        Assert.That(tree.Encoding, Is.EqualTo(TextEncoding.Utf16BigEndian));
        Assert.That(tree.SeekTable(root, 1), Is.Not.Null);
        Assert.That(tree.SeekTable(root, 2), Is.Null);
    }

    [Test]
    public void FormatMetadataRefreshesAfterHeaderWritesRollbackAndEviction()
    {
        var fs=new MemoryVfs();
        using var pager=PagePager.Open("/format-cache",new(){PageSize=512,CachePages=1,AutoCheckpointPages=0,CheckpointOnClose=false},fs);
        var tree=new BtreeDatabase(pager);uint root=tree.CreateTable();
        tree.UpsertTable(root,1,RecordCodec.Encode([SqlValue.FromInteger(7)]));pager.Commit();
        Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code,Is.EqualTo(ResultCode.Ok));
        Assert.That(tree.Encoding,Is.EqualTo(TextEncoding.Utf8));
        tree.Encoding=TextEncoding.Utf16LittleEndian;
        Assert.That(tree.Encoding,Is.EqualTo(TextEncoding.Utf16LittleEndian));
        pager.Rollback();Assert.That(tree.Encoding,Is.EqualTo(TextEncoding.Utf8));
        byte[] header;using(var lease=pager.ReadPage(1))header=lease.Span.ToArray();
        using(pager.ReadPage(root)){}
        ulong image=pager.ImageVersion;
        using var file=fs.Open("/format-cache",create:false);
        // A reload is a new resident proof even if external damage did not
        // advance the logical snapshot. Match the uncached header accessor.
        header[59]=(byte)TextEncoding.Utf16BigEndian;file.Write(0,header);
        Assert.That(tree.Encoding,Is.EqualTo(TextEncoding.Utf16BigEndian));
        Assert.That(pager.ImageVersion,Is.EqualTo(image));
        using(pager.ReadPage(root)){}
        header[59]=0;file.Write(0,header);
        Assert.That(tree.Encoding,Is.EqualTo(TextEncoding.Utf8));
        Assert.That(tree.SeekTable(root,1),Is.Not.Null);
        pager.Interrupt();
        Assert.That(Assert.Throws<EngineException>(()=>_ = tree.Encoding)!.Code,Is.EqualTo(ResultCode.Interrupt));
        pager.ClearInterrupt();
    }

    [TestCase(TextEncoding.Utf8), TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void RepeatedPrefixSeeksKeepTheLeftmostDuplicateAcrossMutationAndRestore(TextEncoding encoding)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 8 });
        var tree = new BtreeDatabase(pager) { Encoding = encoding };
        uint root = tree.CreateIndex();
        KeyField[] fields = [new(BuiltinCollation.NoCase, true), default];
        byte[][] records = Enumerable.Range(1, 200)
            .Select(i => RecordCodec.Encode([SqlValue.FromText(i % 2 == 0 ? "DUP" : "dup"), SqlValue.FromInteger(i)], encoding)).ToArray();
        tree.ReplaceIndex(root, records, fields);
        pager.Commit();
        for (int i = 0; i < 3; i++)
            Assert.That(tree.SeekIndex(root, [SqlValue.FromText("DuP")], fields), Is.EqualTo(records[0]));
        byte[] owned = tree.SeekIndex(root, [SqlValue.FromText("DuP")], fields)!;
        Array.Fill(owned, (byte)255);
        Assert.That(tree.SeekIndex(root, [SqlValue.FromText("DuP")], fields), Is.EqualTo(records[0]));
        pager.Savepoint("before");
        Assert.That(tree.DeleteIndex(root, records[0], fields), Is.True);
        Assert.That(tree.SeekIndex(root, [SqlValue.FromText("DuP")], fields), Is.EqualTo(records[1]));
        pager.RollbackTo("before");
        Assert.That(tree.SeekIndex(root, [SqlValue.FromText("DuP")], fields), Is.EqualTo(records[0]));
        Assert.That(tree.SeekIndex(root, [SqlValue.FromText("missing")], fields), Is.Null);
    }

    [TestCase(1), TestCase(4)]
    public void OverflowIndexSeeksReleaseTheBasePagePinBeforeFollowingTheChain(int cachePages)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = cachePages });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateIndex();
        byte[] payload = Enumerable.Range(0, 5000).Select(i => unchecked((byte)(i * 41))).ToArray();
        byte[][] records = Enumerable.Range(1, 12)
            .Select(i => RecordCodec.Encode([SqlValue.FromInteger(i), SqlValue.FromBlob(payload), SqlValue.FromInteger(i)])).ToArray();
        tree.ReplaceIndex(root, records);
        pager.Commit();
        foreach (int key in new[] { 1, 12, 6, 3, 9, 1 })
            Assert.That(tree.SeekIndex(root, [SqlValue.FromInteger(key)]), Is.EqualTo(records[key - 1]));
        Assert.That(tree.SeekIndex(root, [SqlValue.FromInteger(13)]), Is.Null);
    }

    [Test]
    public void ReloadedIndexBytesAreFullyValidatedEvenWithinTheSamePagerImage()
    {
        var fs = new MemoryVfs();
        using var pager = PagePager.Open("/index-validation", new()
        {
            PageSize = 512, CachePages = 1, AutoCheckpointPages = 0, CheckpointOnClose = false,
        }, fs);
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateIndex();
        byte[][] records = Enumerable.Range(1, 8).Select(i => RecordCodec.Encode([SqlValue.FromInteger(i)])).ToArray();
        tree.ReplaceIndex(root, records);
        pager.Commit();
        Assert.That(pager.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
        Assert.That(tree.SeekIndex(root, [SqlValue.FromInteger(4)]), Is.EqualTo(records[3]));
        byte[] original;
        using (var lease = pager.ReadPage(root)) original = lease.Span.ToArray();
        byte[] corrupt = original.ToArray();
        corrupt[7] = (byte)(original[7] == 0 ? 1 : 0);
        ulong image = pager.ImageVersion;
        using var file = fs.Open("/index-validation", create: false);
        // Inject storage damage outside pager mutation to exercise eviction/
        // reload identity independently of logical transaction invalidation.
        file.Write(((long)root - 1) * 512, corrupt);
        using (pager.ReadPage(1)) { }
        Assert.That(pager.ImageVersion, Is.EqualTo(image));
        Assert.That(Assert.Throws<EngineException>(() => tree.SeekIndex(root, [SqlValue.FromInteger(4)]))!.Code,
            Is.EqualTo(ResultCode.Corrupt));
        file.Write(((long)root - 1) * 512, original);
        using (pager.ReadPage(1)) { }
        Assert.That(tree.SeekIndex(root, [SqlValue.FromInteger(4)]), Is.EqualTo(records[3]));
        Assert.That(pager.ImageVersion, Is.EqualTo(image));
    }
}
