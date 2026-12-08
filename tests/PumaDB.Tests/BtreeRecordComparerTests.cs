using System.Buffers.Binary;
using NUnit.Framework;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Tests;

[TestFixture]
public sealed class BtreeRecordComparerTests
{
    [TestCase(false), TestCase(true)]
    public void TwoIntegerKeysCompareEverySuffixWidthAndKeepShortMetadataErrors(bool descending)
    {
        long[] values = [long.MinValue, -(1L << 48), -8388609, -32769, -129, -1, 0, 1, 127, 128,
            32767, 32768, 8388607, 8388608, int.MaxValue, 1L << 40, (1L << 48) - 1, 1L << 48, long.MaxValue];
        foreach (long first in new[] { long.MinValue, -129L, 0L, 1L, 128L, long.MaxValue })
        foreach (long left in values)
        foreach (long right in values)
        {
            byte[] record = RecordCodec.Encode([SqlValue.FromInteger(first), SqlValue.FromInteger(left)]);
            SqlValue[] key = [SqlValue.FromInteger(first), SqlValue.FromInteger(right)];
            KeyField[] fields = [new(BuiltinCollation.Binary, !descending), new(BuiltinCollation.NoCase, descending, true)];
            BtreeRecordComparer.ValidateRecord(record);
            int expected = left.CompareTo(right) * (descending ? -1 : 1);
            foreach (bool skip in new[] { false, true })
            foreach (bool prefix in new[] { false, true })
                Assert.That(BtreeRecordComparer.CompareValidatedValues(record, key, fields, TextEncoding.Utf8,
                    prefix, skip), Is.EqualTo(expected));
            Assert.That(BtreeRecordComparer.CompareValidatedValues(record, key, fields.AsSpan(0, 1), TextEncoding.Utf8,
                false, true), Is.EqualTo(left.CompareTo(right)));
            Assert.Throws<ArgumentException>(() => BtreeRecordComparer.CompareValidatedValues(record, key,
                fields.AsSpan(0, 1), TextEncoding.Utf8, true, true));
        }
    }

    [Test]
    public void WideFirstIntegerLoadIgnoresFollowingCellsAndRespectsPageEnds()
    {
        long[] values = [long.MinValue, -(1L << 48), -8388609, -32769, -129, -1, 0, 1, 127, 128,
            32767, 32768, 8388607, 8388608, int.MaxValue, 1L << 40, (1L << 48) - 1, 1L << 48, long.MaxValue];
        foreach (long left in values)
        {
            byte[] record = RecordCodec.Encode([SqlValue.FromInteger(left)]);
            foreach (int following in new[] { 0, 1, 7, 8, 19 })
            {
                byte[] pageEnd = new byte[record.Length + following];
                pageEnd.AsSpan().Fill(0xed); record.CopyTo(pageEnd, 0);
                foreach (long right in values)
                {
                    bool integer = BtreeRecordComparer.TryCompareFirstInteger(pageEnd, right, out int compared);
                    Assert.That(integer, Is.True);
                    Assert.That(compared, Is.EqualTo(left.CompareTo(right)), $"{left}/{right}, following {following}");
                }
            }
        }
        foreach (SqlValue value in new[] { SqlValue.Null, SqlValue.FromReal(2.5), SqlValue.FromText("data"), SqlValue.FromBlob([1, 2]) })
            Assert.That(BtreeRecordComparer.TryCompareFirstInteger(RecordCodec.Encode([value]), 0, out _), Is.False);
    }

    [Test]
    public void EqualFirstIntegerContinuesWithSuffixCollationNullOrderAndKeyLength()
    {
        SqlValue[] suffixes = [SqlValue.Null, SqlValue.FromInteger(-1), SqlValue.FromInteger(long.MaxValue),
            SqlValue.FromReal(2.5), SqlValue.FromText("Alpha"), SqlValue.FromText("ALPHA "), SqlValue.FromBlob([255])];
        foreach (long first in new[] { long.MinValue, 0L, 1L, 128L, long.MaxValue })
        foreach (SqlValue left in suffixes)
        foreach (SqlValue right in suffixes)
        foreach (bool descending in new[] { false, true })
        {
            SqlValue[] stored = [SqlValue.FromInteger(first), left, SqlValue.FromInteger(17)];
            SqlValue[] key = [SqlValue.FromInteger(first), right, SqlValue.FromInteger(19)];
            KeyField[] fields = [new(BuiltinCollation.Binary, !descending), new(BuiltinCollation.RTrim, descending, true), default];
            byte[] record = RecordCodec.Encode(stored);
            for (int length = 1; length <= key.Length; length++)
            foreach (bool prefix in new[] { false, true })
            {
                int expected = prefix ? BtreeRecordComparer.ComparePrefix(record, key.AsSpan(0, length), fields, TextEncoding.Utf8) :
                    BtreeRecordComparer.CompareKey(record, key.AsSpan(0, length), fields, TextEncoding.Utf8);
                Assert.That(BtreeRecordComparer.CompareValidatedValues(record, key.AsSpan(0, length), fields,
                    TextEncoding.Utf8, prefix, firstIntegerEqual: true), Is.EqualTo(expected));
            }
        }
    }

