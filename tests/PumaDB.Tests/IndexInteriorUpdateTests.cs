using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class IndexInteriorUpdateTests
{
    [TestCase(512, false, false, 1), TestCase(512, true, true, 1)]
    [TestCase(4096, true, false, 4), TestCase(65536, false, true, 1)]
    [TestCase(4096, false, false, 1), TestCase(4096, false, false, 4)]
    [TestCase(512, false, true, 8, true), TestCase(4096, false, false, 8, true)]
    [TestCase(4096, false, true, 8, false)]
    public void MovingNegativeKeysAcrossInteriorSeparatorsPreservesRollbackPinsAndNativeIndexes(
        int pageSize, bool autoVacuum, bool descending, int cachePages, bool spill = false)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-index-interior-" + Guid.NewGuid().ToString("N") + ".db");
        int count = pageSize == 65536 ? 14000 : pageSize == 4096 ? 2400 : 600;
        try
        {
            uint root;
            using (var native = new NativeDatabase(path))
            {
                native.Execute($"PRAGMA page_size={pageSize}; PRAGMA auto_vacuum={(autoVacuum ? 2 : 0)}; PRAGMA journal_mode=WAL; " +
                    "CREATE TABLE t(id INTEGER PRIMARY KEY,v INTEGER NOT NULL); " +
                    $"WITH RECURSIVE x(n) AS (VALUES(1) UNION ALL SELECT n+1 FROM x WHERE n<{count}) INSERT INTO t SELECT n,-n*3 FROM x; " +
                    $"CREATE INDEX ix ON t(v {(descending ? "DESC" : "ASC")}); PRAGMA wal_checkpoint(TRUNCATE)");
                root = (uint)native.Query("SELECT rootpage FROM sqlite_schema WHERE name='ix'").Rows[0][0].Integer;
            }
            using (var db = Database.Open(path, new() { Storage = new()
            { CachePages = cachePages, AutoCheckpointPages = 0, Durability = Durability.Normal,
                UndoMemoryBytes = spill ? 0 : 16 * 1024 * 1024 } }))
            {
                db.Execute("BEGIN; SAVEPOINT restore");
                using var statement = db.Prepare("UPDATE t SET v=?2 WHERE id=?1").Statement!;
                using (PageReadLease? pin = cachePages >= 4 ? db.Main.Pager.ReadPage(root) : null)
                {
                    byte[]? original = pin?.Span.ToArray();
                    UpdateAll();
                    if (pin is not null) Assert.That(pin.Span.ToArray(), Is.EqualTo(original));
                }
                db.Execute("ROLLBACK TO restore");
                Assert.That(db.Query("SELECT v FROM t WHERE id=1")[0][0].Integer, Is.EqualTo(-3));
                Assert.That(db.Query($"SELECT v FROM t WHERE id={count}")[0][0].Integer, Is.EqualTo(-count * 3));
                UpdateAll(); db.Execute("RELEASE restore; COMMIT");

                void UpdateAll()
                {
                    for (int id = 1; id <= count; id++)
                    {
                        statement.Bind(1, id); statement.Bind(2, id * 3);
                        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.ToString());
                        Assert.That(db.Changes, Is.EqualTo(1)); statement.Reset();
                    }
                }
            }
            using var reopened = new NativeDatabase(path);
            Assert.That(reopened.Query("PRAGMA integrity_check").Rows[0][0].Text, Is.EqualTo("ok"));
            NativeResult actual = reopened.Query("SELECT id,v FROM t INDEXED BY ix ORDER BY id");
            Assert.That(actual.ResultCode, Is.Zero, actual.Error); Assert.That(actual.Rows, Has.Length.EqualTo(count));
            for (int i = 0; i < count; i++)
            {
                Assert.That(actual.Rows[i][0].Integer, Is.EqualTo(i + 1));
                Assert.That(actual.Rows[i][1].Integer, Is.EqualTo((i + 1) * 3));
            }
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
