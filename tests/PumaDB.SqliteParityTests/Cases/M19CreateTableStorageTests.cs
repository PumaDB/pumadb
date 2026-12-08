extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CreateTableStorageTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        for (int mode = 0; mode <= 2; mode++)
        foreach (var durability in new[] { Durability.Normal, Durability.Full })
            yield return new TestCaseData(mode, durability).SetName($"M19Equivalent[createtab-{mode}.2:{durability}]");
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalFourRowFixturePublishesItsLogicalPagesThroughWal(int autoVacuum, Durability durability)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-create-pages-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string managedPath = Path.Combine(directory, "managed.db"), nativePath = Path.Combine(directory, "native.db");
            using var db = Database.Open(managedPath, new() { Storage = new() { PageSize = 1024, Durability = durability } });
            using var native = new NativeConnection("Data Source=" + nativePath + ";Pooling=False"); native.Open();
            Execute(native, $"PRAGMA page_size=1024;PRAGMA auto_vacuum={autoVacuum};PRAGMA journal_mode=WAL;PRAGMA synchronous=" +
                (durability == Durability.Full ? "FULL" : "NORMAL"));
            string setup = $"PRAGMA auto_vacuum={autoVacuum};PRAGMA page_size=1024;CREATE TABLE t1(x INTEGER PRIMARY KEY,y);" +
                "INSERT INTO t1 VALUES(1,hex(randomblob(200)));INSERT INTO t1 VALUES(2,hex(randomblob(200)));" +
                "INSERT INTO t1 VALUES(3,hex(randomblob(200)));INSERT INTO t1 VALUES(4,hex(randomblob(200)))";
            Execute(native, setup); db.Execute(setup);
            long bytes = 1024 * (4 + (autoVacuum == 0 ? 0 : 1)); // Original UTF-8 golden.
            Assert.That((long)Query(native, "PRAGMA page_count")[0][0].ToValue()! * 1024, Is.EqualTo(bytes));
            Assert.That(db.Query("PRAGMA page_count")[0][0].Integer * 1024, Is.EqualTo(bytes));
            const string rows = "SELECT x,typeof(y),length(y) FROM t1 ORDER BY x";
            Compare.Rows(Query(native, rows), db.Query(rows).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            // The original checks immediate main-file publication in rollback
            // mode. WAL publishes those same pages at an explicit checkpoint.
            Execute(native, "PRAGMA wal_checkpoint(TRUNCATE)");
            Assert.That(db.Checkpoint(CheckpointMode.Truncate).Code, Is.EqualTo(ResultCode.Ok));
            Assert.That(new FileInfo(nativePath).Length, Is.EqualTo(bytes));
            Assert.That(new FileInfo(managedPath).Length, Is.EqualTo(bytes));
            Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(directory, true); }
    }
}
