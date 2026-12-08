using NUnit.Framework;
using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Interop")]
public sealed class BtreeStructuralDeleteTests
{
    [TestCase(512, 80), TestCase(1024, 180)]
    public void SchemaRootRetainsAnOversizedChildUntilItsFinalRecordIsDeleted(int pageSize,int recordSize)
    {
        string path=Path.Combine(Path.GetTempPath(),"pumadb-schema-prune-"+Guid.NewGuid().ToString("N")+".db");
        var options=new PagerOptions{PageSize=pageSize,CachePages=1,UndoMemoryBytes=0,AutoCheckpointPages=0};
        try
        {
            using(var pager=PagePager.Open(path,options))
            {
                var tree=new BtreeDatabase(pager);
                uint left=tree.CreateTable(),right=tree.CreateTable();
                for(int i=1;i<=6;i++)
                {
                    string name="v"+i,sql="CREATE VIEW "+name+" AS SELECT "+i+" /*";
                    byte[] Encode(string text)=>RecordCodec.Encode([SqlValue.FromText("view"),SqlValue.FromText(name),SqlValue.FromText(name),SqlValue.FromInteger(0),SqlValue.FromText(text)]);
                    sql+=new string('x',recordSize-Encode(sql+"*/").Length)+"*/";
                    tree.UpsertTable(i==1?left:right,i,Encode(sql));
                }
                // Build the valid two-child shape directly so this boundary
                // does not depend on the insertion algorithm's fill policy.
                byte[] rootBytes;using(var lease=pager.ReadPage(1))rootBytes=lease.Span.ToArray();
                rootBytes.AsSpan(100).Clear();rootBytes[100]=5;
                BinaryPrimitives.WriteUInt16BigEndian(rootBytes.AsSpan(103),1);
                BinaryPrimitives.WriteUInt16BigEndian(rootBytes.AsSpan(105),(ushort)(pageSize-5));
                BinaryPrimitives.WriteUInt32BigEndian(rootBytes.AsSpan(108),right);
                BinaryPrimitives.WriteUInt16BigEndian(rootBytes.AsSpan(112),(ushort)(pageSize-5));
                BinaryPrimitives.WriteUInt32BigEndian(rootBytes.AsSpan(pageSize-5),left);rootBytes[^1]=1;
                pager.WritePage(1,rootBytes);
                tree.SchemaCookie++;
                pager.Savepoint("before");
                bool retained=false;
                for(int pass=0;pass<2;pass++)
                {
                    for(int i=1;i<=6;i++)
                    {
                        Assert.That(tree.DeleteTable(1,i),Is.True);
                        Assert.That(tree.ReadTable(1).Select(r=>r.RowId),Is.EqualTo(Enumerable.Range(i+1,6-i).Select(n=>(long)n)));
                        Assert.That(tree.IntegrityCheck(),Is.Empty);
                        using var root=pager.ReadPage(1);
                        if(root.Span[100]==5 && BinaryPrimitives.ReadUInt16BigEndian(root.Span[103..])==0)retained=true;
                    }
                    pager.Spill();pager.RollbackTo("before");
                    Assert.That(tree.ReadTable(1),Has.Count.EqualTo(6));
                }
                Assert.That(retained,Is.True,"Exercise page 1's single child that does not fit beside its 100-byte header.");
                pager.ReleaseSavepoint("before");
                tree.DeleteTable(1,1);
                pager.Commit();pager.Checkpoint(CheckpointMode.Truncate);
            }
            using(var native=new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text,Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT count(*) FROM sqlite_schema").Rows[0][0].Integer,Is.EqualTo(5));
                Assert.That(native.Query("SELECT * FROM v6").Rows[0][0].Integer,Is.EqualTo(6));
            }
        }
        finally{foreach(string suffix in new[]{"","-wal","-shm"})File.Delete(path+suffix);}
    }

