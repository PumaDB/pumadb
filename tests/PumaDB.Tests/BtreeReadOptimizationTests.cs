using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeReadOptimizationTests
{
    [TestCase(512, 1, false)] [TestCase(512, 64, false)]
    [TestCase(4096, 1, false)] [TestCase(4096, 64, false)]
    [TestCase(512, 1, true)] [TestCase(512, 64, true)]
    [TestCase(4096, 1, true)] [TestCase(4096, 64, true)]
    public void ReadCursorContinuesAcrossOtherRootWritesAndRestoresAfterCurrentTreeChanges(int pageSize,int cachePages,bool reverse)
    {
        using var pager=PagePager.CreateMemory(new(){PageSize=pageSize,CachePages=cachePages,UndoMemoryBytes=16384});
        var tree=new BtreeDatabase(pager);uint root=tree.CreateTable(),other=tree.CreateTable();
        var expected=new SortedDictionary<long,byte[]>();
        for(int i=1;i<=400;i++)
        {
            byte[] value=Enumerable.Repeat((byte)i,i%19==0?1700:31).ToArray();
            expected[i*10]=value;tree.UpsertTable(root,i*10,value);
        }
        pager.Commit();
        var cursor=tree.CreateReadCursor(root);
        Assert.That(reverse?cursor.LastPosition():cursor.SeekPosition(long.MinValue),Is.True);
        int visits=0;
        do
        {
            byte[] value=cursor.CurrentRecord(out long key).ToArray();
            Assert.That(value,Is.EqualTo(expected[key]));
            visits++;
            // Writes, splits and overflow allocations in the destination
            // must not force a source seek within an unchanged resident leaf.
            tree.UpsertTable(other,visits,Enumerable.Repeat((byte)visits,visits%13==0?2300:47).ToArray());
            long neighbor=key+(reverse?-10:10);
            if(visits%17==0 && expected.ContainsKey(neighbor))
            {tree.DeleteTable(root,neighbor);expected.Remove(neighbor);}
            if(visits%23==0)
            {
                long inserted=key+(reverse?-1:1);
                expected[inserted]=[(byte)visits];tree.UpsertTable(root,inserted,expected[inserted]);
            }
            if(visits%31==0)
            {
                pager.Savepoint("restore");tree.DeleteTable(root,key);tree.UpsertTable(root,key+1,[99]);
                pager.RollbackTo("restore");pager.ReleaseSavepoint("restore");
            }
            if(visits%37==0)pager.ReleaseCache();
            var next=expected.Keys.Where(k=>reverse?k<key:k>key);
            long? wanted=reverse?next.Select(k=>(long?)k).LastOrDefault():next.Select(k=>(long?)k).FirstOrDefault();
            bool found=reverse?cursor.PreviousBefore(key):cursor.NextAfter(key);
            Assert.That(found,Is.EqualTo(wanted.HasValue));
            if(!found)break;
            Assert.That(cursor.CurrentRowid(),Is.EqualTo(wanted!.Value));
            Assert.That(visits,Is.LessThan(500));
        }while(true);
        Assert.That(visits,Is.GreaterThan(350));
        Assert.That(tree.IntegrityCheck([1,root,other]),Is.Empty);
    }

    [TestCase(512), TestCase(4096)]
    public void IndexEditsBetweenPositionedTableReadsAndOverwritesPreserveBothLeaves(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 1, UndoMemoryBytes = 0 });
        var tree = new BtreeDatabase(pager); uint table = tree.CreateTable(), index = tree.CreateIndex();
        byte[] original = RecordCodec.Encode([SqlValue.FromBlob(new byte[40])]);
        byte[] changed = RecordCodec.Encode([SqlValue.FromBlob(Enumerable.Repeat((byte)231, 40).ToArray())]);
        byte[] Key(long key) => RecordCodec.Encode([SqlValue.FromInteger(key), SqlValue.FromInteger(key)]);
        for (long key = 1; key <= 800; key++)
        { tree.UpsertTable(table, key, original); tree.InsertIndex(index, Key(key)); }
        pager.Savepoint("before");
        for (long key = 1; key <= 300; key++)
        {
            Assert.That(tree.SeekTable(table, key)!.Value.Record, Is.EqualTo(original));
            Assert.That(tree.SeekTable(table, key + 500)!.Value.Record, Is.EqualTo(original));
            // Leaf and interior key deletions, replacement inserts and cache
            // recycling all occur between position capture and table overwrite.
            Assert.That(tree.DeleteIndex(index, Key(key)), Is.True);
            tree.InsertIndex(index, Key(-key));
            tree.UpsertTable(table, key, changed);
            tree.UpsertTable(table, key + 500, changed);
            if (key % 47 == 0) pager.Spill();
        }
        Assert.That(tree.IntegrityCheck([1, table, index]), Is.Empty);
        foreach (var row in tree.ReadTable(table))
            Assert.That(row.Record, Is.EqualTo(row.RowId <= 300 || row.RowId > 500 ? changed : original));
        pager.RollbackTo("before");
        Assert.That(tree.ReadTable(table).All(row => row.Record.AsSpan().SequenceEqual(original)), Is.True);
        Assert.That(tree.ReadIndex(index), Is.EqualTo(Enumerable.Range(1, 800).Select(key => Key(key)).ToArray()));
        Assert.That(tree.ContainsTableRow(table, 1), Is.True);
        Assert.That(tree.ContainsTableRow(table, 800), Is.True);
        byte[] broken;
        using (var page = pager.ReadPage(table)) broken = page.Span.ToArray();
        broken[0] = 0; pager.WritePage(table, broken);
        tree.InsertIndex(index, Key(801));
        Assert.That(Assert.Throws<EngineException>(() => tree.UpsertTable(table, 1, changed))!.Code, Is.EqualTo(ResultCode.Corrupt));
        pager.RollbackTo("before");
        Assert.That(tree.IntegrityCheck([1, table, index]), Is.Empty);
    }

    [TestCase(512), TestCase(4096)]
    public void AlternateLeavesOfOneRootTrackMovesSplitsRollbackAndDirectWrites(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 1 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        byte[] Record(long key) => RecordCodec.Encode([SqlValue.FromInteger(key), SqlValue.FromBlob(new byte[40])]);
        for (long key = 1; key <= 320; key++) tree.UpsertTable(root, key, Record(key));
        pager.Savepoint("before");
        for (long key = 1; key <= 300; key++)
        {
            Assert.That(tree.SeekTable(root, key)!.Value.Record, Is.EqualTo(Record(key)));
            Assert.That(tree.ContainsTableRow(root, key + 1000), Is.False);
            Assert.That(tree.DeleteTable(root, key), Is.True);
            tree.UpsertTable(root, key + 1000, Record(key + 1000));
            Assert.That(tree.ContainsTableRow(root, key), Is.False);
            Assert.That(tree.SeekTable(root, key + 1000)!.Value.Record, Is.EqualTo(Record(key + 1000)));
        }
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
        pager.RollbackTo("before");
        Assert.That(tree.ContainsTableRow(root, 1), Is.True);
        Assert.That(tree.ContainsTableRow(root, 320), Is.True);
        Assert.That(tree.ContainsTableRow(root, 1300), Is.False);
        byte[] broken;
        using (var page = pager.ReadPage(root)) broken = page.Span.ToArray();
        broken[0] = 0;
        pager.WritePage(root, broken);
        Assert.That(Assert.Throws<EngineException>(() => tree.ContainsTableRow(root, 1))!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(Assert.Throws<EngineException>(() => tree.ContainsTableRow(root, 320))!.Code, Is.EqualTo(ResultCode.Corrupt));
        pager.RollbackTo("before");
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
    }

    [TestCase(512), TestCase(65536)]
    public void ConsecutiveRowidSeeksRespectHolesSignedBoundariesAndRollback(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 1 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        long[] keys = [long.MinValue, long.MinValue + 1, -2, -1, 0, 1, 3, 126, 127, 128, 16383, 16384, long.MaxValue - 1, long.MaxValue];
        foreach (long key in keys) tree.UpsertTable(root, key, BitConverter.GetBytes(key));
        pager.Savepoint("s");
        foreach (long key in keys)
        {
            Assert.That(tree.SeekTable(root, key)!.Value.Record, Is.EqualTo(BitConverter.GetBytes(key)));
            if (key != long.MaxValue)
                Assert.That(tree.ContainsTableRow(root, key + 1), Is.EqualTo(keys.Contains(key + 1)));
        }
        tree.DeleteTable(root, 127);
        Assert.That(tree.ContainsTableRow(root, 126), Is.True);
        Assert.That(tree.ContainsTableRow(root, 127), Is.False);
        Assert.That(tree.ContainsTableRow(root, 128), Is.True);
        pager.RollbackTo("s");
        Assert.That(tree.ContainsTableRow(root, 126), Is.True);
        Assert.That(tree.SeekTable(root, 127)!.Value.Record, Is.EqualTo(BitConverter.GetBytes(127L)));
        Assert.That(tree.SeekTable(root, 128)!.Value.Record, Is.EqualTo(BitConverter.GetBytes(128L)));
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
    }

    [TestCase(512), TestCase(4096)]
    public void AlternateTablePositionsSurviveOtherRootEditsButNotRollbackOrDirectWrites(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 1 });
        var tree = new BtreeDatabase(pager);
        uint first = tree.CreateTable(), second = tree.CreateTable(), index = tree.CreateIndex();
        byte[] payload = RecordCodec.Encode([SqlValue.FromBlob(new byte[64])]);
        for (int i = 1; i <= 300; i++)
        {
            if (i == 151) pager.Savepoint("half");
            Assert.That(tree.ContainsTableRow(first, i), Is.False);
            tree.InsertIndex(index, RecordCodec.Encode([SqlValue.FromInteger(i)]));
            tree.UpsertTable(first, i, payload);
            Assert.That(tree.ContainsTableRow(second, i), Is.False);
            tree.UpsertTable(second, i, payload);
            Assert.That(tree.ContainsTableRow(first, i), Is.True);
            Assert.That(tree.ContainsTableRow(second, i), Is.True);
        }
        pager.RollbackTo("half");
        Assert.That(tree.ContainsTableRow(first, 300), Is.False);
        Assert.That(tree.ContainsTableRow(second, 300), Is.False);
        Assert.That(tree.ContainsTableRow(first, 150), Is.True);
        Assert.That(tree.ContainsTableRow(second, 150), Is.True);
        Assert.That(tree.ReadTable(first).Count, Is.EqualTo(150));
        Assert.That(tree.ReadTable(second).Count, Is.EqualTo(150));
        Assert.That(tree.ReadIndex(index).Count, Is.EqualTo(150));
        byte[] broken;
        using (var page = pager.ReadPage(first)) broken = page.Span.ToArray();
        broken[0] = 0;
        pager.WritePage(first, broken);
        tree.InsertIndex(index, RecordCodec.Encode([SqlValue.FromInteger(999)]));
        Assert.That(Assert.Throws<EngineException>(() => tree.ContainsTableRow(first, 150))!.Code, Is.EqualTo(ResultCode.Corrupt));
        pager.RollbackTo("half");
        Assert.That(tree.ContainsTableRow(first, 150), Is.True);
        Assert.That(tree.ContainsTableRow(second, 150), Is.True);
        Assert.That(tree.IntegrityCheck([1, first, second, index]), Is.Empty);
    }

    [Test]
    public void ReusedExistenceComparisonTracksWritesRollbackAndNewWalSnapshots()
    {
        var vfs = new MemoryVfs();
        using var writer = PagePager.Open("/exists-position", new() { PageSize = 512, CachePages = 1, AutoCheckpointPages = 0 }, vfs);
        var writeTree = new BtreeDatabase(writer); uint root = writeTree.CreateTable();
        for (int i = 1; i <= 200; i++) writeTree.UpsertTable(root, i, [(byte)i]);
        writer.Commit();
        using var reader = PagePager.Open("/exists-position", new() { CachePages = 1, AutoCheckpointPages = 0 }, vfs);
        var readTree = new BtreeDatabase(reader);
        Assert.That(readTree.ContainsTableRow(root, 200), Is.True);
        Assert.That(readTree.ContainsTableRow(root, 200), Is.True);
        Assert.That(readTree.ContainsTableRow(root, 201), Is.False);
        Assert.That(readTree.ContainsTableRow(root, 202), Is.False);
        writeTree.UpsertTable(root, 201, [1]); writer.Commit();
        Assert.That(readTree.ContainsTableRow(root, 201), Is.False, "A held snapshot retains its absence proof.");
        reader.Rollback();
        Assert.That(readTree.ContainsTableRow(root, 201), Is.True, "A new snapshot must refresh before using cursor state.");
        readTree.UpsertTable(root, 202, [2]);
        Assert.That(readTree.ContainsTableRow(root, 202), Is.True);
        reader.Savepoint("s"); readTree.DeleteTable(root, 202);
        Assert.That(readTree.ContainsTableRow(root, 202), Is.False);
        reader.RollbackTo("s");
        Assert.That(readTree.ContainsTableRow(root, 202), Is.True);
        reader.Rollback();
        Assert.That(readTree.ContainsTableRow(root, 202), Is.False);
        reader.Interrupt();
        Assert.That(Assert.Throws<EngineException>(() => readTree.ContainsTableRow(root, 202))!.Code, Is.EqualTo(ResultCode.Interrupt));
    }

    [Test]
    public void OwnedCursorRecordsSurviveOnePageCacheEvictionAndCallerMutation()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 1 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable(), other = tree.CreateTable();
        byte[] overflow = Enumerable.Range(0, 3000).Select(i => (byte)i).ToArray();
        tree.ReplaceTable(root, Enumerable.Range(1, 64).Select(i => new BtreeRow(i, i % 7 == 0 ? overflow : new byte[] { (byte)i })));
        tree.UpsertTable(other, 1, overflow); pager.Commit();
        var cursor = tree.OpenTableCursor(root);
        var held = new List<(long Id, byte[] Record)>();
        while (cursor.MoveNext())
        {
            var row = cursor.Current!.Value; held.Add((row.RowId, row.Record));
            _ = tree.SeekTable(other, 1); // Evict cursor/header entries, including after overflow reads.
        }
        Assert.That(held.Count, Is.EqualTo(64));
        foreach (var row in held)
        {
            Assert.That(row.Record, Is.EqualTo(row.Id % 7 == 0 ? overflow : new byte[] { (byte)row.Id }));
            row.Record.AsSpan().Fill(239);
        }
        Assert.That(cursor.Last(), Is.True);
        for (long id = 64; id > 0; id--)
        {
            Assert.That(cursor.Current!.Value.RowId, Is.EqualTo(id));
            Assert.That(cursor.Current.Value.Record, Is.EqualTo(id % 7 == 0 ? overflow : new byte[] { (byte)id }));
            _ = tree.SeekTable(other, 1);
            Assert.That(cursor.MovePrevious(), Is.EqualTo(id != 1));
        }
    }

    [TestCase(1), TestCase(128)]
    public void RandomParentBoundsPreserveGapsAndNeighborEditsAcrossDeepTrees(int cachePages)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = cachePages, UndoMemoryBytes = 0 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateTable();
        long[] keys = [long.MinValue, -(1L << 40), ..Enumerable.Range(-300, 601).Select(i => i * 257L), 1L << 40, long.MaxValue];
        byte[] Payload(long key) => Enumerable.Range(0, 39 + (int)((ulong)key % 83))
            .Select(i => unchecked((byte)(key + i * 37))).ToArray();
        tree.ReplaceTable(root, keys.Select(key => new BtreeRow(key, Payload(key))));
        pager.Commit(); pager.Savepoint("before");
        long[] shuffled = keys.ToArray(); new Random(7314).Shuffle(shuffled);
        foreach (long key in shuffled)
        {
            Assert.That(tree.SeekTable(root, key)!.Value.Record, Is.EqualTo(Payload(key)));
            if (key == long.MaxValue) continue;
            Assert.That(tree.SeekTable(root, key + 1), Is.Null);
        }
        // Mutations consume positions established by the checked read path.
        // Gaps on either side of parent separators cannot reuse a wrong leaf.
        foreach (long key in shuffled.Take(40).Where(key => key != long.MaxValue))
        {
            _ = tree.SeekTable(root, key);
            tree.UpsertTable(root, key + 1, [19, 37]);
            Assert.That(tree.SeekTable(root, key)!.Value.Record, Is.EqualTo(Payload(key)));
            Assert.That(tree.SeekTable(root, key + 1)!.Value.Record, Is.EqualTo(new byte[] { 19, 37 }));
        }
        pager.RollbackTo("before");
        Assert.That(tree.ReadTable(root).Select(row => row.RowId), Is.EqualTo(keys));
        Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
    }

    [TestCase(512), TestCase(4096)]
    public void ParsedSeekCandidatesPreserveRowidBoundariesAndOwnedPayloads(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 128 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        long[] keys = [long.MinValue, -129, -128, -1, 0, 1, 127, 128, 16383, 16384, long.MaxValue];
        int[] lengths = [0, 1, 2, 3, 63, 64, 127, 128, 1000, 5000, 25];
        var rows = keys.Select((key, index) => new BtreeRow(key,
            Enumerable.Range(0, lengths[index]).Select(i => unchecked((byte)(i * 37 + index))).ToArray())).ToArray();
        tree.ReplaceTable(root, rows);
        pager.Commit();

        foreach (BtreeRow expected in rows)
        {
            BtreeRow actual = tree.SeekTable(root, expected.RowId)!.Value;
            Assert.That(actual.RowId, Is.EqualTo(expected.RowId));
            Assert.That(actual.Record, Is.EqualTo(expected.Record));
            Array.Fill(actual.Record, (byte)239);
            Assert.That(tree.SeekTable(root, expected.RowId)!.Value.Record, Is.EqualTo(expected.Record));
        }
        foreach (long missing in new long[] { long.MinValue + 1, -130, -2, 2, 126, 129, long.MaxValue - 1 })
            Assert.That(tree.SeekTable(root, missing), Is.Null);
        var cursor = tree.OpenTableCursor(root);
        Assert.That(cursor.Seek(129), Is.True);
        Assert.That(cursor.Current!.Value.RowId, Is.EqualTo(16383));
        Assert.That(cursor.Current.Value.Record, Is.EqualTo(rows[8].Record));
        Assert.That(tree.LastRowId(root), Is.EqualTo(long.MaxValue));
    }

    [Test]
    public void ReadingOverflowPayloadDoesNotCloneEveryOverflowPage()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512, CachePages = 256 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] payload = Enumerable.Range(0, 40_000).Select(i => unchecked((byte)(i * 53))).ToArray();
        tree.ReplaceTable(root, [new(7, payload)]);
        pager.Commit();
        for (int i = 0; i < 10; i++) tree.ReadTable(root);
        long before = GC.GetAllocatedBytesForCurrentThread();
        IReadOnlyList<BtreeRow> rows = [];
        for (int i = 0; i < 10; i++) rows = tree.ReadTable(root);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        // Includes the required 40 KB owned result plus leases, cycle tracking,
        // and root decoding; a second full chain of page copies exceeds this.
        Assert.That(allocated, Is.LessThan(10L * (payload.Length + 16_000)));
        Assert.That(rows.Single().Record, Is.EqualTo(payload));
        Array.Fill(rows[0].Record, (byte)240);
        Assert.That(tree.ReadTable(root).Single().Record, Is.EqualTo(payload));
    }

    [Test]
    public void PooledOccupancyScratchPreservesFragmentChecksAndRecoversAfterFailure()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 4096 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        tree.ReplaceTable(root, Enumerable.Range(1, 256).Select(i => new BtreeRow(i, [(byte)i, 2, 3, 4])));
        pager.Commit();
        Assert.That(tree.ReadTable(root).Count, Is.EqualTo(256));
        byte[] original;
        using (var lease = pager.ReadPage(root)) original = lease.Span.ToArray();
        Assert.That(original[0], Is.EqualTo(13));
        Assert.That(BinaryPrimitives.ReadUInt16BigEndian(original.AsSpan(3)), Is.GreaterThan(128));
        byte[] corrupt = original.ToArray();
        corrupt[7] = (byte)(original[7] == 0 ? 1 : 0);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            pager.WritePage(root, corrupt);
            Assert.That(Assert.Throws<EngineException>(() => tree.ReadTable(root))!.Code, Is.EqualTo(ResultCode.Corrupt));
            pager.Rollback();
            Assert.That(tree.ReadTable(root).Select(row => row.RowId), Is.EqualTo(Enumerable.Range(1, 256).Select(i => (long)i)));
        }
    }

    [Test]
    public void FullNodeReadsStillRejectOverlappingCellsWithDistinctOrderedRowids()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] page = new byte[512];
        page[0] = 13;
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(3), 2);
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(5), 502);
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(8), 502);
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(10), 506);
        page[502] = 4; page[503] = 1;
        page[506] = 4; page[507] = 2;
        pager.WritePage(root, page);
        Assert.That(Assert.Throws<EngineException>(() => tree.ReadTable(root))!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(Assert.Throws<EngineException>(() => tree.OpenTableCursor(root).First())!.Code, Is.EqualTo(ResultCode.Corrupt));
    }

    [Test]
    public void CursorParentCycleDetectionRemainsBounded()
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = 512 });
        var tree = new BtreeDatabase(pager);
        uint root = tree.CreateTable();
        byte[] page = new byte[512];
        page[0] = 5;
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(5), 512);
        BinaryPrimitives.WriteUInt32BigEndian(page.AsSpan(8), root);
        pager.WritePage(root, page);
        var cursor = tree.OpenTableCursor(root);
        Assert.That(Assert.Throws<EngineException>(() => cursor.First())!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(Assert.Throws<EngineException>(() => cursor.Last())!.Code, Is.EqualTo(ResultCode.Corrupt));
    }
}
