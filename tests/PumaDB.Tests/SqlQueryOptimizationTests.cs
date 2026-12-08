using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class SqlQueryOptimizationTests
{
    private const string Setup = "CREATE TABLE t(id INTEGER PRIMARY KEY,k TEXT COLLATE NOCASE,n REAL,b BLOB);" +
        "CREATE TABLE u(id INTEGER PRIMARY KEY,v TEXT);" +
        "INSERT INTO t VALUES(1,'b',2,x'0001'),(2,'A',1,x'02'),(3,'a',3,x'03'),(4,NULL,NULL,x'04');" +
        "INSERT INTO u VALUES(1,'one'),(3,'three');";

    [TestCase("SELECT id,k,n,b FROM t WHERE id>1 LIMIT 2 OFFSET 1")]
    [TestCase("SELECT id,k FROM t WHERE n>1 ORDER BY k COLLATE NOCASE,id DESC LIMIT -1 OFFSET 1")]
    [TestCase("SELECT DISTINCT n FROM t ORDER BY n DESC NULLS FIRST")]
    [TestCase("SELECT k,count(*),sum(n) FROM t GROUP BY k COLLATE BINARY ORDER BY k COLLATE BINARY")]
    [TestCase("SELECT count(*),sum(n),avg(n) FROM t WHERE id>100")]
    [TestCase("SELECT t.id,u.v FROM t LEFT JOIN u ON t.id=u.id WHERE t.id>1 ORDER BY t.id")]
    [TestCase("SELECT t.id,u.id FROM t CROSS JOIN u WHERE t.id<u.id ORDER BY t.id,u.id")]
    [TestCase("SELECT t.id,(SELECT v FROM u WHERE u.id=t.id) FROM t ORDER BY t.id")]
    [TestCase("SELECT id FROM t LIMIT 0")]
    [TestCase("SELECT id FROM t LIMIT 9223372036854775807 OFFSET 9223372036854775807")]
    [TestCase("SELECT 1 AS n,'x' AS value LIMIT 1 OFFSET -3")]
    public void MaterializedStagesKeepNativeRowsTypesAndOrdering(string sql)
    {
        using var managed = Database.Open(":memory:");
        using var native = new NativeDatabase();
        managed.Execute(Setup); native.Execute(Setup);
        var expected = native.Query(sql);
        Assert.That(expected.ResultCode, Is.Zero, expected.Error);
        var actual = managed.Query(sql);
        Assert.That(actual.Count, Is.EqualTo(expected.Rows.Length));
        for (int row = 0; row < actual.Count; row++)
        {
            Assert.That(actual[row].Length, Is.EqualTo(expected.Rows[row].Length));
            for (int column = 0; column < actual[row].Length; column++)
                AssertValue(actual[row][column], expected.Rows[row][column]);
        }
    }

    [Test]
    public void CompleteStoredRowsKeepRowidRealAffinityAndIndependentOwnedCells()
    {
        using var database = Database.Open(":memory:");
        TableDefinition table = TableDefinition.Parse("CREATE TABLE t(id INTEGER PRIMARY KEY,n REAL,b BLOB)");
        byte[] record = RecordCodec.Encode([SqlValue.Null, SqlValue.FromInteger(7), SqlValue.FromBlob([1, 2, 3])]);
        SqlValue[] first = database.DecodeRow(table, record, 42, TextEncoding.Utf8);
        SqlValue[] second = database.DecodeRow(table, record, 43, TextEncoding.Utf8);
        Assert.That(first[0].Integer, Is.EqualTo(42));
        Assert.That(second[0].Integer, Is.EqualTo(43));
        Assert.That(first[1].Type, Is.EqualTo(StorageClass.Real));
        Assert.That(first[1].Real, Is.EqualTo(7));
        first[1] = SqlValue.Null;
        Array.Fill(record, (byte)255);
        Assert.That(second[1].Real, Is.EqualTo(7));
        Assert.That(first[2].Bytes.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3 }));
        Assert.That(second[2].Bytes.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3 }));
    }

    [Test]
    public void ShortReorderedAndGeneratedRecordsKeepTheExistingReadSemantics()
    {
        using var database = Database.Open(":memory:");
        TableDefinition shortTable = TableDefinition.Parse("CREATE TABLE t(id INTEGER PRIMARY KEY,n REAL DEFAULT 5,b TEXT DEFAULT 'tail')");
        SqlValue[] missing = database.DecodeRow(shortTable, RecordCodec.Encode([SqlValue.Null]), 9, TextEncoding.Utf8);
        Assert.That(missing[0].Integer, Is.EqualTo(9));
        Assert.That(missing[1].Type, Is.EqualTo(StorageClass.Real));
        Assert.That(missing[1].Real, Is.EqualTo(5));
        Assert.That(missing[2].GetText(), Is.EqualTo("tail"));

        TableDefinition reordered = TableDefinition.Parse("CREATE TABLE w(v REAL,k TEXT PRIMARY KEY) WITHOUT ROWID");
        SqlValue[] row = database.DecodeRow(reordered, RecordCodec.Encode([SqlValue.FromText("key"), SqlValue.FromInteger(4)]), 0, TextEncoding.Utf8);
        Assert.That(row[0].Type, Is.EqualTo(StorageClass.Real));
        Assert.That(row[0].Real, Is.EqualTo(4));
        Assert.That(row[1].GetText(), Is.EqualTo("key"));

        TableDefinition generated = TableDefinition.Parse("CREATE TABLE g(a REAL,b AS(a+c),c REAL)");
        // Extra stored fields are ignored by the existing record-to-row mapping.
        // A virtual column changes that mapping even when record/column counts match.
        SqlValue[] computed = database.DecodeRow(generated,
            RecordCodec.Encode([SqlValue.FromInteger(2), SqlValue.FromInteger(3), SqlValue.FromText("unused")]), 0, TextEncoding.Utf8);
        Assert.That(computed[0].Real, Is.EqualTo(2));
        Assert.That(computed[1].ToReal(), Is.EqualTo(5));
        Assert.That(computed[2].Real, Is.EqualTo(3));
    }

    [Test]
    public void ProjectedResultsStayIndependentAcrossRowsConversionsResetAndLaterWrites()
    {
        using var database = Database.Open(":memory:");
        database.Execute(Setup);
        using var statement = database.Prepare("SELECT id,n,b FROM t ORDER BY id").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        SqlValue firstBlob = statement.CopyValue(2);
        _ = statement.GetTextUtf8(1);
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(2));
        Assert.That(statement.GetDouble(1), Is.EqualTo(1));
        Assert.That(statement.GetBlob(2).ToArray(), Is.EqualTo(new byte[] { 2 }));
        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
        database.Execute("UPDATE t SET b=x'ff' WHERE id=1");
        Assert.That(firstBlob.Bytes.ToArray(), Is.EqualTo(new byte[] { 0, 1 }));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetBlob(2).ToArray(), Is.EqualTo(new byte[] { 255 }));
    }

    private static void AssertValue(SqlValue actual, NativeValue expected)
    {
        int type = actual.Type switch { StorageClass.Null => 5, StorageClass.Integer => 1, StorageClass.Real => 2, StorageClass.Text => 3, StorageClass.Blob => 4, _ => 0 };
        Assert.That(type, Is.EqualTo(expected.StorageClass));
        switch (type)
        {
            case 1: Assert.That(actual.Integer, Is.EqualTo(expected.Integer)); break;
            case 2: Assert.That(actual.Real, Is.EqualTo(expected.Real)); break;
            case 3: Assert.That(actual.GetText(), Is.EqualTo(expected.Text)); break;
            case 4: Assert.That(actual.Bytes.ToArray(), Is.EqualTo(expected.Blob)); break;
        }
    }
}
