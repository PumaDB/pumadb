using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19Storage")]
internal sealed class M19ResetStorageTests
{
    private static DatabaseOptions Options(Durability mode, int size = 4096) => new()
        { Storage = new() { PageSize = size, Durability = mode } };

    [TestCase(Durability.Normal, 4096, 300), TestCase(Durability.Full, 4096, 300)]
    [TestCase(Durability.Normal, 8192, 1300), TestCase(Durability.Full, 8192, 1300)]
    public void CorruptedFullFirstPagesCannotMutateIndependentFreshOwners(Durability mode, int size, int blobSize)
    {
        M19HostDatabase.Original("resetdb");
        string folder = M19HostDatabase.DirectoryFor("reset-corrupt"), path = Path.Combine(folder, "test.db");
        try
        {
            using var original = Database.Open(path, Options(mode, size));
            original.Execute($"CREATE TABLE t1(a,b); WITH c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<20) " +
                $"INSERT INTO t1 SELECT x,randomblob({blobSize}) FROM c; CREATE INDEX t1a ON t1(a); CREATE INDEX t1b ON t1(b)");
            using var peer = Database.Open(path, Options(mode, size));
            byte[] image = original.Serialize();
            new Random(size + blobSize).NextBytes(image.AsSpan(0, size));
            image[0] = 0; // Make the seeded full-page corruption unambiguously NOTADB.
            Assert.That(Assert.Throws<EngineException>(() => Database.Deserialize(image, Options(mode, size)))!.Code,
                Is.EqualTo(ResultCode.NotADatabase));
            string corrupt = Path.Combine(folder, "corrupt.db");
            File.WriteAllBytes(corrupt, image);
            var opened = Database.TryOpen(corrupt, Options(mode, size));
            opened.Database?.Dispose();
            Assert.That(opened.Code, Is.EqualTo(ResultCode.NotADatabase));
            // Fresh ownership is explicit: no supported call resets either
            // live original connection or silently borrows its damaged bytes.
            using var fresh = Database.Open(Path.Combine(folder, "fresh.db"), Options(mode, size));
            using (var statement = fresh.Prepare("SELECT 1 FROM sqlite_master LIMIT 1").Statement!) { }
            fresh.Execute("VACUUM");
            Assert.That(fresh.Query("SELECT * FROM sqlite_schema"), Is.Empty);
            Assert.That(fresh.Query("PRAGMA page_count")[0][0].Integer, Is.EqualTo(1));
            Assert.That(fresh.Query("PRAGMA page_size")[0][0].Integer, Is.EqualTo(size));
            Assert.That(fresh.Query("PRAGMA journal_mode")[0][0].GetText(), Is.EqualTo("wal"));
            Assert.That(fresh.Query("PRAGMA quick_check")[0][0].GetText(), Is.EqualTo("ok"));
            foreach (var db in new[] { original, peer })
            {
                Assert.That(db.Query("SELECT sum(a),sum(length(b)) FROM t1")[0].Select(v => v.Integer),
                    Is.EqualTo(new long[] { 210, 20 * blobSize }));
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
            }
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void FreshImageCreationAtTheThirdRowLeavesTheOldReaderOwned(Durability mode)
    {
        M19HostDatabase.Original("resetdb");
        using var original = Database.Open(":memory:", Options(mode));
        original.Execute("CREATE TABLE t1(a); INSERT INTO t1 VALUES(1),(2),(3),(4)");
        using var peer = Database.Deserialize(original.Serialize(), Options(mode));
        using var cursor = peer.Prepare("SELECT a FROM t1").Statement!;
        var rows = new List<long>();
        Database? fresh = null;
        try
        {
            ResultCode code;
            while ((code = cursor.Step()) == ResultCode.Row)
            {
                long value = cursor.GetInt64(0); rows.Add(value);
                if (value == 3)
                {
                    fresh = Database.Open(":memory:", Options(mode));
                    fresh.Execute("VACUUM");
                    Assert.That(fresh.Query("SELECT * FROM sqlite_master"), Is.Empty);
                }
            }
            Assert.That(code, Is.EqualTo(ResultCode.Done));
            Assert.That(rows, Is.EqualTo(new long[] { 1, 2, 3, 4 }));
            Assert.That(fresh, Is.Not.Null);
            Assert.That(peer.Query("SELECT name FROM sqlite_schema")[0][0].GetText(), Is.EqualTo("t1"));
            Assert.That(fresh!.Query("SELECT * FROM sqlite_schema"), Is.Empty);
        }
        finally { fresh?.Dispose(); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ExactFutureWriteVersionImageIsReadableButOwnedImportRejectsIt(Durability mode)
    {
        M19HostDatabase.Original("resetdb");
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/resetdb.test"));
        byte[] firstPage = Convert.FromHexString(Regex.Match(source, @"X'([0-9A-F]{1024})'").Groups[1].Value);
        Assert.That(firstPage, Has.Length.EqualTo(512));
        string folder = M19HostDatabase.DirectoryFor("reset-version"), path = Path.Combine(folder, "test.db");
        try
        {
            using (var native = new M19HostDatabase("native", path, mode, pageSize: 512))
            {
                native.Exec("CREATE TABLE t1(a,b,c); CREATE INDEX t1a ON t1(a); CREATE INDEX t1bc ON t1(b,c);" +
                    "WITH c(x) AS (VALUES(1) UNION ALL SELECT x+1 FROM c WHERE x<10) " +
                    "INSERT INTO t1 SELECT x,randomblob(100),randomblob(100) FROM c");
                Assert.That(native.Query("PRAGMA page_count"), Is.EqualTo(new[] { "19" }));
            }
            byte[] image = File.ReadAllBytes(path);
            firstPage.CopyTo(image, 0); File.WriteAllBytes(path, image);
            using (var db = Database.Open(path, Options(mode, 512)))
            {
                Assert.That(db.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
                Assert.That(db.Query("SELECT count(*),sum(a),sum(length(b)),sum(length(c)) FROM t1")[0].Select(v => v.Integer),
                    Is.EqualTo(new long[] { 10, 55, 1000, 1000 }));
                Assert.That(db.TryExecute("INSERT INTO t1 VALUES(11,zeroblob(100),zeroblob(100))"), Is.EqualTo(ResultCode.ReadOnly));
            }
            Assert.That(Assert.Throws<EngineException>(() => Database.Deserialize(image, Options(mode, 512)))!.Code,
                Is.EqualTo(ResultCode.NotADatabase), "The owned import contract validates both version bytes eagerly");
            using var fresh = Database.Open(":memory:", Options(mode, 512));
            fresh.Execute("VACUUM");
            Assert.That(fresh.Query("PRAGMA page_count")[0][0].Integer, Is.EqualTo(1));
            Assert.That(fresh.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void NewUtf16OwnerPreservesTheOriginalUtf8OwnerAndItsTempTable(Durability mode)
    {
        M19HostDatabase.Original("resetdb");
        using var original = Database.Open(":memory:", Options(mode));
        original.Execute("PRAGMA encoding='utf8'; CREATE TABLE t1(a,b)");
        using var peer = Database.Deserialize(original.Serialize(), Options(mode));
        peer.Execute("CREATE TEMP TABLE t2(x); INSERT INTO t2 VALUES('hello world')");
        using var fresh = Database.Open(":memory:", Options(mode));
        fresh.Execute("PRAGMA encoding='utf16'; VACUUM; CREATE TABLE t1(a,b); INSERT INTO t1 VALUES('one','two')");
        Assert.That(fresh.Query("PRAGMA encoding")[0][0].GetText(), Does.StartWith("UTF-16"));
        Assert.That(fresh.Query("SELECT * FROM t1")[0].Select(v => v.GetText()), Is.EqualTo(new[] { "one", "two" }));
        Assert.That(peer.Query("PRAGMA encoding")[0][0].GetText(), Is.EqualTo("UTF-8"));
        Assert.That(peer.Query("SELECT * FROM t1"), Is.Empty);
        Assert.That(peer.Query("SELECT * FROM t2")[0][0].GetText(), Is.EqualTo("hello world"));
        Assert.That(fresh.Query("SELECT name FROM temp.sqlite_schema"), Is.Empty);
    }
}
