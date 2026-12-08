using System.Text;
using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class PrepareTextOptimizationTests
{
    [TestCase(false), TestCase(true)]
    public void Utf8LengthProofPreservesOriginalBytesAndNulPrefixLimits(bool nulTail)
    {
        byte[] bytes = [.. Encoding.UTF8.GetBytes("SELECT '"), 0xff, 0xfe, 0x80, 0xc0, 0xe2, 0x82,
            .. Encoding.UTF8.GetBytes("' AS v;"), .. nulTail ? new byte[] { 0, 0xff, 0xff, 0xff } : Array.Empty<byte>()];
        string normalized = Encoding.UTF8.GetString(bytes);
        using var native = new NativeDatabase();
        int prefixLength = native.InspectPrepare(bytes).Tail;
        using var db = Database.Open(":memory:");
        foreach (int limit in new[] { bytes.Length - 1, bytes.Length, prefixLength - 1, prefixLength,
            bytes.Length * 3 - 1, bytes.Length * 3 })
        {
            db.Limits.Set(LimitCategory.SqlLength, limit);
            var result = db.Prepare(bytes);
            using var statement = result.Statement;
            Assert.That(result.Code, Is.EqualTo(bytes.Length > limit ? ResultCode.TooBig : ResultCode.Ok),
                $"raw {bytes.Length}, original prefix {prefixLength}, limit {limit}");
            if (statement is not null)
            {
                Assert.That(statement.Sql, Is.EqualTo(normalized));
                Assert.That(statement.GetSqlUtf8(), Is.EqualTo(bytes));
                Assert.That(statement.GetColumnName(0), Is.EqualTo("v"));
                Assert.That(result.ConsumedUtf8Bytes, Is.EqualTo(prefixLength));
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                Assert.That(statement.GetTextUtf8(0).ToArray(), Is.EqualTo(new byte[] { 0xff, 0xfe, 0x80, 0xc0, 0xe2, 0x82 }));
            }
        }
    }

    [TestCase("SELECT '😀é' AS \"名\",?1; SELECT 2")]
    [TestCase("SELECT 'a\ud800b', '\udc00';")]
    [TestCase("SELECT ?1 /* é */;\0 invalid")]
    [TestCase("SELECT '😀' + FROM")]
    public void TextAndUtf8PrepareKeepNormalizationMetadataTailsAndErrors(string sql)
    {
        using var textDb = Database.Open(":memory:");
        using var bytesDb = Database.Open(":memory:");
        byte[] encoded = Encoding.UTF8.GetBytes(sql);
        var text = textDb.Prepare(sql);
        var bytes = bytesDb.Prepare(encoded);
        using var textStatement = text.Statement;
        using var bytesStatement = bytes.Statement;
        Assert.That(text.Code, Is.EqualTo(bytes.Code));
        Assert.That(text.ConsumedUtf8Bytes, Is.EqualTo(bytes.ConsumedUtf8Bytes));
        Assert.That(textDb.LastError?.SqlByteOffset, Is.EqualTo(bytesDb.LastError?.SqlByteOffset));
        if (textStatement is null)
        {
            Assert.That(bytesStatement, Is.Null);
            return;
        }
        Assert.That(textStatement.Sql, Is.EqualTo(Encoding.UTF8.GetString(encoded)));
        Assert.That(textStatement.ParameterCount, Is.EqualTo(bytesStatement!.ParameterCount));
        Assert.That(textStatement.ColumnCount, Is.EqualTo(bytesStatement.ColumnCount));
        for (int i = 0; i < textStatement.ColumnCount; i++)
            Assert.That(textStatement.GetColumnName(i), Is.EqualTo(bytesStatement.GetColumnName(i)));
    }

    [Test]
    public void TextPrepareStillChecksUtf8LengthIncludingBytesAfterNul()
    {
        using var db = Database.Open(":memory:");
        string sql = "SELECT 'é';\0tail";
        int length = Encoding.UTF8.GetByteCount(sql);
        db.Limits.Set(LimitCategory.SqlLength, length - 1);
        Assert.That(db.Prepare(sql).Code, Is.EqualTo(ResultCode.TooBig));
        db.Limits.Set(LimitCategory.SqlLength, length);
        var result = db.Prepare(sql);
        using var statement = result.Statement;
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
    }

    [TestCase("SELECT 'é😀' AS \"名\";")]
    [TestCase("SELECT ';' AS value;")]
    [TestCase("SELECT 1 /* ; hidden */ + 2 AS value;")]
    [TestCase("SELECT 1;\0")]
    public void LongUtf8InputsRetainFullOwnedSqlAfterDisposal(string first)
    {
        byte[] input = [..Encoding.UTF8.GetBytes(first + new string(' ', 4096)), 0xff, 0xe2, 0x82,
            ..Encoding.UTF8.GetBytes(" SELECT 'tail';")];
        string expected = Encoding.UTF8.GetString(input);
        using var db = Database.Open(":memory:");
        var result = db.Prepare(input);
        Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
        var statement = result.Statement!;
        Array.Clear(input);
        Assert.That(statement.Sql, Is.EqualTo(expected));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        statement.Dispose();
        Assert.That(statement.Sql, Is.EqualTo(expected));
    }

    [TestCase("a"), TestCase("é"), TestCase("漢"), TestCase("\ud800")]
    public void StringLengthUpperBoundPreservesExactFullInputLimits(string tailUnit)
    {
        string sql = "SELECT 1;\0" + string.Concat(Enumerable.Repeat(tailUnit, 1024));
        int actual = Encoding.UTF8.GetByteCount(sql), bound = sql.Length * 3;
        using var db = Database.Open(":memory:");
        foreach (int limit in new[] { actual - 1, actual, bound - 1, bound })
        {
            db.Limits.Set(LimitCategory.SqlLength, limit);
            var result = db.Prepare(sql);
            using var statement = result.Statement;
            Assert.That(result.Code, Is.EqualTo(actual > limit ? ResultCode.TooBig : ResultCode.Ok));
            if (statement is not null) Assert.That(statement.Sql, Is.EqualTo(Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(sql))));
        }
    }

    [Test]
    public void SchemaIndependentPreparationDoesNotOpenAReadSnapshot()
    {
        var vfs = new MemoryVfs();
        using var db = Database.Open("/constant-prepare", new() { Vfs = vfs });
        vfs.ClearOperations();
        foreach (string sql in new[] { "SELECT ?1+2 AS result", "SELECT abs(-3), (SELECT 4)", "SELECT 'FROM' AS \"WITH\"" })
        {
            var result = db.Prepare(sql);
            using var statement = result.Statement;
            Assert.That(result.Code, Is.EqualTo(ResultCode.Ok));
        }
        Assert.That(vfs.Operations, Is.Empty);
        Assert.That(db.GetTransactionState(), Is.EqualTo(TransactionState.None));
    }

    [Test]
    public void InTableShorthandStillLoadsSchemaAndConstantStatementsSurviveSchemaChanges()
    {
        var vfs = new MemoryVfs();
        using (var setup = Database.Open("/prepare-in", new() { Vfs = vfs }))
            setup.Execute("CREATE TABLE t(value); INSERT INTO t VALUES(1)");
        using var db = Database.Open("/prepare-in", new() { Vfs = vfs });
        var constant = db.Prepare("SELECT 7");
        using var statement = constant.Statement!;
        Assert.That(db.Query("SELECT 1 IN t")[0][0].Integer, Is.EqualTo(1));
        db.Execute("CREATE TABLE added(value)");
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetInt64(0), Is.EqualTo(7));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done));
        db.Limits.Set(LimitCategory.Schema, 0);
        Assert.That(db.Prepare("SELECT 1").Code, Is.EqualTo(ResultCode.Error));
    }
}
