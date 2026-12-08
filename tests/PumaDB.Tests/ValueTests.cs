using System.Globalization;
using NUnit.Framework;
using PumaDB.Values;
using PumaDB.Tests.Native;

namespace PumaDB.Tests;

[TestFixture]
public sealed class ValueTests
{
    [TestCase("", Affinity.Blob)]
    [TestCase("BLOB", Affinity.Blob)]
    [TestCase("VARCHAR(30)", Affinity.Text)]
    [TestCase("FLOATING POINT", Affinity.Integer)]
    [TestCase("STRING", Affinity.Numeric)]
    [TestCase("DOUBLE", Affinity.Real)]
    [TestCase("CHARINT", Affinity.Integer)]
    public void DeclaredTypesUseSqliteSubstringPriority(string type, Affinity affinity) =>
        Assert.That(SqliteAffinity.FromDeclaration(System.Text.Encoding.UTF8.GetBytes(type)), Is.EqualTo(affinity));

    [Test]
    public void OrderingIsExactAcrossNumericBoundaryAndStorageClasses()
    {
        Assert.That(SqlValue.Compare(SqlValue.FromInteger(9007199254740993), SqlValue.FromReal(9007199254740992d)), Is.GreaterThan(0));
        Assert.That(SqlValue.Compare(SqlValue.FromInteger(long.MaxValue), SqlValue.FromReal(9223372036854775808d)), Is.LessThan(0));
        Assert.That(SqlValue.Compare(SqlValue.FromInteger(long.MinValue), SqlValue.FromReal(-9223372036854775808d)), Is.Zero);
        SqlValue[] ordered = [SqlValue.Null, SqlValue.FromInteger(-1), SqlValue.FromReal(0.1), SqlValue.FromInteger(2), SqlValue.FromText("1"), SqlValue.FromBlob([])];
        for (int i = 1; i < ordered.Length; i++) Assert.That(SqlValue.Compare(ordered[i - 1], ordered[i]), Is.LessThan(0));
    }

    [Test]
    public void CollationsUseAsciiAndExplicitLengths()
    {
        Assert.That(SqliteText.Compare("ABz"u8, "abZ"u8, BuiltinCollation.NoCase), Is.Zero);
        Assert.That(SqliteText.Compare("Ä"u8, "ä"u8, BuiltinCollation.NoCase), Is.Not.Zero);
        Assert.That(SqliteText.Compare("a\0x"u8, "A\0z"u8, BuiltinCollation.NoCase), Is.Zero);
        Assert.That(SqliteText.Compare("a\0x"u8, "A\0"u8, BuiltinCollation.NoCase), Is.GreaterThan(0));
        Assert.That(SqliteText.Compare("a\0x"u8, "a\0z"u8), Is.LessThan(0));
        Assert.That(SqliteText.Compare("abc  "u8, "abc"u8, BuiltinCollation.RTrim), Is.Zero);
        Assert.That(SqliteText.Compare("abc\t"u8, "abc"u8, BuiltinCollation.RTrim), Is.Not.Zero);
        Assert.That(SqliteText.CharacterLength("ab\0c"u8), Is.EqualTo(2));
        Assert.That(SqlValue.FromText("ab\0c").ByteLength, Is.EqualTo(4));
    }

    [Test]
    public void UtfConversionsMatchPinnedPermissiveInvalidHandling()
    {
        Assert.That(Convert.ToHexString(SqliteText.Convert([0x80], TextEncoding.Utf8, TextEncoding.Utf16LittleEndian)), Is.EqualTo("8000"));
        Assert.That(Convert.ToHexString(SqliteText.Convert([0xc0, 0x80], TextEncoding.Utf8, TextEncoding.Utf16LittleEndian)), Is.EqualTo("FDFF"));
        Assert.That(Convert.ToHexString(SqliteText.Convert([0xe0, 0x82, 0x80], TextEncoding.Utf8, TextEncoding.Utf16LittleEndian)), Is.EqualTo("8000"));
        Assert.That(Convert.ToHexString(SqliteText.Convert([0x00, 0xd8], TextEncoding.Utf16LittleEndian, TextEncoding.Utf8)), Is.EqualTo("EDA080"));
        Assert.That(Convert.ToHexString(SqliteText.Convert([0x61, 0x00, 0xff], TextEncoding.Utf16LittleEndian, TextEncoding.Utf8)), Is.EqualTo("61"));
        var bom = SqlValue.FromText([0xfe, 0xff, 0, 65], TextEncoding.Utf16LittleEndian);
        Assert.That(bom.Encoding, Is.EqualTo(TextEncoding.Utf16BigEndian));
        Assert.That(bom.GetText(), Is.EqualTo("A"));
        string text = "zero\0é漢🙂";
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        foreach (TextEncoding encoding in new[] { TextEncoding.Utf16LittleEndian, TextEncoding.Utf16BigEndian })
            Assert.That(SqliteText.Convert(SqliteText.Convert(bytes, TextEncoding.Utf8, encoding), encoding, TextEncoding.Utf8), Is.EqualTo(bytes));
    }

