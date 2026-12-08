using NUnit.Framework;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class M19BuiltinBoundaryTests
{
    [Test]
    public void CompileOptionQueriesPreserveNullAndIndexBoundaries()
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        const string sql = "SELECT sqlite_compileoption_used(NULL),sqlite_compileoption_used('')," +
            "sqlite_compileoption_get(-1),sqlite_compileoption_get(2147483647)," +
            "sqlite_compileoption_used('SQLITE_THREADSAFE'),sqlite_compileoption_used('THREADSAFE=')";
        BuiltinFunctionTests.AssertRows(native.Query(sql).Rows, db.Query(sql));
        string[] options = db.Query("PRAGMA compile_options").Select(row => row[0].GetText()).ToArray();
        Assert.That(options, Is.Ordered.Using<string>(StringComparer.Ordinal));
        for (int i = 0; i < options.Length; i++)
        {
            var row = db.Query("SELECT sqlite_compileoption_get(?1),sqlite_compileoption_used(?2)", SqlValue.FromInteger(i), SqlValue.FromText(options[i]))[0];
            Assert.That(row[0].GetText(), Is.EqualTo(options[i]));
            Assert.That(row[1].Integer, Is.EqualTo(1));
        }
        Assert.That(db.Query("SELECT sqlite_compileoption_get(?1)", SqlValue.FromInteger(options.Length))[0][0].Type, Is.EqualTo(StorageClass.Null));
    }

    [TestCase("FFF8000000000000", false), TestCase("7FF8000000000000", false)]
    [TestCase("FFFFFFFFFFFFFFFF", false), TestCase("7FFFFFFFFFFFFFFF", false)]
    [TestCase("FFF8000000000000", true), TestCase("7FF8000000000000", true)]
    public void StoredNaNHasNullTypeEvenWhenOnlySerialMetadataIsRequested(string bits, bool overflow)
    {
        string directory = Path.Combine(Path.GetTempPath(), "pumadb-m19-nan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string file = Path.Combine(directory, "nan.db");
        try
        {
            using (var db = Database.Open(file))
                db.Execute($"CREATE TABLE t(padding BLOB,x REAL);INSERT INTO t VALUES(zeroblob({(overflow ? 1000000 : 0)}),0.5)");
            // SQL normalizes NaN to NULL before writing. Preserve the exact
            // original nan.test technique: inject a stored IEEE NaN directly.
            byte[] data = File.ReadAllBytes(file);
            byte[] original = Convert.FromHexString("3FE0000000000000");
            int position = data.AsSpan().IndexOf(original);
            Assert.That(position, Is.GreaterThanOrEqualTo(0));
            Assert.That(data.AsSpan(position + original.Length).IndexOf(original), Is.EqualTo(-1));
            Convert.FromHexString(bits).CopyTo(data, position);
            File.WriteAllBytes(file, data);
            using var native = new NativeDatabase(file);
            using var puma = Database.Open(file);
            foreach (string sql in new[] {
                "SELECT x,typeof(x),length(x),octet_length(x) FROM t",
                "SELECT typeof(x) FROM t", "SELECT typeof(+x) FROM t",
                "SELECT count(x),count(typeof(x)) FROM t", "SELECT sum(length(x)) FROM t" })
            {
                var expected = native.Query(sql);
                Assert.That(expected.ResultCode, Is.Zero);
                BuiltinFunctionTests.AssertRows(expected.Rows, puma.Query(sql));
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestCase("%.*g", "0.01")]
    [TestCase("%.*s", "'short'")]
    [TestCase("%.*J", "'é😀'")]
    public void LargePrecisionDoesNotRejectSmallFormattingResults(string format, string value)
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        string sql = $"SELECT format('{format}',2147483647,{value})";
        var expected = native.Query(sql);
        Assert.That(expected.ResultCode, Is.Zero);
        BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(sql));
        // Length is an output bound; neither input precision nor a short
        // string argument justifies allocating the requested precision.
        db.Limits.Set(LimitCategory.Length, 64);
        BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(sql));
        Assert.That(db.TryExecute("SELECT format('%1000s','x')"), Is.EqualTo(ResultCode.TooBig));
    }

    [Test]
    public void NaNBindingsAndFunctionResultsUseSqlNullFormatting()
    {
        using var native = new NativeDatabase();
        using var db = Database.Open(":memory:");
        using var callback = db.RegisterScalar("nan_value", 0, (context, _) => context.SetResult(double.NaN));
        const string sql = "SELECT typeof(?1),format('%.20f',?1)";
        var expected = native.Query(sql, NativeValue.From(double.NaN));
        BuiltinFunctionTests.AssertRows(expected.Rows, db.Query(sql, SqlValue.FromReal(double.NaN)));
        BuiltinFunctionTests.AssertRows(expected.Rows, db.Query("SELECT typeof(nan_value()),format('%.20f',nan_value())"));
        Assert.That(SqliteUtilities.Format("%.20f", SqlValue.FromReal(double.NaN)), Is.EqualTo("0.00000000000000000000"));
    }

    [Test]
    public void CallbackResultsAndBindingsOwnTheirBytesBeyondResetAndClose()
    {
        byte[] bytes = [0x61, 0, 0xff, 0x62];
        byte[] expected = [.. bytes];
        var db = Database.Open(":memory:");
        using var function = db.RegisterScalar("owned_result", 0, (context, _) =>
        {
            context.SetResult(SqlValue.BorrowBlob(bytes));
            bytes.AsSpan().Fill(0xcc);
        });
        SqlValue result;
        using (var statement = db.Prepare("SELECT owned_result(),?1").Statement!)
        {
            Assert.That(statement.BindValue(1, SqlValue.BorrowBlob(expected)), Is.EqualTo(ResultCode.Ok));
            expected.AsSpan().Fill(0xdd);
            Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
            result = statement.GetValue(0);
            Assert.That(statement.GetValue(1).Bytes.ToArray(), Is.EqualTo(new byte[] { 0x61, 0, 0xff, 0x62 }));
            Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            Assert.That(statement.ClearBindings(), Is.EqualTo(ResultCode.Ok));
        }
        db.Dispose();
        Assert.That(result.Bytes.ToArray(), Is.EqualTo(new byte[] { 0x61, 0, 0xff, 0x62 }));
    }

    [TestCase("->")]
    [TestCase("->>")]
    public void JsonOperatorOverrideIsBoundBeforeConstantFolding(string operation)
    {
        using var db = Database.Open(":memory:");
        using var statement = db.Prepare($"SELECT '{{\"a\":1}}' {operation} 'a'").Statement!;
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        statement.Reset();
        using var function = db.RegisterScalar(operation, 2, (context, values) =>
            context.SetText(values[0].GetText() + ":" + values[1].GetText()));
        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
        Assert.That(statement.GetText(0), Is.EqualTo("{\"a\":1}:a"));
        statement.Reset();
    }
}
