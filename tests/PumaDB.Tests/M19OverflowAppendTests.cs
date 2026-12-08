using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19OverflowAppendTests
{
    [TestCase(Durability.Normal, 10)]
    [TestCase(Durability.Full, 10)]
    [TestCase(Durability.Normal, 1000)]
    public void SmallCacheAppendKeepsEveryOverflowChainIndependent(Durability durability, int cache)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-overflow-append-" + Guid.NewGuid() + ".db");
        try
        {
            using (var db = Database.Open(path, new DatabaseOptions
                   { Storage = new PagerOptions { PageSize = 1024, Durability = durability } }))
            {
                db.Execute($"PRAGMA cache_size={cache}; CREATE TABLE abc(a,b); BEGIN");
                using (var insert = db.Prepare("INSERT INTO abc VALUES(?1,?2)").Statement!)
                {
                    for (int i = 0; i < 500; i++)
                    {
                        insert.BindText(1, i.ToString().PadLeft(100, 'a'));
                        insert.BindText(2, i.ToString().PadLeft(999, 'b'));
                        insert.Step(); insert.Reset();
                    }
                }
                db.Execute("COMMIT");
            }
            using var native = new NativeDatabase(path);
            Assert.That(native.Query("PRAGMA integrity_check").Rows.Select(r => r[0].Text), Is.EqualTo(new[] { "ok" }));
            var rows = native.Query("SELECT a,b FROM abc ORDER BY rowid").Rows;
            Assert.That(rows, Has.Length.EqualTo(500));
            for (int i = 0; i < rows.Length; i++)
            {
                Assert.That(rows[i][0].Text, Is.EqualTo(i.ToString().PadLeft(100, 'a')));
                Assert.That(rows[i][1].Text, Is.EqualTo(i.ToString().PadLeft(999, 'b')));
            }
            using var reopened = Database.Open(path);
            Assert.That(reopened.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }
    }
}
