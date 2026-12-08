using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable, Category("Interop")]
public sealed class BtreeTests
{
    private static PagerOptions Options(int size = 512) => new()
    { PageSize = size, Durability = Durability.Normal, AutoCheckpointPages = 0, CachePages = 2, UndoMemoryBytes = 1024 };
    private static string TempPath() => Path.Combine(Path.GetTempPath(), "pumadb-btree-" + Guid.NewGuid().ToString("N") + ".db");
    private static void Delete(string path) { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    private static byte[] Record(long id, int length = 0, TextEncoding encoding = TextEncoding.Utf8) => RecordCodec.Encode(
        [SqlValue.Null, SqlValue.FromText("value-" + id), SqlValue.FromBlob(new byte[length])], encoding);
    private static void Schema(BtreeDatabase db, long rowid, string type, string name, string table, uint root, string sql) =>
        db.UpsertTable(1, rowid, RecordCodec.Encode([SqlValue.FromText(type), SqlValue.FromText(name), SqlValue.FromText(table), SqlValue.FromInteger(root), SqlValue.FromText(sql)], db.Encoding));

    public static IEnumerable<TestCaseData> Formats()
    {
        foreach (int size in new[] { 512, 1024, 2048, 4096, 8192, 16384, 32768, 65536 })
        foreach (TextEncoding encoding in new[] { TextEncoding.Utf8, TextEncoding.Utf16LittleEndian, TextEncoding.Utf16BigEndian })
            yield return new TestCaseData(size, encoding);
    }
    [TestCase(512, 2), TestCase(512, 8), TestCase(4096, 9), TestCase(65536, 9)]
    public void LocalPayloadAtPageEndPreservesNoncanonicalRowidVarints(int pageSize, int keyBytes)
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path))
                native.Execute($"PRAGMA page_size={pageSize}; PRAGMA journal_mode=WAL; CREATE TABLE t(v INTEGER); INSERT INTO t VALUES(7)");
            using (var pager = PagePager.Open(path, Options(pageSize)))
            {
                var tree = new BtreeDatabase(pager);
                uint root = (uint)RecordCodec.Decode(tree.ReadTable(1).Single().Record)[3].Integer;
                byte[] record = RecordCodec.Encode([SqlValue.FromInteger(7)]), page = new byte[pageSize];
                int start = pageSize - 1 - keyBytes - record.Length;
                page[0] = 13; BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(3), 1);
                BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(5), (ushort)start);
                BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(8), (ushort)start);
                page[start] = (byte)record.Length;
                page.AsSpan(start + 1, keyBytes - 1).Fill(0x80); page[start + keyBytes] = 1;
                record.CopyTo(page, start + keyBytes + 1);
                pager.WritePage(root, page);
                Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(record));
                Assert.That(tree.TryBorrowTableRecord(root, 1, out var borrowed), Is.True);
                Assert.That(borrowed.SequenceEqual(record), Is.True);
                Assert.That(tree.ContainsTableRow(root, 0), Is.False);
                Assert.That(tree.SeekTable(root, 2), Is.Null);
                Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(record));
                pager.Savepoint("noncanonical");
                using (var retained = pager.ReadPage(root))
                {
                    byte[] before = retained.Span.ToArray();
                    byte[] replaced = RecordCodec.Encode([SqlValue.FromInteger(8)]);
                    tree.UpsertTable(root, 1, replaced);
                    Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(replaced));
                    Assert.That(retained.Span.ToArray(), Is.EqualTo(before));
                }
                pager.RollbackTo("noncanonical");
                byte[] grown = RecordCodec.Encode([SqlValue.FromText("a larger replacement")]);
                tree.UpsertTable(root, 1, grown);
                Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(grown));
                Assert.That(tree.IntegrityCheck([root]), Is.Empty);
                pager.RollbackTo("noncanonical");
                Assert.That(tree.DeleteTable(root, 1), Is.True);
                Assert.That(tree.SeekTable(root, 1), Is.Null);
                pager.RollbackTo("noncanonical"); pager.ReleaseSavepoint("noncanonical");
                Assert.That(tree.SeekTable(root, 1)!.Value.Record, Is.EqualTo(record));
                pager.Commit();
            }
            using var reopened = new NativeDatabase(path);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            var row = reopened.Query("SELECT rowid,v FROM t").Rows.Single();
            Assert.That(row[0].Integer, Is.EqualTo(1)); Assert.That(row[1].Integer, Is.EqualTo(7));
        }
        finally { Delete(path); }
    }
    [TestCaseSource(nameof(Formats))]
    public void ManagedTablesOverflowRootSplitCollapseAndNativeRoundTrip(int size, TextEncoding encoding)
    {
        string path = TempPath();
        try
        {
            using (var pager = PagePager.Open(path, Options(size)))
            {
                var db = new BtreeDatabase(pager); db.Encoding = encoding; uint root = db.CreateTable();
                Schema(db, 1, "table", "t", "t", root, "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB)"); db.SchemaCookie++;
                var rows = Enumerable.Range(1, 240).Select(i => new BtreeRow(i, Record(i, i % 11 == 0 ? size * 2 : i % 31, encoding))).ToList();
                rows.Add(new(long.MinValue, Record(long.MinValue, size + 3, encoding))); rows.Add(new(long.MaxValue, Record(long.MaxValue, encoding: encoding)));
                db.ReplaceTable(root, rows); pager.Commit();
                Assert.That(db.ReadTable(root).Select(r => r.RowId), Is.EqualTo(rows.Select(r => r.RowId).Order()));
                foreach (long key in new[] { long.MinValue, 1L, 27L, 240L, long.MaxValue }) Assert.That(db.SeekTable(root, key)!.Value.Record, Is.EqualTo(rows.Single(r => r.RowId == key).Record));
                Assert.That(db.SeekTable(root, -3), Is.Null); Assert.That(db.IntegrityCheck(), Is.Empty); pager.Rollback();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT count(*) FROM t").Rows[0][0].Integer, Is.EqualTo(242));
                native.Execute("INSERT INTO t VALUES(-9,'native',zeroblob(3000)); DELETE FROM t WHERE id=7;");
            }
            using (var pager = PagePager.Open(path, Options(size)))
            {
                var db = new BtreeDatabase(pager); uint root = (uint)RecordCodec.Decode(db.ReadTable(1)[0].Record)[3].Integer;
                Assert.That(RecordCodec.Decode(db.SeekTable(root, -9)!.Value.Record, encoding)[1].GetText(), Is.EqualTo("native"));
                foreach (var row in db.ReadTable(root).ToArray()) if (row.RowId != -9) db.DeleteTable(root, row.RowId);
                Assert.That(db.ReadTable(root).Count, Is.EqualTo(1)); Assert.That(db.IntegrityCheck(), Is.Empty);
                pager.Commit(); pager.Checkpoint(CheckpointMode.Truncate);
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT id,v,length(b) FROM t").Rows[0].Select(v => v.StorageClass), Is.EqualTo(new[] { 1, 3, 1 }));
            }
        }
        finally { Delete(path); }
    }

    [TestCase(512, false), TestCase(512, true), TestCase(4096, false)]
    public void RightmostAppendPreservesPointerMapsSavepointsAndNativeOrdering(int pageSize, bool autoVacuum)
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path))
                native.Execute($"PRAGMA page_size={pageSize}; PRAGMA auto_vacuum={(autoVacuum ? 2 : 0)}; PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB)");
            using (var pager = PagePager.Open(path, new() { CachePages = 2, UndoMemoryBytes = 4096, AutoCheckpointPages = 0, CheckpointOnClose = false }))
            {
                var tree = new BtreeDatabase(pager); uint root = (uint)RecordCodec.Decode(tree.ReadTable(1).Single().Record)[3].Integer;
                for (int i = -400; i < 1600; i++) tree.UpsertTable(root, i, Record(i, 19));
                pager.Savepoint("append");
                for (int i = 1600; i < 2000; i++) tree.UpsertTable(root, i, Record(i, 19));
                pager.RollbackTo("append"); pager.ReleaseSavepoint("append");
                // The saved rightmost path must recover after parent splits and
                // rollback, then tolerate a nine-byte terminal rowid.
                for (int i = 1600; i < 1800; i++) tree.UpsertTable(root, i, Record(i, 19));
                tree.UpsertTable(root, long.MaxValue, Record(long.MaxValue, 19));
                Assert.That(tree.IntegrityCheck(), Is.Empty); pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows.Single()[0].Text, Is.EqualTo("ok"));
                var rows = native.Query("SELECT id,v,length(b) FROM t ORDER BY id").Rows;
                Assert.That(rows.Length, Is.EqualTo(2201));
                for (int i = 0; i < rows.Length; i++)
                {
                    long id = i == 2200 ? long.MaxValue : i - 400;
                    Assert.That(rows[i][0].Integer, Is.EqualTo(id)); Assert.That(rows[i][1].Text, Is.EqualTo("value-" + id));
                    Assert.That(rows[i][2].Integer, Is.EqualTo(19));
                }
            }
        }
        finally { Delete(path); }
    }

    [TestCase("UTF-8", TextEncoding.Utf8), TestCase("UTF-16le", TextEncoding.Utf16LittleEndian), TestCase("UTF-16be", TextEncoding.Utf16BigEndian)]
    public void NativeIndexesDescendingNoCaseAndWithoutRowid(string encodingName, TextEncoding encoding)
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path))
                native.Execute($"PRAGMA page_size=512; PRAGMA encoding='{encodingName}'; PRAGMA journal_mode=WAL; " +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB); CREATE INDEX ix ON t(v COLLATE NOCASE DESC,id); " +
                    "CREATE TABLE w(k TEXT COLLATE NOCASE,n INTEGER,v BLOB,PRIMARY KEY(k DESC,n)) WITHOUT ROWID; " +
                    "WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<350) " +
                    "INSERT INTO t SELECT x,printf('Key%04d',x),zeroblob(x%1100) FROM c; " +
                    "INSERT INTO w SELECT v,id,b FROM t;");
            using (var pager = PagePager.Open(path, Options()))
            {
                var db = new BtreeDatabase(pager); Assert.That(db.Encoding, Is.EqualTo(encoding));
                var roots = db.ReadTable(1).Select(r => RecordCodec.Decode(r.Record, encoding)).ToDictionary(r => r[1].GetText(), r => (uint)r[3].Integer);
                KeyField[] order = [new(BuiltinCollation.NoCase, true), new()];
                var index = db.ReadIndex(roots["ix"], order).ToList(); Assert.That(index.Count, Is.EqualTo(350));
                Assert.That(RecordCodec.Decode(db.SeekIndex(roots["ix"], [SqlValue.FromText("KEY0177")], order)!, encoding)[1].Integer, Is.EqualTo(177));
                var without = db.ReadIndex(roots["w"], order).ToList(); Assert.That(without.Count, Is.EqualTo(350));
                db.ReplaceIndex(roots["ix"], index, order); db.ReplaceIndex(roots["w"], without, order);
                Assert.That(db.IntegrityCheck(), Is.Empty); pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT count(*) FROM w").Rows[0][0].Integer, Is.EqualTo(350));
                native.Execute("UPDATE w SET v=zeroblob(7000) WHERE n=15; DELETE FROM t WHERE id=31; INSERT INTO t VALUES(900,'new',X'0102');");
            }
            using (var pager = PagePager.Open(path, Options())) Assert.That(new BtreeDatabase(pager).IntegrityCheck(), Is.Empty);
        }
        finally { Delete(path); }
    }

    [TestCase(0), TestCase(1024), TestCase(1024 * 1024)]
    public void RandomizedMutationSavepointRollbackAndCursorRestore(int undoMemory)
    {
        using var pager = PagePager.CreateMemory(Options() with { CachePages = 1, UndoMemoryBytes = undoMemory });
        var db = new BtreeDatabase(pager); uint root = db.CreateTable(); pager.Commit();
        var model = new SortedDictionary<long, byte[]>(); var random = new Random(4721);
        for (int batch = 0; batch < 8; batch++)
        {
            var before = model.ToDictionary();
            pager.Savepoint("batch");
            for (int j = 0; j < 50; j++)
            {
                long rowid = random.Next(-50, 100);
                if (random.Next(4) == 0) { Assert.That(db.DeleteTable(root, rowid), Is.EqualTo(model.Remove(rowid))); }
                else { byte[] payload = Record(rowid, random.Next(0, 1800)); model[rowid] = payload; db.UpsertTable(root, rowid, payload); }
            }
            if ((batch & 1) == 0)
            {
                pager.Spill(); pager.RollbackTo("batch"); model = new(before);
            }
            pager.ReleaseSavepoint("batch"); pager.Commit();
            Assert.That(db.ReadTable(root).Select(r => r.RowId), Is.EqualTo(model.Keys));
            foreach (var row in db.ReadTable(root)) Assert.That(row.Record, Is.EqualTo(model[row.RowId]));
            Assert.That(db.IntegrityCheck([root]), Is.Empty); pager.Rollback();
        }
        var cursor = db.OpenTableCursor(root); Assert.That(cursor.MoveNext(), Is.True); long first = cursor.Current!.Value.RowId;
        db.DeleteTable(root, first); Assert.That(cursor.Restore(), Is.False); Assert.That(cursor.MoveNext(), Is.True);
        long next = cursor.Current!.Value.RowId; Assert.That(next, Is.GreaterThan(first)); pager.Rollback();
        Assert.That(db.SeekTable(root, first).HasValue, Is.True);
    }

    [TestCase(false), TestCase(true)]
    public void AutoVacuumRootRelocationOverflowAndIncrementalTruncation(bool incremental)
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path)) native.Execute($"PRAGMA page_size=512; PRAGMA auto_vacuum={(incremental ? 2 : 1)}; PRAGMA journal_mode=WAL; CREATE TABLE a(id INTEGER PRIMARY KEY,v TEXT,b BLOB);");
            using (var pager = PagePager.Open(path, Options()))
            {
                var db = new BtreeDatabase(pager); uint a = (uint)RecordCodec.Decode(db.ReadTable(1)[0].Record)[3].Integer;
                db.ReplaceTable(a, Enumerable.Range(1, 130).Select(i => new BtreeRow(i, Record(i, 2100))));
                // Creation after many data pages relocates an occupied low page.
                uint b = db.CreateTable(); Schema(db, 2, "table", "b", "b", b, "CREATE TABLE b(id INTEGER PRIMARY KEY,v TEXT,b BLOB)");
                db.ReplaceTable(b, Enumerable.Range(1, 20).Select(i => new BtreeRow(i, Record(i, 900))));
                Assert.That(db.IntegrityCheck(), Is.Empty); pager.Commit();
                uint moved = db.DropTree(a); Assert.That(moved, Is.EqualTo(b)); db.DeleteTable(1, 1);
                Schema(db, 2, "table", "b", "b", a, "CREATE TABLE b(id INTEGER PRIMARY KEY,v TEXT,b BLOB)");
                uint before = pager.PageCount; Assert.That(db.FreePageCount, Is.Positive);
                if (incremental) { Assert.That(db.Vacuum(true, 5), Is.EqualTo(5)); Assert.That(db.FreePageCount, Is.Positive); }
                db.Vacuum(incremental); Assert.That(db.FreePageCount, Is.Zero); Assert.That(pager.PageCount, Is.LessThan(before));
                Assert.That(db.IntegrityCheck(), Is.Empty); db.SchemaCookie++; pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT count(*) FROM b").Rows[0][0].Integer, Is.EqualTo(20));
                native.Execute("INSERT INTO b VALUES(90,'native',zeroblob(4000));");
            }
        }
        finally { Delete(path); }
    }

    [Test]
    public void FullVacuumRebuildsSchemaAndDescendingIndexes()
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path)) native.Execute("PRAGMA page_size=512; PRAGMA journal_mode=WAL; CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB); CREATE INDEX ix ON t(v DESC); " +
                "WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<300) INSERT INTO t SELECT x,printf('%03d',x),zeroblob(3000) FROM c; DELETE FROM t WHERE id<270;");
            using (var pager = PagePager.Open(path, Options()))
            {
                var db = new BtreeDatabase(pager); uint before = pager.PageCount; Assert.That(db.Vacuum(), Is.Positive);
                Assert.That(pager.PageCount, Is.LessThan(before / 2)); Assert.That(db.IntegrityCheck(), Is.Empty); pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT count(*) FROM t").Rows[0][0].Integer, Is.EqualTo(31));
            }
        }
        finally { Delete(path); }
    }

    [Test]
    public void CorruptCellOverflowAndFreelistReferencesAreBounded()
    {
        using var pager = PagePager.CreateMemory(Options()); var db = new BtreeDatabase(pager); uint root = db.CreateTable();
        db.UpsertTable(root, 1, Record(1, 3000)); pager.Commit();
        byte[] original; using (var lease = pager.ReadPage(root)) original = lease.Span.ToArray();
        byte[] bad = original.ToArray(); BinaryPrimitives.WriteUInt16BigEndian(bad.AsSpan(8), 65535); pager.WritePage(root, bad);
        Assert.That(Assert.Throws<EngineException>(() => db.ReadTable(root))!.Code, Is.EqualTo(ResultCode.Corrupt)); pager.Rollback();
        // A page claimed by the B-tree and freelist must be reported, never loop.
        byte[] header; using (var lease = pager.ReadPage(1)) header = lease.Span.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(32), root); BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(36), 1); pager.WritePage(1, header);
        Assert.That(db.IntegrityCheck([root]), Is.Not.Empty); pager.Rollback();
        var overflow = new byte[512]; BinaryPrimitives.WriteUInt32BigEndian(overflow, 3); pager.WritePage(3, overflow);
        Assert.That(Assert.Throws<EngineException>(() => db.ReadTable(root))!.Code, Is.EqualTo(ResultCode.Corrupt)); pager.Rollback();
    }
    [TestCase(false), TestCase(true)]
    public void IncrementalTableAndIndexSplitsPropagateAcrossThreeLevels(bool autoVacuum)
    {
        string path = TempPath();
        try
        {
            using (var pager = PagePager.Open(path, Options()))
            {
                var db = new BtreeDatabase(pager); if (autoVacuum) db.ConfigureAutoVacuum(true, true);
                uint table = db.CreateTable(), index = db.CreateIndex();
                Schema(db, 1, "table", "t", "t", table, "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB)");
                Schema(db, 2, "index", "ix", "t", index, "CREATE INDEX ix ON t(v DESC,id)");
                KeyField[] fields = [new(Descending: true), new()]; var random = new Random(9017);
                int[] ids = Enumerable.Range(1, 2200).OrderBy(_ => random.Next()).ToArray();
                foreach (int id in ids)
                {
                    string text = "key-" + id.ToString("D5") + new string('x', id % 83);
                    db.UpsertTable(table, id, RecordCodec.Encode([SqlValue.Null, SqlValue.FromText(text), SqlValue.FromBlob(new byte[id % 17 == 0 ? 2300 : id % 201])]));
                    db.InsertIndex(index, RecordCodec.Encode([SqlValue.FromText(text), SqlValue.FromInteger(id), SqlValue.FromInteger(id)]), fields);
                }
                Assert.That(db.ReadTable(table).Count, Is.EqualTo(2200)); Assert.That(db.ReadIndex(index, fields).Count, Is.EqualTo(2200));
                foreach (int id in ids.Take(80))
                {
                    string text = "key-" + id.ToString("D5") + new string('x', id % 83);
                    Assert.That(db.DeleteIndex(index, RecordCodec.Encode([SqlValue.FromText(text), SqlValue.FromInteger(id), SqlValue.FromInteger(id)]), fields), Is.True);
                    Assert.That(db.DeleteTable(table, id), Is.True);
                }
                Assert.That(db.IntegrityCheck(), Is.Empty); db.SchemaCookie++; pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                var integrity = native.Query("PRAGMA integrity_check"); Assert.That(integrity.ResultCode, Is.Zero, integrity.Error); Assert.That(integrity.Rows.Select(r => r[0].Text), Is.EqualTo(new[] { "ok" }));
                Assert.That(native.Query("SELECT count(*) FROM t INDEXED BY ix").Rows[0][0].Integer, Is.EqualTo(2120));
                native.Execute("DELETE FROM t WHERE id%7=0; INSERT INTO t VALUES(5000,'native',zeroblob(8000));");
            }
            using (var pager = PagePager.Open(path, Options())) Assert.That(new BtreeDatabase(pager).IntegrityCheck(), Is.Empty);
        }
        finally { Delete(path); }
    }

    [Test]
    public void CursorTraversalRestoresAfterPrivateChangesSavepointsAndExternalSnapshots()
    {
        var fs = new PumaDB.Platform.MemoryVfs();
        using var pager = PagePager.Open("/cursor.db", Options(), fs); var db = new BtreeDatabase(pager); uint root = db.CreateTable();
        db.ReplaceTable(root, Enumerable.Range(1, 150).Select(i => new BtreeRow(i, Record(i, 120)))); pager.Commit();
        var cursor = db.OpenTableCursor(root); var forward = new List<long>();
        while (cursor.MoveNext()) forward.Add(cursor.Current!.Value.RowId);
        Assert.That(forward, Is.EqualTo(Enumerable.Range(1, 150).Select(i => (long)i)));
        Assert.That(cursor.MoveNext(), Is.False); Assert.That(cursor.Last(), Is.True);
        var backward = new List<long> { cursor.Current!.Value.RowId };
        while (cursor.MovePrevious()) backward.Add(cursor.Current!.Value.RowId);
        Assert.That(backward, Is.EqualTo(forward.AsEnumerable().Reverse()));
        Assert.That(db.LastRowId(root), Is.EqualTo(150));
        cursor.Seek(50); pager.Savepoint("before"); db.DeleteTable(root, 50); db.DeleteTable(root, 51);
        Assert.That(cursor.Restore(), Is.False); Assert.That(cursor.MoveNext(), Is.True); Assert.That(cursor.Current!.Value.RowId, Is.EqualTo(52));
        pager.RollbackTo("before"); Assert.That(cursor.MovePrevious(), Is.True); Assert.That(cursor.Current!.Value.RowId, Is.EqualTo(51));
        pager.ReleaseSavepoint("before"); pager.Commit(); cursor.Seek(149); pager.Rollback();
        using (var writer = PagePager.Open("/cursor.db", Options(), fs)) { var other = new BtreeDatabase(writer); other.DeleteTable(root, 150); other.UpsertTable(root, 151, Record(151)); writer.Commit(); }
        Assert.That(cursor.MoveNext(), Is.True); Assert.That(cursor.Current!.Value.RowId, Is.EqualTo(151)); Assert.That(db.LastRowId(root), Is.EqualTo(151));
    }

    [Test]
    public void AutoVacuumCreateRootReclaimsTheExactFreelistSlot()
    {
        using var pager = PagePager.CreateMemory(Options()); var db = new BtreeDatabase(pager); db.ConfigureAutoVacuum(true, true);
        uint first = db.CreateTable(), second = db.CreateTable();
        db.ReplaceTable(first, Enumerable.Range(1, 40).Select(i => new BtreeRow(i, Record(i, 1300))));
        db.DropTree(second); db.ReplaceTable(first, [new(1, Record(1))]);
        uint recreated = db.CreateTable(); Assert.That(recreated, Is.EqualTo(second)); Assert.That(db.IntegrityCheck([first, recreated]), Is.Empty);
        pager.Commit();
    }

    [TestCase(0), TestCase(1), TestCase(2)]
    public void PopulatedAutoVacuumPolicyChangesPreserveRootsAndUndo(int initialMode)
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path))
                native.Execute($"PRAGMA page_size=512; PRAGMA auto_vacuum={initialMode}; PRAGMA journal_mode=WAL; " +
                    "CREATE TABLE a(id INTEGER PRIMARY KEY,v BLOB); CREATE TABLE b(v TEXT); CREATE INDEX ib ON b(v); " +
                    "INSERT INTO a VALUES(1,zeroblob(3000)); INSERT INTO b VALUES('value');");
            int targetMode = initialMode == 0 ? 0 : 3 - initialMode;
            using (var pager = PagePager.Open(path, Options()))
            {
                var db = new BtreeDatabase(pager); uint greatestRoot = db.GetMeta(4);
                pager.Savepoint("policy");
                db.ConfigureAutoVacuum(targetMode != 0, targetMode == 2);
                Assert.That(db.GetMeta(4), Is.EqualTo(greatestRoot));
                Assert.That(db.IncrementalVacuum, Is.EqualTo(targetMode == 2));
                Assert.That(db.IntegrityCheck(), Is.Empty);
                pager.RollbackTo("policy"); pager.ReleaseSavepoint("policy");
                Assert.That(db.IncrementalVacuum, Is.EqualTo(initialMode == 2));
                db.ConfigureAutoVacuum(targetMode != 0, targetMode == 2); pager.Commit();
            }
            using (var native = new NativeDatabase(path))
            {
                Assert.That(native.Query("PRAGMA auto_vacuum").Rows[0][0].Integer, Is.EqualTo(targetMode));
                Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                Assert.That(native.Query("SELECT length(v) FROM a").Rows[0][0].Integer, Is.EqualTo(3000));
                native.Execute("INSERT INTO b VALUES('native');");
            }
            using (var pager = PagePager.Open(path, Options())) Assert.That(new BtreeDatabase(pager).IntegrityCheck(), Is.Empty);
        }
        finally { Delete(path); }
    }

    [Test]
    public void RebuildChangesPointerMapFormatAndPreservesNativeContentsAndUndo()
    {
        string path = TempPath();
        try
        {
            using (var native = new NativeDatabase(path))
                native.Execute("PRAGMA page_size=512; PRAGMA journal_mode=WAL; " +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB); CREATE INDEX ix ON t(v DESC); " +
                    "CREATE TABLE w(k TEXT COLLATE NOCASE,n INTEGER,v BLOB,PRIMARY KEY(k DESC,n)) WITHOUT ROWID; " +
                    "WITH RECURSIVE c(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<70) " +
                    "INSERT INTO t SELECT x,printf('key-%03d',x),zeroblob(x%7*200) FROM c; INSERT INTO w SELECT v,id,b FROM t;");
            int previousMode = 0;
            foreach (int targetMode in new[] { 1, 2, 0 })
            {
                using (var pager = PagePager.Open(path, Options()))
                {
                    var db = new BtreeDatabase(pager); uint oldPageCount = pager.PageCount, oldCookie = db.SchemaCookie;
                    byte[][] schemaRecords = db.ReadTable(1).Select(row => row.Record).ToArray();
                    pager.Savepoint("rebuild"); db.Rebuild(targetMode != 0, targetMode == 2);
                    Assert.That(db.AutoVacuum, Is.EqualTo(targetMode != 0));
                    Assert.That(db.IncrementalVacuum, Is.EqualTo(targetMode == 2));
                    Assert.That(db.IntegrityCheck(), Is.Empty);
                    pager.RollbackTo("rebuild"); pager.ReleaseSavepoint("rebuild");
                    Assert.That(db.AutoVacuum, Is.EqualTo(previousMode != 0));
                    Assert.That(db.IncrementalVacuum, Is.EqualTo(previousMode == 2));
                    Assert.That(db.SchemaCookie, Is.EqualTo(oldCookie)); Assert.That(pager.PageCount, Is.EqualTo(oldPageCount));
                    Assert.That(db.ReadTable(1).Select(row => row.Record), Is.EqualTo(schemaRecords));
                    Assert.That(db.IntegrityCheck(), Is.Empty);
                    db.Rebuild(targetMode != 0, targetMode == 2); pager.Commit();
                }
                using (var native = new NativeDatabase(path))
                {
                    Assert.That(native.Query("PRAGMA auto_vacuum").Rows[0][0].Integer, Is.EqualTo(targetMode));
                    Assert.That(native.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
                    Assert.That(native.Query("SELECT count(*),sum(length(b)) FROM t INDEXED BY ix").Rows[0].Select(v => v.Integer), Is.EqualTo(new long[] { 70, 42000 }));
                    Assert.That(native.Query("SELECT count(*),sum(length(v)) FROM w").Rows[0].Select(v => v.Integer), Is.EqualTo(new long[] { 70, 42000 }));
                    native.Execute("UPDATE t SET b=b WHERE id=5;");
                }
                previousMode = targetMode;
            }
        }
        finally { Delete(path); }
    }

    [Test]
    public void PointAndLastSeeksRejectMissingInteriorChildPointers()
    {
        using var pager = PagePager.CreateMemory(Options()); var db = new BtreeDatabase(pager); uint root = db.CreateTable();
        db.ReplaceTable(root, Enumerable.Range(1, 30).Select(i => new BtreeRow(i, Record(i, 100)))); pager.Commit();
        byte[] bytes; using (var lease = pager.ReadPage(root)) bytes = lease.Span.ToArray();
        Assert.That(bytes[0], Is.EqualTo(5)); BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 0); pager.WritePage(root, bytes);
        Assert.That(Assert.Throws<EngineException>(() => db.LastRowId(root))!.Code, Is.EqualTo(ResultCode.Corrupt));
        Assert.That(Assert.Throws<EngineException>(() => db.SeekTable(root, long.MaxValue))!.Code, Is.EqualTo(ResultCode.Corrupt)); pager.Rollback();
    }

}
