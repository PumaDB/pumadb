using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PreparedRegisterTests
{
    [Test]
    public void ComparisonRegistersRetainAliasAffinityCollationAndNullRules()
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,n INTEGER,txt TEXT COLLATE NOCASE,b); INSERT INTO t VALUES(1,9,'Alpha','09'),(2,NULL,NULL,NULL),(3,9007199254740993,'ALPHA ',9),(4,3.5,'9',x'39');";
        db.Execute(setup); native.Execute(setup);
        foreach (string sql in new[]
        {
            "SELECT a.n='9',a.n>?1,a.n<=?1,a.txt='alpha',a.txt COLLATE RTRIM='ALPHA',a.b=a.n FROM t AS a ORDER BY id",
            "SELECT a.txt=?1,?1=a.txt,a.n<>?1,a.b>=?1,(a.n+0)<(a.b COLLATE BINARY) FROM t a",
        })
        {
            (SqlValue Managed, NativeValue Native)[] values =
            [ (SqlValue.Null, new(5)), (SqlValue.FromText("9"), NativeValue.From("9")),
              (SqlValue.FromInteger(9), NativeValue.From(9L)), (SqlValue.FromReal(3.5), NativeValue.From(3.5)) ];
            foreach (var value in values)
                SqlEngineTests.AssertRows(native.Query(sql, value.Native).Rows, db.Query(sql, value.Managed));
        }
    }

    [TestCase("SELECT ?1+?2,?1-?2,?1*?2,?1/?2,?1%?2")]
    [TestCase("SELECT ?1=?2,?1<>?2,?1<?2,?1<=?2,?1>?2,?1>=?2")]
    [TestCase("SELECT ?1+?2*3,?1-?2 WHERE ?3 LIMIT ?4 OFFSET ?5")]
    public void RegistersPreserveNativeTypesOverflowNullAndNumericText(string sql)
    {
        using var db = Database.Open(":memory:"); using var native = new NativeDatabase();
        (SqlValue Managed, NativeValue Native)[] values =
        [
            (SqlValue.Null, new(5)), (SqlValue.FromInteger(long.MinValue), NativeValue.From(long.MinValue)),
            (SqlValue.FromInteger(long.MaxValue), NativeValue.From(long.MaxValue)), (SqlValue.FromInteger(-1), NativeValue.From(-1L)),
            (SqlValue.FromInteger(0), NativeValue.From(0L)), (SqlValue.FromReal(-0.0), NativeValue.From(-0.0)),
            (SqlValue.FromReal(1.5), NativeValue.From(1.5)), (SqlValue.FromText("9.0"), NativeValue.From("9.0")),
            (SqlValue.FromText("bad"), NativeValue.From("bad")), (SqlValue.FromBlob("3"u8), NativeValue.From("3"u8.ToArray()))
        ];
        foreach (var left in values) foreach (var right in values)
        {
            SqlValue[] managed = sql.Contains("?5") ? [left.Managed, right.Managed, SqlValue.FromInteger(1), SqlValue.FromInteger(1), SqlValue.FromInteger(0)] : [left.Managed, right.Managed];
            NativeValue[] expected = sql.Contains("?5") ? [left.Native, right.Native, NativeValue.From(1L), NativeValue.From(1L), NativeValue.From(0L)] : [left.Native, right.Native];
            SqlEngineTests.AssertRows(native.Query(sql, expected).Rows, db.Query(sql, managed));
        }
    }

    [TestCase(false), TestCase(true)]
    public void StreamingRowsSurviveCacheEvictionEarlyResetAndSchemaReprepare(bool descending)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { PageSize = 512, CachePages = 1 } });
        using var native = new NativeDatabase();
        const string setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,n REAL,b BLOB); INSERT INTO t VALUES(-9223372036854775808,1,x'00'),(-7,2,x'0102'),(3,3,x'ff'),(9223372036854775807,4,zeroblob(3000)); CREATE TABLE u(v BLOB); INSERT INTO u VALUES(zeroblob(12000));";
        db.Execute(setup); native.Execute(setup);
        string sql = "SELECT id,n,n*3,b FROM t ORDER BY id" + (descending ? " DESC" : "");
        using var statement = db.Prepare(sql).Statement!;
        var expected = native.Query(sql).Rows;
        for (int pass = 0; pass < 3; pass++)
        {
            var actual = new List<SqlValue[]>();
            while (statement.Step() == ResultCode.Row)
            {
                actual.Add(Enumerable.Range(0, statement.ColumnCount).Select(statement.CopyValue).ToArray());
                // Reading the other large row and serializing the image evicts
                // every previously borrowed page with this one-page cache.
                Assert.That(db.Query("SELECT v FROM u")[0][0].ByteLength, Is.EqualTo(12000));
                _ = db.Serialize();
            }
            SqlEngineTests.AssertRows(expected, actual);
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            SqlValue first = statement.CopyValue(3);
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Assert.That(first.Bytes.ToArray(), Is.EqualTo(expected[0][3].Blob));
        }
        db.Execute("ALTER TABLE t ADD COLUMN extra TEXT DEFAULT 'tail'");
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetColumnType(1), Is.EqualTo(ColumnType.Real));
    }

    [TestCase(false), TestCase(true)]
    public void StreamingBookmarkRestoresAfterWritesAndSavepointRollback(bool descending)
    {
        using var db = Database.Open(":memory:", new() { Storage = new() { PageSize = 512, CachePages = 2 } });
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v INT); INSERT INTO t VALUES(1,10),(2,20),(3,30),(4,40); BEGIN");
        using var statement = db.Prepare("SELECT id,v FROM t ORDER BY id" + (descending ? " DESC" : "")).Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(descending ? 4 : 1));
        db.Execute("SAVEPOINT s; UPDATE t SET v=v+1; ROLLBACK TO s; RELEASE s");
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(descending ? 3 : 2));
        Assert.That(statement.GetInt64(1), Is.EqualTo(descending ? 30 : 20));
        statement.Reset(); db.Execute("ROLLBACK");
    }

    [Test]
    public void PreparedArithmeticAndRepeatedPointReadsReuseStorageWithoutRetainingResults()
    {
        using var db = Database.Open(":memory:");
        db.Execute("CREATE TABLE t(id INTEGER PRIMARY KEY,v INT,b BLOB); INSERT INTO t VALUES(1,9,x'0102'),(2,8,x'0304'); BEGIN");
        using var scalar = db.Prepare("SELECT ?1+?2*3,?1-?2").Statement!;
        using var lookup = db.Prepare("SELECT v FROM t WHERE id=?1").Statement!;
        void Run()
        {
            scalar.Bind(1, 7); scalar.Bind(2, 3); scalar.Step(); scalar.Step(); scalar.Reset();
            lookup.Bind(1, 1); lookup.Step(); lookup.Step(); lookup.Reset();
        }
        for (int i = 0; i < 32; i++) Run();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 256; i++) Run();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
#if !DEBUG
        // This budget relies on optimized iterator/delegate allocation removal.
        // Debug still exercises reuse, values and ownership below.
        Assert.That(allocated, Is.LessThan(4096));
#else
        TestContext.WriteLine($"Unoptimized Debug allocation diagnostic: {allocated} bytes.");
#endif
        Assert.That(scalar.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(scalar.GetInt64(0), Is.EqualTo(16));
        Assert.That(scalar.GetInt64(1), Is.EqualTo(4)); scalar.Reset();
        Assert.That(lookup.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(lookup.GetInt64(0), Is.EqualTo(9)); lookup.Reset();
        using var blob = db.Prepare("SELECT b FROM t ORDER BY id").Statement!;
        Assert.That(blob.Step(), Is.EqualTo(ResultCode.Row)); SqlValue held = blob.CopyValue(0);
        Assert.That(blob.Step(), Is.EqualTo(ResultCode.Row)); blob.Reset();
        Assert.That(held.Bytes.ToArray(), Is.EqualTo(new byte[] { 1, 2 }));
        db.Execute("ROLLBACK");
    }
}
