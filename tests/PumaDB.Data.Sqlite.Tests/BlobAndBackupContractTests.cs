using System.Data.Common;
using NUnit.Framework;
using Native = Microsoft.Data.Sqlite;
using static PumaDB.Data.Sqlite.Tests.ConnectionTests;
using static PumaDB.Data.Sqlite.Tests.ParameterAndReaderContractTests;

namespace PumaDB.Data.Sqlite.Tests;

[TestFixture, NonParallelizable]
public class BlobAndBackupContractTests
{
    [TestCase(65536, false), TestCase(1048576, true)]
    public void FullRangeSmallWritesKeepIoBoundedAndExposeTheUndoBudget(int length, bool spills)
    {
        using var fixture = new FaultFixture(); var c = fixture.Connection;
        Execute(c, $"CREATE TABLE t(b);INSERT INTO t VALUES(zeroblob({length}));PRAGMA wal_checkpoint(TRUNCATE)");
        using var transaction = c.BeginTransaction();
        using var blob = new SqliteBlob(c, "t", "b", 1);
        byte[] bytes = new byte[128]; fixture.Vfs.ClearOperations();
        for (int sequence = 1; sequence <= 4500; sequence++)
        {
            blob.Position = sequence * 313 % (length - bytes.Length); bytes[0]++;
            blob.Write(bytes);
        }
        bool usedUndoFile = fixture.Vfs.Operations.Any(o => o.Kind == PumaDB.Platform.VfsOperationKind.Write && o.Path.Contains("-puma-undo-", StringComparison.Ordinal));
        Assert.That(usedUndoFile, Is.EqualTo(spills));
        fixture.Vfs.ClearOperations();
        blob.Position = length / 2; blob.Write(bytes);
        long transferred = fixture.Vfs.Operations.Where(o => o.Kind is PumaDB.Platform.VfsOperationKind.Read or PumaDB.Platform.VfsOperationKind.Write).Sum(o => (long)o.Length);
        Assert.That(transferred, Is.LessThan(8192), "A 128-byte edit must touch a few pages, not rewrite the whole BLOB.");
        blob.Position = length / 2; byte[] actual = new byte[128]; blob.ReadExactly(actual);
        Assert.That(actual, Is.EqualTo(bytes)); blob.Dispose(); transaction.Rollback();
        TestContext.Out.WriteLine($"length={length}; privateUndoSpill={usedUndoFile}; smallEditIoBytes={transferred}");
    }

    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB);INSERT INTO t VALUES(1,x'01020304')", false)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b TEXT);INSERT INTO t VALUES(1,'hé!')", false)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB UNIQUE);INSERT INTO t VALUES(1,x'01020304')", false)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB UNIQUE);INSERT INTO t VALUES(1,x'01020304')", true)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB) WITHOUT ROWID;INSERT INTO t VALUES(1,x'01020304')", false)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB,g AS(hex(b)) STORED);INSERT INTO t(id,b) VALUES(1,x'01020304')", false)]
    [TestCase("CREATE TABLE p(b BLOB PRIMARY KEY);INSERT INTO p VALUES(x'01020304');CREATE TABLE t(id INTEGER PRIMARY KEY,b BLOB REFERENCES p(b));INSERT INTO t VALUES(1,x'01020304')", false)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b);INSERT INTO t VALUES(1,42)", false)]
    [TestCase("CREATE TABLE t(id INTEGER PRIMARY KEY,b);INSERT INTO t VALUES(1,NULL)", true)]
    public void BlobEligibilityAndByteAccessMatch(string sql, bool readOnly)
    {
        string[] Observe(bool native)
        {
            using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:");
            c.Open(); Execute(c, sql);
            var values = new List<string>();
            values.Add(Outcome(() =>
            {
                using Stream blob = native ? new Native.SqliteBlob((Native.SqliteConnection)c, "t", "b", 1, readOnly)
                    : new SqliteBlob((SqliteConnection)c, "t", "b", 1, readOnly);
                byte[] bytes = new byte[blob.Length]; blob.ReadExactly(bytes); values.Add(Convert.ToHexString(bytes));
                blob.Position = 1;
                values.Add(Outcome(() => { blob.WriteByte(9); return blob.Position; }));
                return blob.Length;
            }));
            values.Add(Outcome(() => Scalar(c, "SELECT hex(b) FROM t")));
            return values.ToArray();
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void SqlChangesAndRollbackInvalidateIncrementalHandlesLikeNative(bool rollback)
    {
        string Observe(bool native)
        {
            using DbConnection c = native ? new Native.SqliteConnection("Data Source=:memory:") : new SqliteConnection("Data Source=:memory:");
            c.Open(); Execute(c, "CREATE TABLE t(b);INSERT INTO t VALUES(x'01020304')");
            using var transaction = c.BeginTransaction();
            using Stream blob = native ? new Native.SqliteBlob((Native.SqliteConnection)c, "t", "b", 1) : new SqliteBlob((SqliteConnection)c, "t", "b", 1);
            if (rollback) transaction.Rollback(); else Execute(c, "UPDATE t SET b=x'05060708'");
            return Outcome(() => blob.ReadByte()) + "|" + Outcome(() => blob.ReadByte());
        }
        Assert.That(Observe(false), Is.EqualTo(Observe(true)));
    }

    [Test]
    public void ReopenUsesTheExistingHandleAndNativeReopenSemantics()
    {
        using var managed = new SqliteConnection("Data Source=:memory:"); managed.Open();
        using var native = new Native.SqliteConnection("Data Source=:memory:"); native.Open();
        foreach (var c in new DbConnection[] { managed, native }) Execute(c, "CREATE TABLE t(b);INSERT INTO t VALUES(x'0102'),(x'03040506')");
        using var blob = new SqliteBlob(managed, "t", "b", 1, readOnly: true);
        Assert.That(SQLitePCL.raw.sqlite3_blob_open(native.Handle, "main", "t", "b", 1, 0, out var reference), Is.Zero);
        using (reference)
        {
            blob.Position = 1; blob.Reopen(2);
            Assert.That(SQLitePCL.raw.sqlite3_blob_reopen(reference, 2), Is.Zero);
            Assert.That(blob.Position, Is.Zero);
            Assert.That(blob.Length, Is.EqualTo(SQLitePCL.raw.sqlite3_blob_bytes(reference)));
            byte[] expected = new byte[4], actual = new byte[4];
            Assert.That(SQLitePCL.raw.sqlite3_blob_read(reference, expected, 0), Is.Zero);
            blob.ReadExactly(actual); Assert.That(actual, Is.EqualTo(expected));
            int code = SQLitePCL.raw.sqlite3_blob_reopen(reference, 999);
            Assert.That(Assert.Throws<SqliteException>(() => blob.Reopen(999))!.SqliteErrorCode, Is.EqualTo(code & 255));
            Assert.That(Assert.Throws<SqliteException>(() => blob.Reopen(1))!.SqliteErrorCode, Is.EqualTo(SQLitePCL.raw.sqlite3_blob_reopen(reference, 1) & 255));
        }
        blob.Dispose(); Assert.Throws<ObjectDisposedException>(() => blob.Reopen(1));
    }

    [TestCase(512)]
    [TestCase(4096)]
    public void BackupSchemasOwnershipAndNativeIntegrity(int pageSize)
    {
        string directory = NewDirectory();
        try
        {
            string path = directory + "/backup.db";
            using (var source = new SqliteConnection("Data Source=:memory:"))
            using (var destination = new SqliteConnection($"Data Source={path};Pooling=False"))
            {
                source.Open();
                Execute(source, $"PRAGMA page_size={pageSize};CREATE TABLE t(id INTEGER PRIMARY KEY,b);INSERT INTO t VALUES(1,zeroblob(65536)),(2,'hello');ATTACH ':memory:' AS aux;CREATE TABLE aux.a(x);INSERT INTO aux.a VALUES(42)");
                // A new WAL destination must have the same page size. Initialize
                // it through the existing engine pragma before the first table.
                destination.Open(); Execute(destination, $"PRAGMA page_size={pageSize}"); destination.Close();
                source.BackupDatabase(destination);
                Assert.That(destination.State, Is.EqualTo(System.Data.ConnectionState.Closed));
                destination.Open();
                Assert.That(Scalar(destination, "SELECT length(b) FROM t WHERE id=1"), Is.EqualTo(65536L));
                Execute(destination, "ATTACH ':memory:' AS copy");
                source.BackupDatabase(destination, "copy", "aux");
                Assert.That(Scalar(destination, "SELECT x FROM copy.a"), Is.EqualTo(42L));
                Execute(destination, "PRAGMA wal_checkpoint(TRUNCATE)");
            }
            using var reference = new Native.SqliteConnection($"Data Source={path};Pooling=False"); reference.Open();
            Assert.That(Scalar(reference, "PRAGMA integrity_check"), Is.EqualTo("ok"));
            Assert.That(Scalar(reference, "SELECT sum(length(b)) FROM t"), Is.EqualTo(65541L));
        }
        finally { Cleanup(directory); }
    }
}