    [TestCase(TextEncoding.Utf8), TestCase(TextEncoding.Utf16LittleEndian), TestCase(TextEncoding.Utf16BigEndian)]
    public void SerializedComparisonsMatchOwnedDecodeAcrossTypesCollationsAndEncodings(TextEncoding encoding)
    {
        SqlValue[] values =
        [
            SqlValue.Null, SqlValue.FromInteger(long.MinValue), SqlValue.FromInteger(-129),
            SqlValue.FromInteger(-1), SqlValue.FromInteger(0), SqlValue.FromInteger(1),
            SqlValue.FromInteger(127), SqlValue.FromInteger(32768), SqlValue.FromInteger(8388608),
            SqlValue.FromInteger(1L << 48), SqlValue.FromInteger(9007199254740993), SqlValue.FromInteger(long.MaxValue),
            SqlValue.FromReal(double.NegativeInfinity), SqlValue.FromReal(-1.5), SqlValue.FromReal(1),
            SqlValue.FromReal(9007199254740992), SqlValue.FromReal(9223372036854775808.0), SqlValue.FromReal(double.PositiveInfinity),
            SqlValue.FromText(""), SqlValue.FromText("Alpha"), SqlValue.FromText("ALPHA "),
            SqlValue.FromText("a\0Z"), SqlValue.FromText("λ日"),
            SqlValue.FromText([0x61, 0, 0xff, 0x80, 0xc0, 0x20], stripBom: false),
            SqlValue.FromText([0x61, 0, 0x20], TextEncoding.Utf16LittleEndian, stripBom: false),
            SqlValue.FromBlob([]), SqlValue.FromBlob([0, 1, 255]),
        ];
        byte[][] records = values.Select((value, index) => RecordCodec.Encode([value, SqlValue.FromInteger(index)], encoding)).ToArray();
        SqlValue[][] decoded = records.Select(record => RecordCodec.Decode(record, encoding)).ToArray();
        KeyField[] cases =
        [
            new(BuiltinCollation.Binary), new(BuiltinCollation.NoCase), new(BuiltinCollation.RTrim),
            new(BuiltinCollation.Binary, true, true), new(BuiltinCollation.NoCase, false, true), new(BuiltinCollation.RTrim, true),
        ];
        foreach (KeyField field in cases)
        {
            KeyField[] shortFields = [field], expandedFields = [field, default];
            for (int left = 0; left < values.Length; left++)
            for (int right = 0; right < values.Length; right++)
            {
                int expected = Math.Sign(RecordCodec.Compare(decoded[left], decoded[right], expandedFields, encoding));
                Assert.That(BtreeRecordComparer.Compare(records[left], records[right], shortFields, encoding),
                    Is.EqualTo(expected), $"{encoding}, {field}, full {left}/{right}");
                Assert.That(BtreeRecordComparer.CompareKey(records[left], decoded[right], shortFields, encoding),
                    Is.EqualTo(expected), $"{encoding}, {field}, unpacked {left}/{right}");
                BtreeRecordComparer.ValidateRecord(records[left]);
                Assert.That(BtreeRecordComparer.CompareValidatedValues(records[left], decoded[right], shortFields, encoding, false), Is.EqualTo(expected));
                SqlValue[] prefix = [values[right]];
                expected = Math.Sign(RecordCodec.Compare(decoded[left].AsSpan(0, 1), prefix, shortFields, encoding));
                Assert.That(BtreeRecordComparer.ComparePrefix(records[left], prefix, shortFields, encoding),
                    Is.EqualTo(expected), $"{encoding}, {field}, prefix {left}/{right}");
                Assert.That(BtreeRecordComparer.CompareValidatedValues(records[left], prefix, shortFields, encoding, true), Is.EqualTo(expected));
            }
        }
    }

