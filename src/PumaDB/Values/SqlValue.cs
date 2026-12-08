using System.Buffers;
using System.Buffers.Text;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using PumaDB.Core;

namespace PumaDB.Values;

public enum StorageClass : byte { Null, Integer, Real, Text, Blob }
public enum Affinity : byte { Blob, Text, Numeric, Integer, Real }
[Flags]
public enum ValueFlags : byte { None = 0, Owned = 1, Borrowed = 2, HasSubtype = 4, FromBind = 8, NoChange = 16 }

/// <summary>Unboxed immutable SQL cell. Owned bytes are copied on input. Borrowed memory's
/// owner must keep it alive and unchanged until all derived cells have been consumed.</summary>
public readonly struct SqlValue
{
    // SQLite Mem.u shares integer and real storage. A single numeric slot keeps
    // managed registers at 32 bytes without overlapping any GC-tracked fields.
    private readonly long number;
    private long integer => number;
    private double real => BitConverter.Int64BitsToDouble(number);
    private readonly ReadOnlyMemory<byte> bytes;
    private SqlValue(StorageClass type, long integer = 0, double real = 0, ReadOnlyMemory<byte> bytes = default,
        TextEncoding encoding = TextEncoding.Utf8, ValueFlags flags = ValueFlags.None, byte subtype = 0)
    { Type = type; number = type == StorageClass.Real ? BitConverter.DoubleToInt64Bits(real) : integer; this.bytes = bytes; Encoding = encoding; Flags = flags; Subtype = subtype; }
    public StorageClass Type { get; }
    public TextEncoding Encoding { get; }
    public ValueFlags Flags { get; }
    public byte Subtype { get; }
    public int ByteLength => bytes.Length;
    public ReadOnlySpan<byte> Bytes => bytes.Span;
    internal ReadOnlyMemory<byte> ByteMemory => bytes;
    internal static SqlValue FromOwnedMemory(StorageClass type, ReadOnlyMemory<byte> memory) => new(type, bytes:memory, flags:ValueFlags.Owned);
    public long Integer
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Type == StorageClass.Integer ? integer : throw new InvalidOperationException("Not an INTEGER cell.");
    }
    public double Real
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Type == StorageClass.Real ? real : throw new InvalidOperationException("Not a REAL cell.");
    }
    // Internal callers must have established INTEGER/REAL from Type or the
    // record serial type. Public accessors retain their checked contract.
    internal long NumericBits
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => number;
    }
    public static SqlValue Null => default;
    public bool FromBind => (Flags & ValueFlags.FromBind) != 0;
    public bool NoChange => (Flags & ValueFlags.NoChange) != 0;
    public static SqlValue FromObject<T>(T value) where T : class
        => new(StorageClass.Null, bytes: new ObjectOwner<T>(value).Memory, flags: ValueFlags.Owned);
    public T? GetObject<T>() where T : class
        => Type == StorageClass.Null && MemoryMarshal.TryGetMemoryManager<byte, ObjectOwner<T>>(bytes, out var owner) ? owner.Value : null;
    private sealed class ObjectOwner<T>(T value) : MemoryManager<byte> where T : class
    {
        internal T Value { get; } = value;
        public override Span<byte> GetSpan() => [];
        public override MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException("Managed associations have no native pointer.");
        public override void Unpin() { }
        protected override void Dispose(bool disposing) { }
    }
    internal SqlValue WithFromBind() => new(Type, integer, real, bytes, Encoding, Flags | ValueFlags.FromBind, Subtype);
    internal SqlValue WithNoChange() => new(Type, integer, real, bytes, Encoding, Flags | ValueFlags.NoChange, Subtype);
    public SqlValue WithNumericType() => NumericAffinity();
    // Small VM frames otherwise pay one runtime Array.Clear call per array on
    // every reset. Direct null stores also clear their GC references and tags;
    // wide frames retain the runtime's bulk implementation.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ClearRegisters(SqlValue[] values)
    {
        if (values.Length > 16) { Array.Clear(values); return; }
        for (int i = 0; i < values.Length; i++) values[i] = default;
    }
    public static SqlValue FromInteger(long value) => new(StorageClass.Integer, integer: value);
    internal static SqlValue FromBoundInteger(long value) => new(StorageClass.Integer, integer:value,flags:ValueFlags.FromBind);
    internal static SqlValue FromBoundReal(double value) => double.IsNaN(value)?Null.WithFromBind():new(StorageClass.Real,real:value,flags:ValueFlags.FromBind);
    public static SqlValue FromReal(double value) => double.IsNaN(value) ? Null : new(StorageClass.Real, real: value);
    public static SqlValue FromText(string value) => new(StorageClass.Text,
        bytes: System.Text.Encoding.UTF8.GetBytes(value), flags: ValueFlags.Owned);
    public static SqlValue FromText(ReadOnlySpan<byte> value, TextEncoding encoding = TextEncoding.Utf8, bool stripBom = true)
    {
        SqliteText.Validate(encoding);
        if (stripBom && encoding != TextEncoding.Utf8 && value.Length >= 2)
        {
            if (value[0] == 0xff && value[1] == 0xfe) { encoding = TextEncoding.Utf16LittleEndian; value = value[2..]; }
            else if (value[0] == 0xfe && value[1] == 0xff) { encoding = TextEncoding.Utf16BigEndian; value = value[2..]; }
        }
        return new(StorageClass.Text, bytes: value.ToArray(), encoding: encoding, flags: ValueFlags.Owned);
    }
    public static SqlValue FromBlob(ReadOnlySpan<byte> value) => new(StorageClass.Blob, bytes: value.ToArray(), flags: ValueFlags.Owned);
    /// <summary>Transfers an engine-created byte array into an immutable TEXT/BLOB
    /// cell. The caller must never mutate or expose mutable access to the array
    /// after this call. Public inputs must use the copying factories instead.</summary>
    internal static SqlValue FromOwnedBytes(StorageClass type, byte[] value, TextEncoding encoding = TextEncoding.Utf8)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (type is not (StorageClass.Text or StorageClass.Blob)) throw new ArgumentOutOfRangeException(nameof(type));
        SqliteText.Validate(encoding);
        return new(type, bytes: value, encoding: encoding, flags: ValueFlags.Owned);
    }
    public static SqlValue BorrowText(ReadOnlyMemory<byte> value, TextEncoding encoding = TextEncoding.Utf8)
    {
        SqliteText.Validate(encoding);
        return new(StorageClass.Text, bytes: value, encoding: encoding, flags: ValueFlags.Borrowed);
    }
    public static SqlValue BorrowBlob(ReadOnlyMemory<byte> value) => new(StorageClass.Blob, bytes: value, flags: ValueFlags.Borrowed);
    public SqlValue WithMetadata(byte subtype, bool fromBind = false, bool noChange = false) => new(Type, integer, real, bytes, Encoding,
        (Flags & (ValueFlags.Owned | ValueFlags.Borrowed)) | ValueFlags.HasSubtype | (fromBind ? ValueFlags.FromBind : 0) | (noChange ? ValueFlags.NoChange : 0), subtype);
    internal SqlValue WithoutSubtype() => Subtype==0?this:new(Type,integer,real,bytes,Encoding,Flags & ~ValueFlags.HasSubtype);
    public SqlValue OwnedCopy() => Type is StorageClass.Text or StorageClass.Blob && (Flags & ValueFlags.Owned) == 0
        ? new(Type, bytes: bytes.ToArray(), encoding: Encoding, flags: (Flags & ~ValueFlags.Borrowed) | ValueFlags.Owned, subtype: Subtype) : this;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SqlValue Reencode(TextEncoding encoding) => Type == StorageClass.Text && Encoding != encoding
        ? new(Type, bytes: SqliteText.ConvertOwned(Bytes, Encoding, encoding), encoding: encoding,
            flags: (Flags & ~ValueFlags.Borrowed) | ValueFlags.Owned, subtype: Subtype) : this;
    public long ToInteger() => Type switch
    {
        StorageClass.Integer => integer,
        StorageClass.Real => IntegerArithmetic.RealToInteger(real),
        StorageClass.Text or StorageClass.Blob => SqliteNumeric.ParseInteger(Utf8().Span, out _, out _),
        _ => 0
    };
    public double ToReal()
    {
        if (Type == StorageClass.Integer) return integer;
        if (Type == StorageClass.Real) return real;
        if (Type == StorageClass.Null) return 0;
        ParseRealNumber(out double value);
        return value;
    }
    private int ParseRealNumber(out double value)
    {
        if (Encoding is TextEncoding.Utf8 or 0 || Type == StorageClass.Blob)
            return SqliteNumeric.ParseReal(Bytes, out value);
        return ParseRealNumberUtf16(out value);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    [SkipLocalsInit]
    private int ParseRealNumberUtf16(out double value)
    {
        // vdbemem.c sqlite3MemRealValueRCSlowPath copies UTF-16 ASCII bytes and
        // returns -100 on a non-zero high byte. This status affects NUMERIC arithmetic.
        int length = bytes.Length / 2;
        const int stackBytes = 256;
        byte[]? rented = length > stackBytes ? ArrayPool<byte>.Shared.Rent(length) : null;
        Span<byte> ascii = rented == null ? stackalloc byte[stackBytes] : rented.AsSpan(0, length);
        try
        {
            int low = Encoding == TextEncoding.Utf16LittleEndian ? 0 : 1;
            int count = 0;
            ReadOnlySpan<byte> text = Bytes;
            if (Vector128.IsHardwareAccelerated)
            {
                while (length - count >= 8)
                {
                    Vector128<ushort> chars = Unsafe.ReadUnaligned<Vector128<ushort>>(ref Unsafe.Add(ref MemoryMarshal.GetReference(text), count * 2));
                    if ((low == 0) != BitConverter.IsLittleEndian)
                        chars = Vector128.ShiftLeft(chars, 8) | Vector128.ShiftRightLogical(chars, 8);
                    if ((chars & Vector128.Create((ushort)0xff00)) != Vector128<ushort>.Zero) break;
                    ulong narrowed = Vector128.Narrow(chars, Vector128<ushort>.Zero).AsUInt64().GetElement(0);
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref MemoryMarshal.GetReference(ascii), count), narrowed);
                    count += 8;
                }
            }
            for (; count < length; count++)
            {
                if (text[count * 2 + (low ^ 1)] != 0) break;
                ascii[count] = text[count * 2 + low];
            }
            int status = SqliteNumeric.ParseReal(ascii[..count], out value);
            return count < length ? -100 : status;
        }
        finally { if (rented != null) ArrayPool<byte>.Shared.Return(rented); }
    }
    private ReadOnlyMemory<byte> Utf8() => Encoding is TextEncoding.Utf8 or 0 || Type == StorageClass.Blob
        ? bytes : SqliteText.ConvertOwned(Bytes, Encoding, TextEncoding.Utf8);
    public string GetText() => System.Text.Encoding.UTF8.GetString(TextBytes(TextEncoding.Utf8).Span);
    private ReadOnlyMemory<byte> TextBytes(TextEncoding encoding)
    {
        ReadOnlyMemory<byte> text = Type switch
        {
            StorageClass.Integer => IntegerText(integer),
            StorageClass.Real => System.Text.Encoding.UTF8.GetBytes(SqliteNumeric.FormatReal(real)),
            _ => Utf8()
        };
        return encoding == TextEncoding.Utf8 ? text : SqliteText.ConvertOwned(text.Span, TextEncoding.Utf8, encoding);
    }
    private static byte[] IntegerText(long value)
    {
        Span<byte> text = stackalloc byte[20];
        Utf8Formatter.TryFormat(value, text, out int written);
        return text[..written].ToArray();
    }
    public SqlValue Cast(Affinity affinity, TextEncoding encoding = TextEncoding.Utf8)
    {
        if (Type == StorageClass.Null) return this;
        if (affinity == Affinity.Text && Type is StorageClass.Text or StorageClass.Blob)
        {
            SqliteText.Validate(encoding);
            return Type == StorageClass.Text ? Reencode(encoding)
                : new(StorageClass.Text, bytes: encoding==TextEncoding.Utf8?bytes:bytes[..(bytes.Length&~1)], encoding: encoding, flags: Flags, subtype: Subtype);
        }
        if (affinity == Affinity.Blob && Type == StorageClass.Text && Encoding == TextEncoding.Utf8 && encoding == TextEncoding.Utf8)
        {
            // Changing a byte interpretation cannot transfer ownership of a
            // caller's borrowed buffer. OwnedCopy must still detach this cell.
            return new(StorageClass.Blob, bytes: bytes, flags: Flags & (ValueFlags.Owned | ValueFlags.Borrowed));
        }
        // OP_Cast interprets BLOB bytes in the connection encoding before a
        // numeric conversion. Reuse the text view; UTF-8 and numeric cells keep
        // their existing fast paths and no byte ownership changes here.
        if(Type==StorageClass.Blob && encoding!=TextEncoding.Utf8 && affinity is Affinity.Integer or Affinity.Real or Affinity.Numeric)
            return Cast(Affinity.Text,encoding).Cast(affinity,encoding);
        return affinity switch
        {
            Affinity.Integer => FromInteger(ToInteger()),
            Affinity.Real => FromReal(ToReal()),
            Affinity.Numeric => Numeric(force: true, cast: true),
            Affinity.Text => new(StorageClass.Text, bytes: TextBytes(encoding), encoding: encoding, flags: ValueFlags.Owned),
            Affinity.Blob => Type == StorageClass.Blob ? this : new(StorageClass.Blob, bytes: TextBytes(encoding), flags: ValueFlags.Owned),
            _ => throw new ArgumentOutOfRangeException(nameof(affinity))
        };
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SqlValue ApplyAffinity(Affinity affinity)
    {
        if (affinity == Affinity.Blob || Type == StorageClass.Null) return this;
        if (affinity == Affinity.Text) return Type is StorageClass.Integer or StorageClass.Real ? Cast(Affinity.Text) : this;
        if (Type == StorageClass.Integer) return affinity == Affinity.Real ? FromReal(integer) : this;
        // SQLite applies integer affinity before marking MEM_IntReal. The only
        // observable REAL-bit change is -0 becoming +0; CAST REAL is separate.
        if (Type == StorageClass.Real && affinity == Affinity.Real)
            return number == long.MinValue ? FromReal(0) : this;
        SqlValue numeric = Numeric(force: false, cast: false);
        // Numeric already attempted exact integer affinity for parsed TEXT.
        // Only a cell that was REAL on entry still requires that conversion.
        if (Type == StorageClass.Real && affinity is Affinity.Numeric or Affinity.Integer)
        {
            long integer = IntegerArithmetic.RealToInteger(numeric.real);
            if (numeric.real == integer && integer > long.MinValue && integer < long.MaxValue) return FromInteger(integer);
        }
        return affinity == Affinity.Real && numeric.Type == StorageClass.Integer ? FromReal(numeric.integer) : numeric;
    }
    // vdbe.c applyAffinity changes a register only when its current type needs
    // conversion. Avoid copying a whole managed cell back over the same value
    // for the usual already-numeric or already-text table columns.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void ApplyAffinity(ref SqlValue value, Affinity affinity)
    {
        StorageClass type = value.Type;
        if (affinity == Affinity.Blob || type is StorageClass.Null or StorageClass.Blob ||
            type == StorageClass.Integer && affinity is Affinity.Integer or Affinity.Numeric ||
            type == StorageClass.Text && affinity == Affinity.Text) return;
        if (type == StorageClass.Real && affinity == Affinity.Real)
        {
            if (value.number == long.MinValue) value = FromReal(0);
            return;
        }
        value = value.ApplyAffinity(affinity);
    }
    // sqlite3_value_numeric_type does not apply integer affinity to decimals.
    internal SqlValue NumericAffinity()
    {
        if (Type != StorageClass.Text) return this;
        int status = ParseRealNumber(out double number);
        if (status <= 0) return this;
        if ((status & 2) == 0)
        {
            long exact = SqliteNumeric.ParseInteger(Utf8().Span, out bool complete, out bool overflow);
            if (complete && !overflow) return FromInteger(exact);
        }
        return FromReal(number);
    }
    private SqlValue Numeric(bool force, bool cast)
    {
        if (Type is StorageClass.Null or StorageClass.Integer or StorageClass.Real) return this;
        if (Type == StorageClass.Blob && !force) return this;
        int status = ParseRealNumber(out double parsed);
        if (status <= 0 && !force) return this;
        if ((status & 2) == 0)
        {
            // vdbe.c alsoAnInt accepts exact small integers from the float
            // parse before resorting to a second scan. Only affinity uses
            // this shortcut: forced casts have different malformed-prefix
            // rules, particularly for UTF-16 numeric text.
            if (!force && parsed is >= -2251799813685248d and < 2251799813685248d)
            {
                long small = (long)parsed;
                if (parsed == small) return FromInteger(small);
            }
            long exact = SqliteNumeric.ParseInteger(Utf8().Span, out bool complete, out bool overflow);
            if (!overflow && (complete || force)) return FromInteger(exact);
        }
        long i = IntegerArithmetic.RealToInteger(parsed);
        bool integerRange = cast ? i is >= -2251799813685248L and < 2251799813685248L : i > long.MinValue && i < long.MaxValue;
        return parsed == i && integerRange ? FromInteger(i) : FromReal(parsed);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Compare(SqlValue a, SqlValue b, BuiltinCollation collation = BuiltinCollation.Binary,
        TextEncoding binaryEncoding = TextEncoding.Utf8)
    {
        if (a.Type == b.Type)
        {
            if (a.Type == StorageClass.Integer) return a.integer.CompareTo(b.integer);
            if (a.Type == StorageClass.Real) return a.real.CompareTo(b.real);
            if (a.Type == StorageClass.Null) return 0;
            return CompareBytes(in a, in b, collation, binaryEncoding);
        }
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Real) return CompareIntegerReal(a.integer, b.real);
        if (a.Type == StorageClass.Real && b.Type == StorageClass.Integer) return -CompareIntegerReal(b.integer, a.real);
        return (int)a.Type - (int)b.Type;
    }
    private static int CompareBytes(in SqlValue a, in SqlValue b, BuiltinCollation collation, TextEncoding binaryEncoding)
    {
        if (a.Type == StorageClass.Blob) return a.Bytes.SequenceCompareTo(b.Bytes);
        TextEncoding encoding = collation == BuiltinCollation.Binary ? binaryEncoding : TextEncoding.Utf8;
        if (a.Encoding == encoding && b.Encoding == encoding) return SqliteText.Compare(a.Bytes, b.Bytes, collation);
        return SqliteText.Compare(a.Reencode(encoding).Bytes, b.Reencode(encoding).Bytes, collation);
    }
    private static int CompareIntegerReal(long integer, double real)
    {
        if (real < -9223372036854775808.0) return 1;
        if (real >= 9223372036854775808.0) return -1;
        long truncated = (long)real;
        int comparison = integer.CompareTo(truncated);
        return comparison != 0 ? comparison : ((double)integer).CompareTo(real);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlValue Add(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer)
            return IntegerArithmetic.TryAdd(a.integer, b.integer, out long result) ? FromInteger(result) : FromReal((double)a.integer + b.integer);
        return AddSlow(a, b);
    }
    private static SqlValue AddSlow(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Null || b.Type == StorageClass.Null) return Null;
        a = a.ArithmeticNumber(); b = b.ArithmeticNumber();
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer && IntegerArithmetic.TryAdd(a.integer, b.integer, out long sum)) return FromInteger(sum);
        return FromReal(a.ToReal() + b.ToReal());
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlValue Subtract(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer)
            return IntegerArithmetic.TrySubtract(a.integer, b.integer, out long result) ? FromInteger(result) : FromReal((double)a.integer - b.integer);
        return SubtractSlow(a, b);
    }
    private static SqlValue SubtractSlow(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Null || b.Type == StorageClass.Null) return Null;
        a = a.ArithmeticNumber(); b = b.ArithmeticNumber();
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer && IntegerArithmetic.TrySubtract(a.integer, b.integer, out long difference)) return FromInteger(difference);
        return FromReal(a.ToReal() - b.ToReal());
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlValue Multiply(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer)
            return IntegerArithmetic.TryMultiply(a.integer, b.integer, out long result) ? FromInteger(result) : FromReal((double)a.integer * b.integer);
        return MultiplySlow(a, b);
    }
    private static SqlValue MultiplySlow(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Null || b.Type == StorageClass.Null) return Null;
        a = a.ArithmeticNumber(); b = b.ArithmeticNumber();
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer && IntegerArithmetic.TryMultiply(a.integer, b.integer, out long product)) return FromInteger(product);
        return FromReal(a.ToReal() * b.ToReal());
    }
    public static SqlValue Divide(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Null || b.Type == StorageClass.Null) return Null;
        a = a.ArithmeticNumber(); b = b.ArithmeticNumber();
        if (b.ToReal() == 0) return Null;
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer && !(a.integer == long.MinValue && b.integer == -1))
            return FromInteger(a.integer / b.integer);
        return FromReal(a.ToReal() / b.ToReal());
    }
    public static SqlValue Remainder(SqlValue a, SqlValue b)
    {
        if (a.Type == StorageClass.Integer && b.Type == StorageClass.Integer)
            return b.integer == 0 ? Null : FromInteger(b.integer == -1 ? 0 : a.integer % b.integer);
        if (a.Type == StorageClass.Null || b.Type == StorageClass.Null) return Null;
        long divisor = b.ToInteger();
        if (divisor == 0) return Null;
        long remainder = divisor == -1 ? 0 : a.ToInteger() % divisor;
        return a.ArithmeticNumber().Type == StorageClass.Real || b.ArithmeticNumber().Type == StorageClass.Real ? FromReal(remainder) : FromInteger(remainder);
    }
    private SqlValue ArithmeticNumber()
    {
        if (Type is StorageClass.Integer or StorageClass.Real or StorageClass.Null) return this;
        int status = ParseRealNumber(out double number);
        if ((status & 2) == 0)
        {
            long integer = SqliteNumeric.ParseInteger(Utf8().Span, out bool complete, out bool overflow);
            if (!overflow && (status <= 0 || complete)) return FromInteger(integer);
        }
        return FromReal(number);
    }
}
