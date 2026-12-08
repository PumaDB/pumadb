using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class BtreeIndexLeafBalanceTests
{
    [TestCase(512, false, false, 1), TestCase(512, true, true, 1)]
    [TestCase(4096, false, true, 4), TestCase(4096, true, false, 4)]
    public void SparseTextLeavesKeepFullKeysPinsRollbackAndNativeOrder(int pageSize, bool descending, bool spill, int cachePages)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-leaf-balance-" + Guid.NewGuid().ToString("N") + ".db");
        const int count = 1200;
        try
        {
            uint table, index;
            using (var native = new NativeDatabase(path))
            {
                native.Execute($"PRAGMA page_size={pageSize}; PRAGMA journal_mode=WAL; " +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT COLLATE NOCASE); " +
                    $"WITH RECURSIVE x(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM x WHERE n<{count}) " +
                    "INSERT INTO t SELECT n,printf('%04d',n/4)||CASE WHEN n%2=0 THEN 'ALPHA' ELSE 'alpha' END FROM x; " +
                    $"CREATE INDEX ix ON t(v {(descending ? "DESC" : "ASC")}); PRAGMA wal_checkpoint(TRUNCATE)");
                table = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='t'").Rows[0][0].Integer;
                index = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='ix'").Rows[0][0].Integer;
            }
            KeyField[] fields = [new(BuiltinCollation.NoCase, descending), default];
            int[] removed = Enumerable.Range(1, count).Where(i => i < 400 || i is >= 500 and < 900 || i > 1000).ToArray();
            if (descending) Array.Reverse(removed);
            using (var pager = PagePager.Open(path, new() { CachePages = cachePages, Durability = Durability.Normal,
                AutoCheckpointPages = 0, UndoMemoryBytes = spill ? 0 : 16 * 1024 * 1024 }))
            {
                var tree = new BtreeDatabase(pager);
                pager.BeginWrite(); pager.Savepoint("restore");
                using (PageReadLease? pin = cachePages > 1 ? pager.ReadPage(index) : null)
                {
                    byte[]? original = pin?.Span.ToArray();
                    DeleteRanges();
                    if (pin is not null) Assert.That(pin.Span.ToArray(), Is.EqualTo(original));
                }
                pager.RollbackTo("restore");
                Assert.That(tree.ReadIndex(index, fields), Has.Count.EqualTo(count));
                DeleteRanges(); pager.ReleaseSavepoint("restore"); pager.Commit();

                void DeleteRanges()
                {
                    foreach (int id in removed)
                    {
                        SqlValue[] key = [SqlValue.FromText((id / 4).ToString("D4") + "aLpHa"), SqlValue.FromInteger(id)];
                        Assert.That(tree.DeleteIndex(index, key, fields), Is.True);
                        Assert.That(tree.DeleteTable(table, id), Is.True);
                        // Equal collated text must not hide a different rowid.
                        key[1] = SqlValue.FromInteger(id + count);
                        Assert.That(tree.DeleteIndex(index, key, fields), Is.False);
                    }
                    Assert.That(tree.IntegrityCheck([1, table, index]), Is.Empty);
                }
            }
            using var reopened = new NativeDatabase(path);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            Assert.That(reopened.Query("SELECT id FROM t INDEXED BY ix ORDER BY id").Rows.Select(r => (int)r[0].Integer),
                Is.EqualTo(Enumerable.Range(1, count).Except(removed)));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