    [Test]
    public void SerializedNanUsesNullOrderingIncludingBigNullAndDescending()
    {
        byte[] nan = new byte[10]; nan[0] = 2; nan[1] = 7;
        BinaryPrimitives.WriteUInt64BigEndian(nan.AsSpan(2), 0x7ff8000000000123);
        foreach (SqlValue right in new[] { SqlValue.Null, SqlValue.FromInteger(0), SqlValue.FromText("x"), SqlValue.FromBlob([1]) })
        foreach (bool bigNull in new[] { false, true })
        foreach (bool descending in new[] { false, true })
        {
            KeyField[] fields = [new(BuiltinCollation.Binary, descending, bigNull)];
            byte[] record = RecordCodec.Encode([right]);
            int expected = Math.Sign(RecordCodec.Compare(RecordCodec.Decode(nan), [right], fields));
            Assert.That(BtreeRecordComparer.Compare(nan, record, fields, TextEncoding.Utf8), Is.EqualTo(expected));
            Assert.That(BtreeRecordComparer.ComparePrefix(nan, [right], fields, TextEncoding.Utf8), Is.EqualTo(expected));
            Assert.That(BtreeRecordComparer.CompareKey(nan, [right], fields, TextEncoding.Utf8), Is.EqualTo(expected));
        }
    }

    [Test]
    public void CompleteValidationRejectsCorruptTrailingFieldsBeforeAnEarlierDifference()
    {
        byte[][] invalid =
        [
            [], [0, 0], [2], [2, 0x80], [3, 8, 10], [3, 8, 11],
            [3, 8, 1], [2, 8, 99], [3, 8, 127],
        ];
        byte[] right = RecordCodec.Encode([SqlValue.FromInteger(99)]);
        foreach (byte[] record in invalid)
        {
            ResultCode code = Assert.Throws<EngineException>(() => RecordCodec.Decode(record))!.Code;
            Assert.That(Assert.Throws<EngineException>(() => BtreeRecordComparer.Compare(record, right, [], TextEncoding.Utf8))!.Code, Is.EqualTo(code));
            Assert.That(Assert.Throws<EngineException>(() => BtreeRecordComparer.ComparePrefix(record, [SqlValue.FromInteger(99)], [], TextEncoding.Utf8))!.Code, Is.EqualTo(code));
            Assert.That(Assert.Throws<EngineException>(() => BtreeRecordComparer.CompareKey(record, [SqlValue.FromInteger(99)], [], TextEncoding.Utf8))!.Code, Is.EqualTo(code));
        }
        // Header limits are checked before decoding even a reserved first type.
        byte[] tooWide = new byte[2003];
        int start = SqliteVarint.Write(tooWide, (ulong)tooWide.Length);
        tooWide[start] = 10;
        Assert.That(Assert.Throws<EngineException>(() => RecordCodec.Decode(tooWide))!.Code, Is.EqualTo(ResultCode.TooBig));
        Assert.That(Assert.Throws<EngineException>(() => BtreeRecordComparer.Compare(tooWide, right, [], TextEncoding.Utf8))!.Code, Is.EqualTo(ResultCode.TooBig));
    }

    [Test]
    public void FullAndPrefixComparisonKeepTheirDifferentShortMetadataContracts()
    {
        byte[] left = RecordCodec.Encode([SqlValue.FromText("same"), SqlValue.FromInteger(1)]);
        byte[] right = RecordCodec.Encode([SqlValue.FromText("same"), SqlValue.FromInteger(2)]);
        KeyField[] fields = [new(BuiltinCollation.NoCase)];
        Assert.That(BtreeRecordComparer.Compare(left, right, fields, TextEncoding.Utf8), Is.EqualTo(-1));
        Assert.Throws<ArgumentException>(() => BtreeRecordComparer.ComparePrefix(left, RecordCodec.Decode(right), fields, TextEncoding.Utf8));
        Assert.That(BtreeRecordComparer.ComparePrefix(left, [], fields, TextEncoding.Utf8), Is.Zero);
        Assert.That(BtreeRecordComparer.ComparePrefix(left, [SqlValue.FromText("same")], fields, TextEncoding.Utf8), Is.Zero);
    }

    [Test]
    public void LocalIntegerAndUtf8TextComparisonsAllocateNoOwnedValues()
    {
        byte[] left = RecordCodec.Encode([SqlValue.FromInteger(7), SqlValue.FromText("Alpha"), SqlValue.FromBlob([1, 2, 3])]);
        byte[] right = RecordCodec.Encode([SqlValue.FromInteger(7), SqlValue.FromText("alpha"), SqlValue.FromBlob([1, 2, 3])]);
        SqlValue[] prefix = RecordCodec.Decode(right);
        KeyField[] fields = [default, new(BuiltinCollation.NoCase), default];
        for (int i = 0; i < 100; i++)
        {
            BtreeRecordComparer.Compare(left, right, fields, TextEncoding.Utf8);
            BtreeRecordComparer.ComparePrefix(left, prefix, fields, TextEncoding.Utf8);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        int compared = 0;
        for (int i = 0; i < 1000; i++)
        {
            compared |= BtreeRecordComparer.Compare(left, right, fields, TextEncoding.Utf8);
            compared |= BtreeRecordComparer.ComparePrefix(left, prefix, fields, TextEncoding.Utf8);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.That(compared, Is.Zero);
        Assert.That(allocated, Is.Zero);
    }
}
