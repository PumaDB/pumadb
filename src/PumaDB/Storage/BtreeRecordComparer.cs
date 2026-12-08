using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

// B-tree comparisons consume serialized keys synchronously. Validate the entire
// record before comparing, while keeping payload bytes borrowed from the caller.
// Public record/value APIs continue to return owned storage.
internal static class BtreeRecordComparer
{
    internal static void ValidateRecord(ReadOnlySpan<byte> record) => _ = Validate(record);

    // vdbeRecordCompareInt loads an integer plus padding and shifts away the
    // unused low bytes. A proven local cell may instead borrow the rest of its
    // resident page. Never read past that page; its last cell uses exact widths.
    // Equality continues at the suffix; noninteger types use the full comparator.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool TryCompareFirstInteger(ReadOnlySpan<byte> cellToPageEnd, long value, out int compared)
    {
        int header = cellToPageEnd[0];
        if (header is > 1 and < 128)
        {
            int type = cellToPageEnd[1];
            long left;
            if ((uint)(type - 1) <= 5)
            {
                ReadOnlySpan<byte> body = cellToPageEnd[header..];
                if (body.Length >= 8)
                {
                    ReadOnlySpan<byte> shifts = [0, 56, 48, 40, 32, 16, 0];
                    left = BinaryPrimitives.ReadInt64BigEndian(body) >> shifts[type];
                }
                else left = Integer((uint)type, body);
            }
            else if (type is 8 or 9) left = type - 8;
            else { compared = 0; return false; }
            compared = left.CompareTo(value); return true;
        }
        compared = 0; return false;
    }

