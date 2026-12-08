using System.Security.Cryptography;
using System.Text;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteLarge"), Category("M19Storage"), Category("M19Linux")]
internal sealed class M19LinuxLargeStorageTests
{
    private static void Linux(string source)
    {
        M19HostDatabase.Original(source);
        if (!OperatingSystem.IsLinux())
            Assert.Ignore("Original large-file sources exclude Darwin, and fake_big_file excludes Windows; this owner requires Linux.");
    }

    private static void Grow(string path, long boundary)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        file.Position = boundary;
        // test2.c writes the C terminator as its fourteenth byte.
        file.Write("Hello, World!\0"u8);
        file.Position = 28; file.Write(new byte[4]); file.Flush(true);
        Assert.That(file.Length, Is.EqualTo(boundary + 14));
    }

    private static void Checksum(M19HostDatabase db, int table)
    {
        string[] rows = db.Query($"SELECT x FROM t{table}");
        Assert.That(rows, Has.Length.EqualTo(128));
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        foreach (string value in rows) digest.AppendData(Encoding.UTF8.GetBytes(value));
        Assert.That(Convert.ToHexStringLower(digest.GetHashAndReset()), Is.EqualTo("593f1efcfdbe698c28b4b1b693f7e4cf"));
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void OriginalSparseFourEightAndSixteenGiBStagesPreserveEveryTable(string engine, Durability mode)
    {
        Linux("bigfile");
        string folder = M19HostDatabase.DirectoryFor("sparse16g"), path = Path.Combine(folder, "test.db");
        try
        {
            using (var db = new M19HostDatabase(engine, path, mode))
            {
                db.Exec("BEGIN; CREATE TABLE t1(x); INSERT INTO t1 VALUES('abcdefghijklmnopqrstuvwxyz');" +
                    string.Concat(Enumerable.Repeat("INSERT INTO t1 SELECT rowid || ' ' || x FROM t1;", 7)) + "COMMIT");
                Checksum(db, 1);
            }
            for (int stage = 0; stage < 3; stage++)
            {
                long boundary = (4L << stage) << 30;
                Grow(path, boundary);
                using (var db = new M19HostDatabase(engine, path, mode))
                {
                    for (int table = 1; table <= stage + 1; table++) Checksum(db, table);
                    int added = stage + 2;
                    db.Exec($"CREATE TABLE t{added} AS SELECT * FROM t1");
                    Checksum(db, added);
                    long root = long.Parse(db.Query($"SELECT rootpage FROM sqlite_schema WHERE name='t{added}'")[0]);
                    Assert.That((root - 1) * 1024, Is.GreaterThanOrEqualTo(boundary));
                }
                using var reopened = new M19HostDatabase(engine, path, mode);
                for (int table = 1; table <= stage + 1; table++) Checksum(reopened, table);
            }
            // Sparse padding deliberately contains unallocated, unlinked pages.
            // The original validates table contents rather than scanning holes
            // as though they were a structurally ordinary database image.
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void OriginalThirtyThousandByteOverflowCrossesFourGiBAndReopens(string engine, Durability mode)
    {
        Linux("bigfile2");
        string folder = M19HostDatabase.DirectoryFor("sparse-overflow"), path = Path.Combine(folder, "test.db");
        try
        {
            using (var db = new M19HostDatabase(engine, path, mode))
                db.Exec("CREATE TABLE t1(a,b); INSERT INTO t1 VALUES(1,2)");
            Grow(path, 4L << 30);
            string payload = new('k', 30000);
            using (var db = new M19HostDatabase(engine, path, mode))
                db.Exec("INSERT INTO t1 VALUES(3,'" + payload + "')");
            using var reopened = new M19HostDatabase(engine, path, mode);
            Assert.That(reopened.Query("SELECT b FROM t1 WHERE a=3"), Is.EqualTo(new[] { payload }));
            Assert.That(reopened.Query("SELECT b FROM t1 WHERE a=1"), Is.EqualTo(new[] { "2" }));
            Assert.That(new FileInfo(path).Length, Is.GreaterThan(4L << 30));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase("native", Durability.Normal), TestCase("native", Durability.Full)]
    [TestCase("puma", Durability.Normal), TestCase("puma", Durability.Full)]
    public void OriginalThreeHundredThousandLargeRowsBuildTheFourGiBCacheIndex(string engine, Durability mode)
    {
        Linux("bigsort");
        long totalKiB = long.Parse(File.ReadLines("/proc/meminfo").Single(l => l.StartsWith("MemTotal:", StringComparison.Ordinal))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
        if (totalKiB < 8000000) Assert.Ignore("Original bigsort requires at least 8,000,000 KiB of host memory.");
        string folder = M19HostDatabase.DirectoryFor("bigsort"), path = Path.Combine(folder, "test.db");
        try
        {
            if (new DriveInfo(Path.GetPathRoot(folder)!).AvailableFreeSpace < (20L << 30))
                Assert.Ignore("The complete 300,000 × 10,000-byte table/index/WAL fixture requires 20 GiB of free scratch space.");
            using (var db = new M19HostDatabase(engine, path, mode))
            {
                db.SetDeadline(TimeSpan.FromMinutes(60));
                db.Exec("CREATE TABLE t1(a,b); BEGIN; WITH data(x,y) AS (SELECT 1,zeroblob(10000) " +
                    "UNION ALL SELECT x+1,y FROM data WHERE x<300000) INSERT INTO t1 SELECT * FROM data; COMMIT");
                db.Exec("PRAGMA cache_size=4194304; CREATE INDEX i1 ON t1(a,b)");
                Assert.That(db.Query("SELECT count(*),sum(length(b)),min(a),max(a) FROM t1 INDEXED BY i1"),
                    Is.EqualTo(new[] { "300000", "3000000000", "1", "300000" }));
                Assert.That(db.Query("PRAGMA cache_size"), Is.EqualTo(new[] { "4194304" }));
            }
            using var reopened = new M19HostDatabase("native", path, mode);
            reopened.SetDeadline(TimeSpan.FromMinutes(60));
            Assert.That(reopened.Query("PRAGMA integrity_check"), Is.EqualTo(new[] { "ok" }));
        }
        finally { Directory.Delete(folder, true); }
    }
}