    [Test]
    public void OwnedAndBorrowedCellsHaveExplicitLifetimesAndMetadata()
    {
        byte[] source = [1, 2, 3];
        SqlValue copy = SqlValue.FromBlob(source).WithMetadata(74, fromBind: true);
        SqlValue borrowed = SqlValue.BorrowBlob(source);
        source[0] = 9;
        Assert.That(copy.Bytes[0], Is.EqualTo(1));
        Assert.That(borrowed.Bytes[0], Is.EqualTo(9));
        Assert.That(copy.Flags.HasFlag(ValueFlags.FromBind), Is.True);
        Assert.That(copy.Subtype, Is.EqualTo(74));
        Assert.That(copy.OwnedCopy().Subtype, Is.EqualTo(74));
    }

    [Test]
    public void NumericCastAndAffinityDifferentialCorpus()
    {
        using NativeDatabase native = new();
        string[] samples = ["", " ", ".", "+", "-", "1", "-0", "01", "1.0", ".5", "12.", "1e3", "12e+", "12abc", "0x12",
            "  -123.99xyz", "9223372036854775807", "9223372036854775808", "-9223372036854775808", "-9223372036854775809",
            "1e999", "-1e999", "1e-999", "3500000000000000.2500001", "2251799813685248.0", "NaN", "Infinity", "1\0x", "9007199254740993\0x", "\u00a012", "123é"];
        native.Execute("CREATE TABLE affinity(n NUMERIC, i INTEGER, r REAL, t TEXT)");
        foreach (string text in samples)
        {
            SqlValue cell = SqlValue.FromText(text);
            foreach (var (sql, affinity) in new[] { ("INTEGER", Affinity.Integer), ("REAL", Affinity.Real), ("NUMERIC", Affinity.Numeric), ("TEXT", Affinity.Text), ("BLOB", Affinity.Blob) })
            {
                NativeResult result = native.Query($"SELECT CAST(? AS {sql})", NativeValue.From(text));
                AssertEquivalent(cell.Cast(affinity), result.Rows[0][0], $"{sql}({text})");
            }
            native.Query("INSERT INTO affinity VALUES(?1,?1,?1,?1)", NativeValue.From(text));
            NativeValue[] row = native.Query("SELECT n,i,r,t FROM affinity ORDER BY rowid DESC LIMIT 1").Rows[0];
            foreach (var (affinity, index) in new[] { (Affinity.Numeric, 0), (Affinity.Integer, 1), (Affinity.Real, 2), (Affinity.Text, 3) })
                AssertEquivalent(cell.ApplyAffinity(affinity), row[index], $"affinity {affinity}({text})");
        }
    }

    [Test]
    public void Utf16NumericStatusAndRealAffinityMatchNative()
    {
        foreach (TextEncoding encoding in new[] { TextEncoding.Utf16LittleEndian, TextEncoding.Utf16BigEndian })
        {
            using NativeDatabase native = new();
            native.Execute(encoding == TextEncoding.Utf16LittleEndian ? "PRAGMA encoding='UTF-16le'" : "PRAGMA encoding='UTF-16be'");
            native.Execute("CREATE TABLE t(n NUMERIC, i INTEGER, r REAL)");
            foreach (string input in new[] { "1.5é", "1.5漢", "1\0漢", "123é", "12e4漢", "9007199254740993", "1\0x" })
            {
                SqlValue managed = SqlValue.FromText(input).Reencode(encoding);
                NativeValue parameter = NativeValue.From(input);
                foreach (var (sql, affinity) in new[] { ("INTEGER", Affinity.Integer), ("REAL", Affinity.Real), ("NUMERIC", Affinity.Numeric) })
                    AssertEquivalent(managed.Cast(affinity), native.Query($"SELECT CAST(?1 AS {sql})", parameter).Rows[0][0], $"{encoding} {sql}({input})");
                AssertEquivalent(SqlValue.Add(managed, SqlValue.FromInteger(1)), native.Query("SELECT ?1+1", parameter).Rows[0][0], $"{encoding} {input}+1");
            }
            foreach (double input in new[] { 0d, -0d, 1d, -1d, 1.25d, 9223372036854775808d, -9223372036854775808d })
            {
                native.Query("INSERT INTO t VALUES(?1,?1,?1)", NativeValue.From(input));
                NativeValue[] row = native.Query("SELECT n,i,r FROM t ORDER BY rowid DESC LIMIT 1").Rows[0];
                SqlValue managed = SqlValue.FromReal(input);
                AssertEquivalent(managed.ApplyAffinity(Affinity.Numeric), row[0]);
                AssertEquivalent(managed.ApplyAffinity(Affinity.Integer), row[1]);
                AssertEquivalent(managed.ApplyAffinity(Affinity.Real), row[2]);
            }
        }
    }