    [TestCase(512, false, 20, true), TestCase(512, true, 250, true), TestCase(4096, true, 0, true)]
    [TestCase(512, false, 0, true), TestCase(4096, false, 0, true)]
    [TestCase(512, false, 20, false), TestCase(512, true, 800, false), TestCase(4096, true, 0, false)]
    public void PredecessorsEmptyChildrenAndRootCollapsePreserveNativeFiles(int pageSize, bool autoVacuum, int payload, bool index)
    {
        string path = Path.Combine(Path.GetTempPath(), "pumadb-index-delete-" + Guid.NewGuid().ToString("N") + ".db");
        int count = pageSize == 512 ? 300 : 1500;
        var options = new PagerOptions { PageSize = pageSize, CachePages = 4, AutoCheckpointPages = 0, CheckpointOnClose = false };
        try
        {
            uint root;
            using (var native = new NativeDatabase(path))
            {
                native.Execute($"PRAGMA page_size={pageSize}; PRAGMA auto_vacuum={(autoVacuum ? 2 : 0)}; PRAGMA journal_mode=WAL; CREATE TABLE t(k INTEGER PRIMARY KEY,v BLOB){(index ? " WITHOUT ROWID" : "")}; WITH RECURSIVE x(n) AS(VALUES(1) UNION ALL SELECT n+1 FROM x WHERE n<{count}) INSERT INTO t SELECT n,zeroblob({payload}+n%7) FROM x;");
                root = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Rows[0][0].Integer;
            }
            byte[] Record(int key) => RecordCodec.Encode([index ? SqlValue.FromInteger(key) : SqlValue.Null, SqlValue.FromBlob(new byte[payload + key % 7])]);
            int[] keys = Enumerable.Range(1, count).OrderBy(i => (i * 7919) % (count + 1)).ToArray();
            using (var pager = PagePager.Open(path, options))
            {
                var tree = new BtreeDatabase(pager); pager.Savepoint("restore");
                using (var pinned = pager.ReadPage(root))
                {
                    byte[] before = pinned.Span.ToArray();
                    foreach (int key in keys.Take(100)) Assert.That(index ? tree.DeleteIndex(root, Record(key)) : tree.DeleteTable(root, key), Is.True);
                    Assert.That(pinned.Span.ToArray(), Is.EqualTo(before));
                }
                pager.Spill(); pager.RollbackTo("restore"); pager.ReleaseSavepoint("restore");
                Assert.That((index ? tree.ReadIndex(root).Count : tree.ReadTable(root).Count), Is.EqualTo(count));
                var remaining = keys.ToHashSet();
                foreach (int key in keys[..^4])
                {
                    Assert.That(index ? tree.DeleteIndex(root, Record(key)) : tree.DeleteTable(root, key), Is.True); remaining.Remove(key);
                    if (remaining.Count % 37 == 0)
                    {
                        Assert.That(tree.IntegrityCheck(), Is.Empty);
                        Assert.That(index ? tree.ReadIndex(root) : tree.ReadTable(root).Select(r => r.Record).ToArray(), Is.EqualTo(remaining.Order().Select(Record).ToArray()));
                    }
                }
                Assert.That(tree.IntegrityCheck(), Is.Empty); pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                var rows = native.Query("SELECT k,length(v) FROM t ORDER BY k").Rows;
                Assert.That(rows.Select(r => r[0].Integer), Is.EqualTo(keys[^4..].Order().Select(i => (long)i)));
                Assert.That(rows.Select(r => r[1].Integer), Is.EqualTo(keys[^4..].Order().Select(i => (long)payload + i % 7)));
            }
            using (var pager = PagePager.Open(path, options))
            {
                var tree = new BtreeDatabase(pager);
                foreach (int key in keys[^4..]) Assert.That(index ? tree.DeleteIndex(root, Record(key)) : tree.DeleteTable(root, key), Is.True);
                Assert.That(index ? tree.ReadIndex(root) : tree.ReadTable(root).Select(r => r.Record).ToArray(), Is.Empty); Assert.That(tree.IntegrityCheck(), Is.Empty);
                pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT count(*) FROM t").Rows[0][0].Integer, Is.Zero);
            }
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }

    [TestCase(512), TestCase(4096)]
    public void EmptyLeafMergesSurviveSinglePageCacheRecyclingAndSpilledRollback(int pageSize)
    {
        using var pager = PagePager.CreateMemory(new() { PageSize = pageSize, CachePages = 1, UndoMemoryBytes = 0 });
        var tree = new BtreeDatabase(pager); uint root = tree.CreateIndex();
        byte[][] records = Enumerable.Range(1, 750).Select(i => RecordCodec.Encode([
            SqlValue.FromInteger(i), SqlValue.FromInteger(i * 17L)])).ToArray();
        foreach (byte[] record in records) tree.InsertIndex(root, record);
        pager.Savepoint("before");
        // Ascending, descending and alternating edges exercise both sibling
        // choices and interior predecessor replacement as leaves become empty.
        foreach (int pass in new[] { 0, 1, 2 })
        {
            IEnumerable<int> keys = pass switch
            {
                0 => Enumerable.Range(0, records.Length),
                1 => Enumerable.Range(0, records.Length).Reverse(),
                _ => Enumerable.Range(0, records.Length).Select(i => i % 2 == 0 ? i / 2 : records.Length - 1 - i / 2),
            };
            foreach (int i in keys) Assert.That(tree.DeleteIndex(root, records[i]), Is.True);
            Assert.That(tree.ReadIndex(root), Is.Empty);
            Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
            pager.RollbackTo("before");
            Assert.That(tree.ReadIndex(root), Is.EqualTo(records));
            Assert.That(tree.IntegrityCheck([1, root]), Is.Empty);
        }
    }
}