    // Only for local records whose complete format is already proven for this
    // resident page version. Public/overflow comparisons retain full validation.
    internal static int CompareValidatedValues(ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> values,
        ReadOnlySpan<KeyField> fields, TextEncoding encoding, bool prefixOnly, bool firstIntegerEqual = false)
    {
        if (prefixOnly && !fields.IsEmpty && fields.Length < values.Length)
            return CompareValues(record, values, fields, encoding, prefixOnly);
        int header = record[0], serial = 1, column = 0, skippedBytes = 0;
        // vdbeRecordCompareInt specializes the first integer field, which
        // usually decides a B-tree binary-search comparison. Keep reads within
        // the validated record rather than relying on native allocator padding.
        if (firstIntegerEqual || header is > 1 and < 128 && !values.IsEmpty && values[0].Type == StorageClass.Integer && IsInteger(record[1]))
        {
            if (!firstIntegerEqual)
            {
                int compared = Integer(record[1], record[header..]).CompareTo(values[0].Integer);
                if (compared != 0) return !fields.IsEmpty && fields[0].Descending ? -compared : compared;
            }
            if (values.Length == 1) return prefixOnly || header == 2 ? 0 : 1;
            // vdbeRecordCompareWithSkip does not decode the equal first integer
            // again while comparing the suffix (usually the rowid).
            column = 1; serial = 2; skippedBytes = RecordCodec.SerialLength(record[1]);
        }
        if (header >= 128) header = checked((int)SqliteVarint.Read(record, out serial));
        var reader = new Reader(record, new(serial, header, 0), skippedBytes);
        for (; column < values.Length; column++)
        {
            if (!reader.HasNext) return -1;
            reader.Read(out ulong type, out ReadOnlySpan<byte> bytes);
            int compared = CompareField(type, bytes, values[column], column < fields.Length ? fields[column] : default, encoding);
            if (compared != 0) return compared;
        }
        return prefixOnly || !reader.HasNext ? 0 : 1;
    }
    internal static int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        ReadOnlySpan<KeyField> fields, TextEncoding encoding)
    {
        SqliteText.Validate(encoding);
        RecordInfo a = Validate(left), b = Validate(right);
        var leftReader = new Reader(left, a);
        var rightReader = new Reader(right, b);
        int count = Math.Min(a.Count, b.Count);
        for (int column = 0; column < count; column++)
        {
            leftReader.Read(out ulong leftType, out ReadOnlySpan<byte> leftBytes);
            rightReader.Read(out ulong rightType, out ReadOnlySpan<byte> rightBytes);
            KeyField field = column < fields.Length ? fields[column] : default;
            int compared = CompareField(leftType, leftBytes, rightType, rightBytes, field, encoding);
            if (compared != 0) return compared;
        }
        return a.Count.CompareTo(b.Count);
    }

    // Both records have complete resident-layout or caller-owned validation
    // proofs. Preserve field semantics while avoiding repeated whole headers.
    internal static int CompareValidatedRecords(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        ReadOnlySpan<KeyField> fields, TextEncoding encoding)
    {
        int ah=(int)SqliteVarint.Read(left,out int a),bh=(int)SqliteVarint.Read(right,out int b);
        var x=new Reader(left,new(a,ah,0));var y=new Reader(right,new(b,bh,0));int column=0;
        while(x.HasNext && y.HasNext)
        {
            x.Read(out ulong xt,out var xb);y.Read(out ulong yt,out var yb);
            int compared=CompareField(xt,xb,yt,yb,column<fields.Length?fields[column]:default,encoding);
            if(compared!=0)return compared;column++;
        }
        return x.HasNext?1:y.HasNext?-1:0;
    }

    internal static int ComparePrefix(ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> prefix,
        ReadOnlySpan<KeyField> fields, TextEncoding encoding)
        => CompareValues(record, prefix, fields, encoding, prefixOnly: true);

    internal static int CompareKey(ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> key,
        ReadOnlySpan<KeyField> fields, TextEncoding encoding)
        => CompareValues(record, key, fields, encoding, prefixOnly: false);

    private static int CompareValues(ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> prefix,
        ReadOnlySpan<KeyField> fields, TextEncoding encoding, bool prefixOnly)
    {
        SqliteText.Validate(encoding);
        RecordInfo info = Validate(record);
        int count = Math.Min(info.Count, prefix.Length);
        // SeekIndex historically requires complete nonempty prefix metadata;
        // full CompareRecords instead defaults unspecified trailing fields.
        if (prefixOnly && !fields.IsEmpty && fields.Length < count)
            throw new ArgumentException("Missing key-field metadata.", nameof(fields));
        var reader = new Reader(record, info);
        for (int column = 0; column < count; column++)
        {
            reader.Read(out ulong type, out ReadOnlySpan<byte> bytes);
            KeyField field = column < fields.Length ? fields[column] : default;
            int compared = CompareField(type, bytes, prefix[column], field, encoding);
            if (compared != 0) return compared;
        }
        return (prefixOnly ? count : info.Count).CompareTo(prefix.Length);
    }

    private readonly record struct RecordInfo(int SerialStart, int Header, int Count);

    private static RecordInfo Validate(ReadOnlySpan<byte> record)
    {
        // Validate ordinary records in one header pass. On malformed input use
        // the ordered validator so header/column-limit errors still precede
        // payload errors, matching the public decoder's error contract.
        if (record.Length > 1_000_000_000) return ValidateSlow(record);
        ulong length = SqliteVarint.Read(record, out int at);
        if (length < (ulong)at || length > (ulong)record.Length) return ValidateSlow(record);
        int start = at, header = (int)length, body = header, count = 0;
        while (at < header)
        {
            if (count == 2000) return ValidateSlow(record);
            ulong type = ReadSerial(record, ref at, header);
            if (type is 10 or 11 || type >= 12 && (type - 12) / 2 > DatabaseConstants.MaximumAllocationSize)
                return ValidateSlow(record);
            int size = RecordCodec.SerialLength(type);
            if (size > record.Length - body) return ValidateSlow(record);
            body += size; count++;
        }
        if (body != record.Length) return ValidateSlow(record);
        return new(start, header, count);
    }

    private static RecordInfo ValidateSlow(ReadOnlySpan<byte> record)
    {
        if (record.Length > 1_000_000_000)
            throw new EngineException(ResultCode.TooBig, "Record exceeds the configured byte limit.");
        ulong headerLength = SqliteVarint.Read(record, out int at);
        if (headerLength < (ulong)at || headerLength > (ulong)record.Length)
            throw EngineException.CorruptStorage("Invalid record header length.");
        int start = at, header = (int)headerLength, count = 0;
        while (at < header)
        {
            if (count == 2000)
                throw new EngineException(ResultCode.TooBig, "Record exceeds the configured column limit.");
            ReadSerial(record, ref at, header);
            count++;
        }
        // Match Decode's header-before-body validation order, including its
        // column-limit and malformed-header errors, without storing serials.
        int body = header;
        for (at = start; at < header;)
        {
            ulong type = ReadSerial(record, ref at, header);
            int size = RecordCodec.SerialLength(type);
            if (size > record.Length - body)
                throw EngineException.CorruptStorage("Truncated record payload.");
            body += size;
        }
        if (body != record.Length)
            throw EngineException.CorruptStorage("Record contains unclaimed payload bytes.");
        return new(start, header, count);
    }

    private static ulong ReadSerial(ReadOnlySpan<byte> record, ref int at, int header)
    {
        ulong type = record[at];
        if (type < 128) at++;
        else { type = SqliteVarint.Read(record[at..header], out int used); at += used; }
        return type;
    }

    private ref struct Reader(ReadOnlySpan<byte> record, RecordInfo info, int skippedBytes = 0)
    {
        private readonly ReadOnlySpan<byte> _record = record;
        private readonly int _header = info.Header;
        private int _serial = info.SerialStart;
        private int _body = info.Header + skippedBytes;
        internal readonly bool HasNext => _serial < _header;

        internal void Read(out ulong type, out ReadOnlySpan<byte> bytes)
        {
            type = ReadSerial(_record, ref _serial, _header);
            int length = RecordCodec.SerialLength(type);
            bytes = _record.Slice(_body, length);
            _body += length;
        }
    }

    private static int CompareField(ulong leftType, ReadOnlySpan<byte> left, ulong rightType,
        ReadOnlySpan<byte> right, KeyField field, TextEncoding encoding)
    {
        if (IsInteger(leftType) && IsInteger(rightType))
        {
            int integerOrder = Integer(leftType, left).CompareTo(Integer(rightType, right));
            return field.Descending ? -integerOrder : integerOrder;
        }
        bool leftData = leftType >= 12, rightData = rightType >= 12;
        if (!leftData && !rightData)
        {
            SqlValue a = Scalar(leftType, left), b = Scalar(rightType, right);
            return Order(SqlValue.Compare(a, b), a.Type == StorageClass.Null, b.Type == StorageClass.Null, field);
        }
        if (!leftData)
            return Order(-1, Scalar(leftType, left).Type == StorageClass.Null, false, field);
        if (!rightData)
            return Order(1, false, Scalar(rightType, right).Type == StorageClass.Null, field);
        bool leftText = (leftType & 1) != 0, rightText = (rightType & 1) != 0;
        int compared = leftText != rightText ? (leftText ? -1 : 1) : leftText
            ? CompareText(left, right, field.Collation, encoding)
            : left.SequenceCompareTo(right);
        return Order(compared, false, false, field);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int CompareField(ulong type, ReadOnlySpan<byte> bytes, in SqlValue right,
        KeyField field, TextEncoding encoding)
    {
        // vdbeRecordDecodeInt / sqlite3VdbeRecordCompareWithSkip compare integer
        // fields directly rather than constructing temporary Mem/SqlValue cells.
        if (right.Type == StorageClass.Integer && IsInteger(type))
        {
            int integerOrder = Integer(type, bytes).CompareTo(right.Integer);
            return field.Descending ? -integerOrder : integerOrder;
        }
        return CompareNonIntegerField(type, bytes, in right, field, encoding);
    }
    private static int CompareNonIntegerField(ulong type, ReadOnlySpan<byte> bytes, in SqlValue right,
        KeyField field, TextEncoding encoding)
    {
        if (type < 12)
        {
            SqlValue left = Scalar(type, bytes);
            return Order(SqlValue.Compare(left, right, field.Collation, encoding),
                left.Type == StorageClass.Null, right.Type == StorageClass.Null, field);
        }
        bool text = (type & 1) != 0;
        StorageClass leftClass = text ? StorageClass.Text : StorageClass.Blob;
        if (right.Type != leftClass)
            return Order(((byte)leftClass).CompareTo((byte)right.Type), false, right.Type == StorageClass.Null, field);
        int compared;
        if (text)
        {
            TextEncoding comparisonEncoding = field.Collation == BuiltinCollation.Binary ? encoding : TextEncoding.Utf8;
            if (encoding != comparisonEncoding) bytes = SqliteText.ConvertOwned(bytes, encoding, comparisonEncoding).Span;
            compared = SqliteText.Compare(bytes, right.Reencode(comparisonEncoding).Bytes, field.Collation);
        }
        else compared = bytes.SequenceCompareTo(right.Bytes);
        return Order(compared, false, false, field);
    }

    private static int CompareText(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right,
        BuiltinCollation collation, TextEncoding encoding)
    {
        if (collation != BuiltinCollation.Binary && encoding != TextEncoding.Utf8)
        {
            left = SqliteText.ConvertOwned(left, encoding, TextEncoding.Utf8).Span;
            right = SqliteText.ConvertOwned(right, encoding, TextEncoding.Utf8).Span;
        }
        return SqliteText.Compare(left, right, collation);
    }

    private static int Order(int compared, bool leftNull, bool rightNull, KeyField field)
    {
        compared = Math.Sign(compared);
        if (field.BigNull && (leftNull || rightNull)) compared = -compared;
        return field.Descending ? -compared : compared;
    }

    private static bool IsInteger(ulong type) => type is >= 1 and <= 6 or 8 or 9;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long Integer(ulong type, ReadOnlySpan<byte> bytes) => type switch
    {
        1 => (sbyte)bytes[0],
        2 => BinaryPrimitives.ReadInt16BigEndian(bytes),
        3 => ((long)(sbyte)bytes[0] << 16) | BinaryPrimitives.ReadUInt16BigEndian(bytes[1..]),
        4 => BinaryPrimitives.ReadInt32BigEndian(bytes),
        5 => ((long)BinaryPrimitives.ReadInt16BigEndian(bytes) << 32) | BinaryPrimitives.ReadUInt32BigEndian(bytes[2..]),
        6 => BinaryPrimitives.ReadInt64BigEndian(bytes),
        _ => (long)type - 8,
    };

    private static SqlValue Scalar(ulong type, ReadOnlySpan<byte> bytes) => type switch
    {
        0 => SqlValue.Null,
        1 => SqlValue.FromInteger((sbyte)bytes[0]),
        2 => SqlValue.FromInteger(BinaryPrimitives.ReadInt16BigEndian(bytes)),
        3 => SqlValue.FromInteger(((long)(sbyte)bytes[0] << 16) | BinaryPrimitives.ReadUInt16BigEndian(bytes[1..])),
        4 => SqlValue.FromInteger(BinaryPrimitives.ReadInt32BigEndian(bytes)),
        5 => SqlValue.FromInteger(((long)BinaryPrimitives.ReadInt16BigEndian(bytes) << 32) | BinaryPrimitives.ReadUInt32BigEndian(bytes[2..])),
        6 => SqlValue.FromInteger(BinaryPrimitives.ReadInt64BigEndian(bytes)),
        7 => SqlValue.FromReal(BitConverter.UInt64BitsToDouble(BinaryPrimitives.ReadUInt64BigEndian(bytes))),
        8 or 9 => SqlValue.FromInteger((long)type - 8),
        _ => throw EngineException.CorruptStorage("Reserved record serial type."),
    };
}