    [Test]
    public void RealParsingAndFormattingRandomDifferential()
    {
        using NativeDatabase native = new();
        Random random = new(54001);
        byte[] bits = new byte[8];
        for (int i = 0; i < 1200; i++)
        {
            random.NextBytes(bits);
            double value = BitConverter.ToDouble(bits);
            if (!double.IsFinite(value)) continue;
            string expected = native.Query("SELECT CAST(? AS TEXT)", NativeValue.From(value)).Rows[0][0].Text!;
            Assert.That(SqliteNumeric.FormatReal(value), Is.EqualTo(expected), value.ToString("R", CultureInfo.InvariantCulture));
            string decimalText = (random.Next(2) == 0 ? "-" : "") + random.NextInt64() + "." + random.NextInt64() + "e" + random.Next(-360, 340);
            double parsed = native.Query("SELECT CAST(? AS REAL)", NativeValue.From(decimalText)).Rows[0][0].Real;
            SqliteNumeric.ParseReal(System.Text.Encoding.UTF8.GetBytes(decimalText), out double actual);
            Assert.That(BitConverter.DoubleToUInt64Bits(actual), Is.EqualTo(BitConverter.DoubleToUInt64Bits(parsed)), decimalText);
        }
    }

    internal static void AssertEquivalent(SqlValue actual, NativeValue expected, string label = "")
    {
        int nativeClass = actual.Type switch { StorageClass.Null => 5, StorageClass.Integer => 1, StorageClass.Real => 2, StorageClass.Text => 3, _ => 4 };
        Assert.That(nativeClass, Is.EqualTo(expected.StorageClass), label);
        switch (actual.Type)
        {
            case StorageClass.Integer: Assert.That(actual.Integer, Is.EqualTo(expected.Integer), label); break;
            case StorageClass.Real: Assert.That(actual.Real, Is.EqualTo(expected.Real), label); break;
            case StorageClass.Text: Assert.That(actual.GetText(), Is.EqualTo(expected.Text), label); break;
            case StorageClass.Blob: Assert.That(actual.Bytes.ToArray(), Is.EqualTo(expected.Blob), label); break;
        }
    }

    [Test]
    public void ArithmeticOverflowNullsAndNumericPrefixesMatchNative()
    {
        using NativeDatabase native = new();
        (SqlValue Managed, NativeValue Native)[] corpus = [
            (SqlValue.Null, NativeValue.Null),
            (SqlValue.FromInteger(long.MinValue), NativeValue.From(long.MinValue)),
            (SqlValue.FromInteger(long.MaxValue), NativeValue.From(long.MaxValue)),
            (SqlValue.FromInteger(0), NativeValue.From(0L)),
            (SqlValue.FromInteger(-1), NativeValue.From(-1L)),
            (SqlValue.FromReal(1.25), NativeValue.From(1.25)),
            (SqlValue.FromReal(double.PositiveInfinity), NativeValue.From(double.PositiveInfinity)),
            (SqlValue.FromText("1.0"), NativeValue.From("1.0")),
            (SqlValue.FromText("123abc"), NativeValue.From("123abc")),
            (SqlValue.FromText("1\0x"), NativeValue.From("1\0x")),
            (SqlValue.FromText("1e2"), NativeValue.From("1e2")),
            (SqlValue.FromText("word"), NativeValue.From("word"))];
        (string Sql, Func<SqlValue, SqlValue, SqlValue> Function)[] operations =
            [("+", SqlValue.Add), ("-", SqlValue.Subtract), ("*", SqlValue.Multiply), ("/", SqlValue.Divide), ("%", SqlValue.Remainder)];
        foreach (var a in corpus)
        foreach (var b in corpus)
        foreach (var operation in operations)
            AssertEquivalent(operation.Function(a.Managed, b.Managed), native.Query($"SELECT ?1 {operation.Sql} ?2", a.Native, b.Native).Rows[0][0],
                $"{a.Native} {operation.Sql} {b.Native}");
    }
}
