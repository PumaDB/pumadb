using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture, NonParallelizable]
public sealed class M19IntegrityPragmaTests
{
    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void AttachedCorruptionSharesTheErrorBudgetAndCatalogChecksRemainPartial(Durability mode)
    {
        string path = Path.Combine(Path.GetTempPath(), "puma-integrity-" + Guid.NewGuid() + ".db");
        try
        {
            using (var fixture = new NativeDatabase(path))
                fixture.Execute("PRAGMA page_size=1024; PRAGMA journal_mode=WAL;" +
                    "CREATE TABLE t2(a,b,c); CREATE INDEX i2 ON t2(a);" +
                    "INSERT INTO t2 VALUES(11,2,3),(22,3,4)");
            byte[] image = File.ReadAllBytes(path);
            Assert.That(image.Length, Is.EqualTo(3072));
            // pragma.test empties the index, appends three unreachable pages,
            // then clears the header size so the file length governs ownership.
            Convert.FromHexString("0a00000000040000000000").CopyTo(image, 2048);
            byte[] corrupt = [.. image, .. image];
            BinaryPrimitives.WriteUInt32BigEndian(corrupt.AsSpan(28), 0);
            File.WriteAllBytes(path, corrupt);

            using var native = new NativeDatabase();
            using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
            string setup = $"ATTACH '{path.Replace("'", "''")}' AS broken;";
            native.Execute(setup); db.Execute(setup);
            foreach (string sql in new[] {
                "PRAGMA integrity_check", "PRAGMA quick_check", "PRAGMA integrity_check=0",
                "PRAGMA integrity_check=-1", "PRAGMA integrity_check=1", "PRAGMA integrity_check=3",
                "PRAGMA integrity_check=4", "PRAGMA integrity_check=5", "PRAGMA integrity_check=0x05", "PRAGMA integrity_check=1e2",
                "PRAGMA broken.integrity_check=t2", "PRAGMA broken.integrity_check=sqlite_schema",
                "PRAGMA main.integrity_check", "PRAGMA integrity_check=sqlite_master" })
            {
                var expected = native.Query(sql);
                var actual = db.Query(sql);
                Assert.That(actual.Count, Is.EqualTo(expected.Rows.Length), sql + " native=" + string.Join("|", expected.Rows.Select(r => r[0].Text)) + " managed=" + string.Join("|", actual.Select(r => r[0].GetText())));
                BuiltinFunctionTests.AssertRows(expected.Rows, actual);
            }
            foreach (string argument in new[] { "2147483648", "'-1'", "'0x05'", "'3tail'" })
            {
                string sql = "PRAGMA integrity_check=" + argument;
                var nativeError = native.Query(sql);
                Assert.That(nativeError.ExtendedCode, Is.EqualTo((int)ResultCode.Error));
                Assert.That(db.TryExecute(sql), Is.EqualTo(ResultCode.Error));
                Assert.That(db.LastError?.Message, Is.EqualTo(nativeError.Error));
            }
        }
        finally
        {
            foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix);
        }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void RenamePreservesStoredConstraintsAndIntegrityReportsInRowOrder(Durability mode)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        const string setup = """
            CREATE TABLE t1(a,b);
            CREATE INDEX t1a ON t1(a);
            INSERT INTO t1 VALUES(1,1),(2,2),(3,3),(2,4),(NULL,5),(NULL,6);
            PRAGMA writable_schema=ON;
            UPDATE sqlite_schema SET sql='CREATE UNIQUE INDEX t1a ON t1(a)' WHERE name='t1a';
            UPDATE sqlite_schema SET sql='CREATE TABLE t1(a NOT NULL,b)' WHERE name='t1';
            PRAGMA writable_schema=OFF;
            ALTER TABLE t1 RENAME TO t1x;
            """;
        native.Execute(setup); db.Execute(setup);
        BuiltinFunctionTests.AssertRows(native.Query("PRAGMA table_info(t1x)").Rows, db.Query("PRAGMA table_info(t1x)"));
        BuiltinFunctionTests.AssertRows(native.Query("PRAGMA index_list(t1x)").Rows, db.Query("PRAGMA index_list(t1x)"));
        foreach (string sql in new[] { "PRAGMA quick_check", "PRAGMA integrity_check", "PRAGMA integrity_check=1",
            "PRAGMA integrity_check=2", "PRAGMA integrity_check=3", "PRAGMA integrity_check=0" })
            BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void IntegrityDistinguishesCollatedEqualityFromStoredValueIdentity(Durability mode)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:", new() { Storage = new() { Durability = mode } });
        const string setup = """
            CREATE TABLE t1(a INTEGER PRIMARY KEY,b TEXT COLLATE nocase,c INT COLLATE nocase,d TEXT);
            INSERT INTO t1 VALUES(1,'one','one','one'),(2,'two','two','two'),
              (3,'three','three','three'),(4,'four','four','four'),(5,'five','five','five');
            CREATE INDEX t1bcd ON t1(b,c,d);
            CREATE TABLE t2(a INTEGER PRIMARY KEY,b TEXT COLLATE nocase,c INT COLLATE nocase,d TEXT);
            INSERT INTO t2 VALUES(1,'one','one','one'),(2,'two','two','TWO'),
              (3,'three','THREE','three'),(4,'FOUR','four','four'),(5,'FIVE','FIVE','five');
            CREATE INDEX t2bcd ON t2(b,c,d);
            CREATE TEMP TABLE saved_schema AS SELECT name,rootpage FROM sqlite_schema;
            PRAGMA writable_schema=ON;
            UPDATE sqlite_schema SET rootpage=(SELECT rootpage FROM saved_schema WHERE name='t2bcd') WHERE name='t1bcd';
            UPDATE sqlite_schema SET rootpage=(SELECT rootpage FROM saved_schema WHERE name='t1bcd') WHERE name='t2bcd';
            PRAGMA writable_schema=RESET;
            """;
        native.Execute(setup); db.Execute(setup);
        const string sql = "SELECT integrity_check FROM pragma_integrity_check ORDER BY 1";
        var expected = native.Query(sql).Rows;
        Assert.That(expected, Has.Length.EqualTo(8));
        BuiltinFunctionTests.AssertRows(expected, db.Query(sql));
    }
}
