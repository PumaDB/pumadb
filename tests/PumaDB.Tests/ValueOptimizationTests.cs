using NUnit.Framework;
using PumaDB.Tests.Native;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class ValueOptimizationTests
{
    [Test]
    public void LeadingDigitDispatchPreservesSignsWhitespaceAndMalformedPrefixes()
    {
        using NativeDatabase native = new();
        native.Execute("CREATE TABLE numeric_input(n NUMERIC)");
        foreach (string number in new[] { "1234567.75", ".75", "0", "1e+", "9223372036854775808" })
        for (int prefix = 0; prefix < 128; prefix++)
        {
            string text = (char)prefix + number;
            SqlValue value = SqlValue.FromText(text);
            NativeValue parameter = NativeValue.From(text);
            ValueTests.AssertEquivalent(value.Cast(Affinity.Real), native.Query("SELECT CAST(?1 AS REAL)", parameter).Rows[0][0], text);
            native.Query("INSERT INTO numeric_input VALUES(?1)", parameter);
            ValueTests.AssertEquivalent(value.ApplyAffinity(Affinity.Numeric), native.Query("SELECT n FROM numeric_input ORDER BY rowid DESC LIMIT 1").Rows[0][0], text);
        }
    }

    [Test]
    public void ExactOperandDecimalConversionKeepsNativeRoundingAtFastPathBoundaries()
    {
        using NativeDatabase native = new();
        Random random = new(54012);
        List<ulong> mantissas = [0, 1, 5, 25, 125, 999999999999999, 9007199254740991, 9007199254740992,
            9007199254740993, (ulong)long.MaxValue, ulong.MaxValue];
        for (int i = 0; i < 100; i++) mantissas.Add((ulong)random.NextInt64(1, 9007199254740993));
        foreach (ulong mantissa in mantissas)
        for (int exponent = -23; exponent <= 23; exponent++)
        foreach (string sign in new[] { "", "-" })
        {
            string text = sign + mantissa.ToString(System.Globalization.CultureInfo.InvariantCulture) + "e" + exponent;
            double expected = native.Query("SELECT CAST(?1 AS REAL)", NativeValue.From(text)).Rows[0][0].Real;
            SqliteNumeric.ParseReal(System.Text.Encoding.UTF8.GetBytes(text), out double actual);
            Assert.That(BitConverter.DoubleToUInt64Bits(actual), Is.EqualTo(BitConverter.DoubleToUInt64Bits(expected)), text);
        }
    }

    [TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void NumericUtf16ChunkAndScratchBoundariesPreserveNonAsciiStatus(TextEncoding encoding)
    {
        using NativeDatabase native = new();
        native.Execute(encoding == TextEncoding.Utf16LittleEndian ? "PRAGMA encoding='UTF-16le'" : "PRAGMA encoding='UTF-16be'");
        native.Execute("CREATE TABLE t(n NUMERIC)");
        foreach (int length in new[] { 0, 7, 8, 9, 15, 16, 17, 255, 256, 257, 512, 513 })
        foreach (string suffix in new[] { ".75", "é", "漢", "\0漢", "e+", " ", "" })
        {
            string text = new string('0', length) + "1" + suffix;
            SqlValue value = SqlValue.FromText(text).Reencode(encoding);
            NativeValue parameter = NativeValue.From(text);
            ValueTests.AssertEquivalent(value.Cast(Affinity.Numeric), native.Query("SELECT CAST(?1 AS NUMERIC)", parameter).Rows[0][0], text);
            ValueTests.AssertEquivalent(SqlValue.Add(value, SqlValue.FromInteger(0)), native.Query("SELECT ?1+0", parameter).Rows[0][0], text);
            native.Query("INSERT INTO t VALUES(?1)", parameter);
            ValueTests.AssertEquivalent(value.ApplyAffinity(Affinity.Numeric), native.Query("SELECT n FROM t ORDER BY rowid DESC LIMIT 1").Rows[0][0], text);
        }
    }

    [Test]
    public void OwnedSnapshotsReusePrivateImmutableBytesWhileBorrowedSnapshotsDetach()
    {
        byte[] source = [1, 2, 3, 4];
        SqlValue borrowed = SqlValue.BorrowText(source).WithMetadata(17, fromBind: true, noChange: true);
        SqlValue snapshot = borrowed.OwnedCopy();
        source[0] = 99;
        Assert.That(snapshot.Bytes[0], Is.EqualTo(1));
        Assert.That(snapshot.Flags, Is.EqualTo(ValueFlags.Owned | ValueFlags.HasSubtype | ValueFlags.FromBind | ValueFlags.NoChange));
        Assert.That(snapshot.Subtype, Is.EqualTo(17));
        for (int i = 0; i < 100; i++) snapshot = snapshot.OwnedCopy();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) snapshot = snapshot.OwnedCopy();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero, "Repeated snapshots of already-private immutable bytes should not allocate.");
        Assert.That(snapshot.Bytes.ToArray(), Is.EqualTo(new byte[] { 1, 2, 3, 4 }));
        Assert.That(snapshot.Subtype, Is.EqualTo(17));
    }

    [Test]
    public void ByteInterpretationCastsCannotClaimOwnershipOfBorrowedMemory()
    {
        byte[] source = [65, 66, 67];
        SqlValue borrowedBlob = SqlValue.BorrowText(source).Cast(Affinity.Blob);
        SqlValue borrowedText = SqlValue.BorrowBlob(source).Cast(Affinity.Text);
        SqlValue blobSnapshot = borrowedBlob.OwnedCopy(), textSnapshot = borrowedText.OwnedCopy();
        source[0] = 90;
        Assert.That(borrowedBlob.Flags, Is.EqualTo(ValueFlags.Borrowed));
        Assert.That(borrowedText.Flags, Is.EqualTo(ValueFlags.Borrowed));
        Assert.That(borrowedBlob.Bytes[0], Is.EqualTo(90));
        Assert.That(borrowedText.Bytes[0], Is.EqualTo(90));
        Assert.That(blobSnapshot.Bytes[0], Is.EqualTo(65));
        Assert.That(textSnapshot.Bytes[0], Is.EqualTo(65));
        Assert.That(blobSnapshot.Flags, Is.EqualTo(ValueFlags.Owned));
        Assert.That(textSnapshot.Flags, Is.EqualTo(ValueFlags.Owned));
    }

    [Test]
    public void StringConstructionAllocatesOneUtf8Array()
    {
        string input = new('x', 256);
        SqlValue value = SqlValue.FromText(input);
        for (int i = 0; i < 100; i++) value = SqlValue.FromText(input);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) value = SqlValue.FromText(input);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.LessThan(320_000), "Encoding a managed string must not copy its new private UTF-8 array again.");
        Assert.That(value.GetText(), Is.EqualTo(input));
        Assert.That(value.Flags, Is.EqualTo(ValueFlags.Owned));
    }

    [Test]
    public void IntegerTextFormattingUsesOnlyItsOwnedUtf8Buffer()
    {
        long[] integers = [0, -1, 1, long.MinValue, long.MaxValue];
        using NativeDatabase native = new();
        foreach (long integer in integers)
            ValueTests.AssertEquivalent(SqlValue.FromInteger(integer).Cast(Affinity.Text), native.Query("SELECT CAST(?1 AS TEXT)", NativeValue.From(integer)).Rows[0][0]);
        SqlValue value = SqlValue.Null;
        for (int i = 0; i < 100; i++) value = SqlValue.FromInteger(long.MinValue).Cast(Affinity.Text);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) value = SqlValue.FromInteger(long.MinValue).Cast(Affinity.Text);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.LessThan(64_000), "Integer-to-text formatting should not allocate an intermediate UTF-16 string.");
        Assert.That(value.GetText(), Is.EqualTo("-9223372036854775808"));
    }

    [Test]
    public void DecimalAndMalformedNumericPathsPreserveNativeResultsAndUtf16Status()
    {
        string[] samples = ["12345.75", "-17.0", "1e2", "-1e-999", "12e+", "1.5é", "1.5漢", "1\0漢",
            "9007199254740993", "9223372036854775808", "-9223372036854775809", "00000000000000000000000000000123", "", " ", ".", "-", "12abc",
            "\0", "1\0e99", "1 \0tail", "1e\0tail", "1e+\0tail", "1.\0tail", " .\0tail", "-\0tail",
            "2251799813685247", "2251799813685248", "2251799813685249", "-2251799813685247", "-2251799813685248", "-2251799813685249",
            "2251799813685248\0tail", "9007199254740993\0tail", "1e2漢", "100.0漢", "-0"];
        foreach (TextEncoding encoding in Enum.GetValues<TextEncoding>())
        {
            using NativeDatabase native = new();
            native.Execute(encoding switch { TextEncoding.Utf16LittleEndian => "PRAGMA encoding='UTF-16le'", TextEncoding.Utf16BigEndian => "PRAGMA encoding='UTF-16be'", _ => "PRAGMA encoding='UTF-8'" });
            native.Execute("CREATE TABLE t(n NUMERIC)");
            foreach (string sample in samples)
            {
                SqlValue value = SqlValue.FromText(sample).Reencode(encoding);
                NativeValue parameter = NativeValue.From(sample);
                ValueTests.AssertEquivalent(value.Cast(Affinity.Numeric), native.Query("SELECT CAST(?1 AS NUMERIC)", parameter).Rows[0][0], $"{encoding}: cast {sample}");
                ValueTests.AssertEquivalent(SqlValue.Add(value, SqlValue.FromInteger(0)), native.Query("SELECT ?1+0", parameter).Rows[0][0], $"{encoding}: addition {sample}");
                native.Query("INSERT INTO t VALUES(?1)", parameter);
                ValueTests.AssertEquivalent(value.ApplyAffinity(Affinity.Numeric), native.Query("SELECT n FROM t ORDER BY rowid DESC LIMIT 1").Rows[0][0], $"{encoding}: affinity {sample}");
            }
        }
    }

    [Test]
    public void ReencodingExposesOnlyLogicalOutputAndPreservesOwnershipMetadata()
    {
        SqlValue original = SqlValue.FromText("a🙂漢\0tail").WithMetadata(45, fromBind: true);
        foreach (TextEncoding encoding in Enum.GetValues<TextEncoding>())
        {
            SqlValue translated = original.Reencode(encoding);
            Assert.That(translated.Bytes.ToArray(), Is.EqualTo(SqliteText.Convert(original.Bytes, original.Encoding, encoding)));
            Assert.That(translated.Reencode(TextEncoding.Utf8).GetText(), Is.EqualTo("a🙂漢\0tail"));
            Assert.That(translated.Flags, Is.EqualTo(original.Flags));
            Assert.That(translated.Subtype, Is.EqualTo(45));
            Assert.That(translated.ByteLength, Is.EqualTo(translated.Bytes.Length));
        }
    }

    [Test]
    public void NumericAffinityOnTextAndRealCellsMatchesNativeAroundIntegerBoundaries()
    {
        using NativeDatabase native = new();
        native.Execute("CREATE TABLE affinity(n NUMERIC, i INTEGER, r REAL)");
        double[] values = [-0.0, 0.5, -0.5, 1.0, 1.25, -1.25, 2251799813685247.5, 2251799813685248.0,
            9007199254740992.0, -9223372036854775808.0, 9223372036854775808.0, double.PositiveInfinity];
        foreach (double value in values)
        foreach (bool text in new[] { false, true })
        {
            string rendered = value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            SqlValue managed = text ? SqlValue.FromText(rendered) : SqlValue.FromReal(value);
            NativeValue input = text ? NativeValue.From(rendered) : NativeValue.From(value);
            native.Query("INSERT INTO affinity VALUES(?1,?1,?1)", input);
            NativeValue[] expected = native.Query("SELECT n,i,r FROM affinity ORDER BY rowid DESC LIMIT 1").Rows[0];
            ValueTests.AssertEquivalent(managed.ApplyAffinity(Affinity.Numeric), expected[0], $"{text} {rendered}: NUMERIC");
            ValueTests.AssertEquivalent(managed.ApplyAffinity(Affinity.Integer), expected[1], $"{text} {rendered}: INTEGER");
            ValueTests.AssertEquivalent(managed.ApplyAffinity(Affinity.Real), expected[2], $"{text} {rendered}: REAL");
        }
    }

    [TestCase("blob real text int", Affinity.Integer)]
    [TestCase("BLOB REAL CHAR", Affinity.Text)]
    [TestCase("REALBLOB", Affinity.Blob)]
    [TestCase("BLOBREAL", Affinity.Blob)]
    [TestCase("intentionally float", Affinity.Integer)]
    [TestCase("floating point", Affinity.Integer)]
    [TestCase("text blob doub", Affinity.Text)]
    [TestCase("\0INT", Affinity.Integer)]
    [TestCase("I", Affinity.Numeric), TestCase("IN", Affinity.Numeric), TestCase("TIN", Affinity.Numeric)]
    [TestCase("iNt", Affinity.Integer), TestCase("xInT", Affinity.Integer), TestCase("INTX", Affinity.Integer)]
    public void DeclaredAffinityRetainsSubstringPrecedence(string declaration, Affinity expected) =>
        Assert.That(SqliteAffinity.FromDeclaration(System.Text.Encoding.UTF8.GetBytes(declaration)), Is.EqualTo(expected));

    [Test]
    public void AffinityHashCannotTurnPunctuationOrNonAsciiBytesIntoKeywords()
    {
        // Reference the original explicit ASCII folding and substring rules.
        // Exercise every byte inside and beside each recognized spelling so
        // the rolling hash's case-fold shortcut cannot synthesize a keyword.
        string[] keywords = ["INT", "CHAR", "CLOB", "TEXT", "BLOB", "REAL", "FLOA", "DOUB"];
        foreach (string keyword in keywords)
        {
            byte[] input = System.Text.Encoding.ASCII.GetBytes("[ " + keyword + " ]");
            for (int position = 0; position < input.Length; position++)
            {
                byte original = input[position];
                for (int candidate = 0; candidate <= byte.MaxValue; candidate++)
                {
                    input[position] = (byte)candidate;
                    Affinity expected = ReferenceAffinity(input);
                    Affinity actual = SqliteAffinity.FromDeclaration(input);
                    if (actual != expected)
                        Assert.Fail($"{keyword}, position {position}, byte {candidate:X2}: {actual} != {expected}");
                }
                input[position] = original;
            }
        }
    }

    [TestCase("CHAR"), TestCase("CLOB"), TestCase("TEXT")]
    public void TextAffinitySuffixKeepsIntegerPrecedenceAcrossByteBoundaries(string textMarker)
    {
        foreach (int offset in new[] { 0, 1, 7, 14, 15, 16, 30, 31, 32, 62, 63, 64 })
        {
            byte[] input = System.Text.Encoding.ASCII.GetBytes(textMarker + new string('x', offset) + "iNt BLOB REAL");
            int start = textMarker.Length + offset;
            for (int at = start; at < start + 3; at++)
            {
                byte original = input[at];
                for (int candidate = 0; candidate <= byte.MaxValue; candidate++)
                {
                    input[at] = (byte)candidate;
                    Assert.That(SqliteAffinity.FromDeclaration(input), Is.EqualTo(ReferenceAffinity(input)),
                        $"{textMarker}, offset {offset}, byte {at - start}: {candidate:X2}");
                }
                input[at] = original;
            }
            foreach (string suffix in new[] { "", "I", "IN", "IIN", "III", "IInt", "\0INT" })
            {
                byte[] tail = System.Text.Encoding.ASCII.GetBytes(textMarker + new string('x', offset) + suffix);
                Assert.That(SqliteAffinity.FromDeclaration(tail), Is.EqualTo(ReferenceAffinity(tail)), suffix);
            }
        }
    }

    [Test]
    public void MixedStorageClassComparisonMatchesNativeWithoutBoxing()
    {
        using NativeDatabase native = new();
        SqlValue[] values = [SqlValue.Null, SqlValue.FromInteger(-42), SqlValue.FromReal(1.5), SqlValue.FromText("a"), SqlValue.FromText("z"), SqlValue.FromBlob([1, 2, 3]), SqlValue.FromBlob([9, 8, 7])];
        NativeValue[] parameters = [NativeValue.Null, NativeValue.From(-42L), NativeValue.From(1.5), NativeValue.From("a"), NativeValue.From("z"), NativeValue.From(new byte[] { 1, 2, 3 }), NativeValue.From(new byte[] { 9, 8, 7 })];
        for (int left = 0; left < values.Length; left++)
        for (int right = 0; right < values.Length; right++)
        {
            long expected = native.Query("SELECT CASE WHEN ?1 IS ?2 THEN 0 WHEN ?1 IS NULL THEN -1 WHEN ?2 IS NULL THEN 1 WHEN ?1 < ?2 THEN -1 ELSE 1 END", parameters[left], parameters[right]).Rows[0][0].Integer;
            Assert.That(Math.Sign(SqlValue.Compare(values[left], values[right])), Is.EqualTo(expected));
        }
        int sum = 0;
        for (int warmup = 0; warmup < 100; warmup++)
            for (int left = 0; left < values.Length; left++) sum += SqlValue.Compare(values[left], values[(left + 1) % values.Length]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int repeat = 0; repeat < 1000; repeat++)
            for (int left = 0; left < values.Length; left++) sum += SqlValue.Compare(values[left], values[(left + 1) % values.Length]);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(allocated, Is.Zero, "Comparing storage-class ordinals must not box enum values.");
        Assert.That(sum, Is.Not.Zero);
    }

    private static Affinity ReferenceAffinity(ReadOnlySpan<byte> declaration)
    {
        if (declaration.IsEmpty) return Affinity.Blob;
        Affinity affinity = Affinity.Numeric;
        for (int offset = 0; offset < declaration.Length; offset++)
        {
            ReadOnlySpan<byte> tail = declaration[offset..];
            if (ReferenceStartsWith(tail, "int"u8)) return Affinity.Integer;
            if (ReferenceStartsWith(tail, "char"u8) || ReferenceStartsWith(tail, "clob"u8) || ReferenceStartsWith(tail, "text"u8)) affinity = Affinity.Text;
            else if (affinity != Affinity.Text && ReferenceStartsWith(tail, "blob"u8)) affinity = Affinity.Blob;
            else if (affinity == Affinity.Numeric && (ReferenceStartsWith(tail, "real"u8) || ReferenceStartsWith(tail, "floa"u8) || ReferenceStartsWith(tail, "doub"u8))) affinity = Affinity.Real;
        }
        return affinity;
    }

    private static bool ReferenceStartsWith(ReadOnlySpan<byte> input, ReadOnlySpan<byte> lowercase)
    {
        if (input.Length < lowercase.Length) return false;
        for (int offset = 0; offset < lowercase.Length; offset++)
        {
            byte value = input[offset];
            if (value is >= (byte)'A' and <= (byte)'Z') value += 32;
            if (value != lowercase[offset]) return false;
        }
        return true;
    }
}
