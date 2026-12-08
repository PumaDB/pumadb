using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PumaDB.Memory;
using PumaDB.Values;

namespace PumaDB.Core;

/// <summary>SQLite record headers/serial types and payloads (vdbeaux.c, OP_MakeRecord).</summary>
public static partial class RecordCodec
{
    // Locate a stored field without decoding or copying the record body. The
    // complete header is checked so malformed trailing fields cannot be hidden.
    internal static (ulong Type, int Offset, int Length) FieldLocation(ReadOnlySpan<byte> headerBytes,
        int payloadLength, int ordinal)
        =>FieldLocation(headerBytes,payloadLength,ordinal,out _);

    internal static int CountColumns(ReadOnlySpan<byte> record)
    { FieldLocation(record,record.Length,-1,out int count);return count; }

    private static (ulong Type, int Offset, int Length) FieldLocation(ReadOnlySpan<byte> headerBytes,
        int payloadLength, int ordinal,out int column)
    {
        ulong headerLength = SqliteVarint.Read(headerBytes, out int at);
        if (headerLength < (ulong)at || headerLength > (ulong)payloadLength || headerLength > (ulong)headerBytes.Length)
        {
            // OP_Column retains this historical empty-header representation.
            // Keep the exception in the invalid-header path, away from normal records.
            if(headerLength==0 && payloadLength==1){column=0;return default;}
            throw EngineException.CorruptStorage("Invalid record header length.");
        }
        int header = (int)headerLength, body = header;column = 0;
        (ulong Type, int Offset, int Length) result = default;
        while (at < header)
        {
            if (column == 2000) throw new EngineException(ResultCode.TooBig, "Record exceeds the configured column limit.");
            ulong type = SqliteVarint.Read(headerBytes[at..header], out int used); at += used;
            int length = SerialLength(type);
            if (length > payloadLength - body) throw EngineException.CorruptStorage("Truncated record payload.");
            if (column++ == ordinal) result = (type, body, length);
            body += length;
        }
        if (body != payloadLength) throw EngineException.CorruptStorage("Record contains unclaimed payload bytes.");
        return result;
    }

    // Read one register while still validating every stored field. Aggregate
    // scans often use only one column of a covering index; constructing the
    // other SQL cells (including owned TEXT/BLOBs) serves no consumer there.
    internal static SqlValue DecodeColumn(ReadOnlySpan<byte> record,int ordinal,TextEncoding encoding,out int count)
    {
        SqliteText.Validate(encoding);
        var field=FieldLocation(record,record.Length,ordinal,out count);
        return DecodeField(record,new(field.Type,field.Offset,field.Length),encoding);
    }
    internal readonly record struct StoredField(ulong Type,int Offset,int Length);
    internal static int FieldLocations(ReadOnlySpan<byte> record,Span<StoredField> fields,TextEncoding encoding,int payloadLength=-1)
    {
        SqliteText.Validate(encoding);
        if(payloadLength<0)payloadLength=record.Length;
        ulong length=SqliteVarint.Read(record,out int at);
        if(length<(ulong)at || length>(ulong)record.Length)
        {if(length==0 && record.Length==1)return 0;throw EngineException.CorruptStorage("Invalid record header length.");}
        int header=(int)length,body=header,count=0;
        while(at<header)
        {
            if(count==2000)throw new EngineException(ResultCode.TooBig,"Record exceeds the configured column limit.");
            ulong type=record[at++];if(type>=128){type=SqliteVarint.Read(record[(at-1)..header],out int used);at+=used-1;}
            int size=SerialLength(type);if(size>payloadLength-body)throw EngineException.CorruptStorage("Truncated record payload.");
            if(count<fields.Length)fields[count]=new(type,body,size);count++;body+=size;
        }
        if(body!=payloadLength)throw EngineException.CorruptStorage("Record contains unclaimed payload bytes.");
        return count;
    }
    internal static SqlValue DecodeField(ReadOnlySpan<byte> record,StoredField field,TextEncoding encoding)
    {
        WorkDiagnostics.Count(WorkCounter.DecodedFields);
        var data=record.Slice(field.Offset,field.Length);
        WorkDiagnostics.Count(WorkCounter.DecodedPayloadBytes,field.Type>=12?field.Length:0);
        return field.Type switch
        {
            0=>SqlValue.Null,
            8 or 9=>SqlValue.FromInteger((long)field.Type-8),
            1=>SqlValue.FromInteger((sbyte)data[0]),
            2=>SqlValue.FromInteger(BinaryPrimitives.ReadInt16BigEndian(data)),
            3=>SqlValue.FromInteger(((long)(sbyte)data[0]<<16)|BinaryPrimitives.ReadUInt16BigEndian(data[1..])),
            4=>SqlValue.FromInteger(BinaryPrimitives.ReadInt32BigEndian(data)),
            5=>SqlValue.FromInteger(((long)BinaryPrimitives.ReadInt16BigEndian(data)<<32)|BinaryPrimitives.ReadUInt32BigEndian(data[2..])),
            6=>SqlValue.FromInteger(BinaryPrimitives.ReadInt64BigEndian(data)),
            7=>SqlValue.FromReal(BitConverter.UInt64BitsToDouble(BinaryPrimitives.ReadUInt64BigEndian(data))),
            _=>(field.Type&1)==0?SqlValue.FromBlob(data):SqlValue.FromText(data,encoding,stripBom:false)
        };
    }

    public static ulong SerialType(SqlValue value) => SerialTypeCore(in value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong SerialTypeCore(in SqlValue value) => value.Type switch
    {
        StorageClass.Null => 0,
        StorageClass.Integer => IntegerSerialType(value.Integer),
        StorageClass.Real => 7,
        StorageClass.Text => (ulong)value.ByteLength * 2 + 13,
        StorageClass.Blob => (ulong)value.ByteLength * 2 + 12,
        _ => throw new EngineException(ResultCode.Misuse, "Invalid value storage class.")
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int SerialLength(ulong serialType)
    {
        if (serialType >= 12)
        {
            ulong length = (serialType - 12) / 2;
            if (length > DatabaseConstants.MaximumAllocationSize) throw new EngineException(ResultCode.TooBig, "Record field exceeds allocation limits.");
            return (int)length;
        }
        return serialType switch
        {
            0 or 8 or 9 => 0,
            >= 1 and <= 4 => (int)serialType,
            5 => 6,
            6 or 7 => 8,
            _ => throw EngineException.CorruptStorage("Reserved record serial type.")
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong IntegerSerialType(long integer)
        => IntegerSerialType(integer, out _);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong IntegerSerialType(long integer, out int size)
    {
        if ((ulong)integer <= 1) { size = 0; return (ulong)integer + 8; }
        ulong magnitude = (ulong)(integer < 0 ? ~integer : integer);
        if (magnitude <= 127) { size = 1; return 1; }
        if (magnitude <= 32767) { size = 2; return 2; }
        if (magnitude <= 8388607) { size = 3; return 3; }
        if (magnitude <= int.MaxValue) { size = 4; return 4; }
        if (magnitude <= 140737488355327L) { size = 6; return 5; }
        size = 8; return 6;
    }

    public static byte[] Encode(ReadOnlySpan<SqlValue> values, TextEncoding encoding = TextEncoding.Utf8,
        int maximumBytes = 1_000_000_000)
        => EncodeCore(values, default(DirectColumns), encoding, maximumBytes, null, out _);

    // OP_MakeRecord reads the prepared storage registers. Map logical columns
    // directly, including the NULL IPK placeholder, without an intermediate row.
    internal static byte[] EncodeStored(ReadOnlySpan<SqlValue> values, int[] order, int rowidAlias,
        TextEncoding encoding, int maximumBytes = 1_000_000_000, bool[]? realAffinities = null)
        => realAffinities is null
            ? EncodeCore(values, new StoredColumns(order, rowidAlias), encoding, maximumBytes, null, out _)
            : EncodeCore(values, new CompactStoredColumns(order, rowidAlias, realAffinities), encoding, maximumBytes, null, out _);

    // OP_MakeRecord reuses its destination Mem buffer. These internal spans are
    // consumed by a B-tree write before the owning VM's next encode/reset.
    internal static ReadOnlySpan<byte> EncodeStoredBuffer(ReadOnlySpan<SqlValue> values, int[] order, int rowidAlias,
        TextEncoding encoding, int maximumBytes, ref byte[]? buffer, bool[]? realAffinities = null)
    {
        int length;
        buffer = realAffinities is null
            ? EncodeCore(values, new StoredColumns(order, rowidAlias), encoding, maximumBytes, buffer, out length)
            : EncodeCore(values, new CompactStoredColumns(order, rowidAlias, realAffinities), encoding, maximumBytes, buffer, out length);
        return buffer.AsSpan(0, length);
    }
    internal static int EncodeBuffer(ReadOnlySpan<SqlValue> values, TextEncoding encoding, int maximumBytes, ref byte[]? buffer)
    {
        buffer = EncodeCore(values, default(DirectColumns), encoding, maximumBytes, buffer, out int length);
        return length;
    }

    private interface IColumns
    {
        static abstract bool PacksReals { get; }
        bool IsReal(int ordinal);
        int Count(int logicalCount);
        int Ordinal(int stored);
        bool IsNull(int ordinal);
    }
    private readonly struct DirectColumns : IColumns
    {
        public static bool PacksReals => false;
        public bool IsReal(int ordinal) => false;
        public int Count(int logicalCount) => logicalCount;
        public int Ordinal(int stored) => stored;
        public bool IsNull(int ordinal) => false;
    }
    private readonly struct StoredColumns(int[] order, int rowidAlias) : IColumns
    {
        public static bool PacksReals => false;
        public bool IsReal(int ordinal) => false;
        public int Count(int logicalCount) => order.Length;
        public int Ordinal(int stored) => order[stored];
        public bool IsNull(int ordinal) => ordinal == rowidAlias;
    }

    // OP_MakeRecord's REAL affinity uses MEM_IntReal only when it saves
    // space. Specializing this mapper leaves generic SQL-value records and
    // ordinary non-REAL table encoders on their existing JIT paths.
    private readonly struct CompactStoredColumns(int[] order, int rowidAlias, bool[] realAffinities) : IColumns
    {
        public static bool PacksReals => true;
        public bool IsReal(int ordinal) => realAffinities[ordinal];
        public int Count(int logicalCount) => order.Length;
        public int Ordinal(int stored) => order[stored];
        public bool IsNull(int ordinal) => ordinal == rowidAlias;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool CompactRealInteger(in SqlValue value, out long integer)
    {
        double real = value.Real;
        integer = unchecked((long)real);
        return real >= -140737488355328d && real <= 140737488355327d && real == integer;
    }

    internal static SqlValue CompactReal(SqlValue value)
        => value.Type == StorageClass.Real && CompactRealInteger(in value, out long integer)
            ? SqlValue.FromInteger(integer) : value;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long StoredBits<T>(in SqlValue value, ulong serial) where T : struct, IColumns
        => T.PacksReals && serial < 7 && value.Type == StorageClass.Real ? (long)value.Real : value.NumericBits;

    private interface INullRuns { static abstract bool Group { get; } }
    private readonly struct IndividualNulls : INullRuns { public static bool Group => false; }
    private readonly struct GroupedNulls : INullRuns { public static bool Group => true; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SqlValue[] ConvertField(ReadOnlySpan<SqlValue> values, SqlValue[]? converted,
        int ordinal, TextEncoding encoding)
    {
        converted ??= values.ToArray();
        converted[ordinal] = values[ordinal].Reencode(encoding);
        return converted;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte[] EncodeCore<T>(ReadOnlySpan<SqlValue> values, T columns, TextEncoding encoding,
        int maximumBytes, byte[]? buffer, out int length) where T : struct, IColumns
        => columns.Count(values.Length) < 8
            ? EncodeCore<T, IndividualNulls>(values, columns, encoding, maximumBytes, buffer, out length)
            : EncodeCore<T, GroupedNulls>(values, columns, encoding, maximumBytes, buffer, out length);

    [SkipLocalsInit] // The sizing pass initializes every serial before the writing pass.
    private static byte[] EncodeCore<T, TNullRuns>(ReadOnlySpan<SqlValue> values, T columns, TextEncoding encoding,
        int maximumBytes, byte[]? buffer, out int length) where T : struct, IColumns
        where TNullRuns : struct, INullRuns
    {
        SqliteText.Validate(encoding);
        if (maximumBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        // OP_MakeRecord saves each serial type in Mem.uTemp. Keep the same
        // two-pass layout without recomputing types, lengths or copying cells.
        int count = columns.Count(values.Length);
        if (TNullRuns.Group && count <= 256 &&
            !(IsNull(values, columns, 0) && IsNull(values, columns, 1) && IsNull(values, columns, 2) && IsNull(values, columns, 3)))
        {
            // Numeric records have one serial byte per field. A bounded pooled
            // staging area allows one classification/write pass, then an exact
            // owned copy, instead of walking immutable managed cells twice.
            byte[] staging = ArrayPool<byte>.Shared.Rent(count * 9 + 9);
            try
            {
                int used = WriteNumeric(values, columns, staging.AsSpan(), count);
                if (used != 0)
                {
                    if (used > maximumBytes) throw new EngineException(ResultCode.TooBig, "string or blob too big");
                    length = used;
                    byte[] result = buffer is not null && buffer.Length >= used ? buffer : GC.AllocateUninitializedArray<byte>(used);
                    staging.AsSpan(0, used).CopyTo(result);
                    return result;
                }
            }
            finally { ArrayPool<byte>.Shared.Return(staging); }
        }
        uint[]? rented = count > ScratchArena.MaximumStackBytes / sizeof(uint)
            ? ArrayPool<uint>.Shared.Rent(count) : null;
        Span<uint> serials = rented is null ? stackalloc uint[count] : rented.AsSpan(0, count);
        try
        {
            var (serialBytes, payloadBytes) = SizeFields<T, TNullRuns>(values, columns, encoding, serials, out var converted);
            if (converted is not null) values = converted;
            long header = serialBytes + 1;
            if (header > 127)
            {
                header = serialBytes + SqliteVarint.Length((ulong)header);
                header = serialBytes + SqliteVarint.Length((ulong)header);
            }
            long total = header + payloadBytes;
            if (total > maximumBytes || total > DatabaseConstants.MaximumAllocationSize)
                throw new EngineException(ResultCode.TooBig, "string or blob too big");
            length = (int)total;
            byte[] output = buffer is not null && buffer.Length >= length ? buffer : GC.AllocateUninitializedArray<byte>(length);
            int at = SqliteVarint.Write(output, (ulong)header), body = (int)header;
            if (TNullRuns.Group && serialBytes == count)
            {
                WriteSingleByteSerials(values, columns, serials, output, at, body, length);
                return output;
            }
            for (int i = 0; i < count; i++)
            {
                ulong type = serials[i];
                // NULL serial types occupy one zero header byte and no body
                // bytes. Batch long runs after the sizing pass, preserving
                // every column and the ordinary OP_MakeRecord layout.
                if (TNullRuns.Group && type == 0 && count - i >= 8 && serials[i + 1] == 0 && serials[i + 2] == 0 && serials[i + 3] == 0)
                {
                    int following = serials[(i + 4)..].IndexOfAnyExcept(0U);
                    int zeros = following < 0 ? count - i : following + 4;
                    output.AsSpan(at, zeros).Clear();
                    at += zeros; i += zeros - 1; continue;
                }
                if (type < 128) output[at++] = (byte)type;
                else at += SqliteVarint.Write(output.AsSpan(at), type);
                if (type is 0 or 8 or 9) continue;
                ref readonly SqlValue value = ref values[columns.Ordinal(i)];
                // OP_MakeRecord already has the serial type. Write its fixed
                // width directly instead of selecting a width twice through
                // the general-purpose signed-integer writer. Each complete
                // destination field is still checked before it is written.
                switch (type)
                {
                    case 1:
                        output[body++] = unchecked((byte)StoredBits<T>(in value, type)); break;
                    case 2:
                        BinaryPrimitives.WriteInt16BigEndian(output.AsSpan(body, 2), unchecked((short)StoredBits<T>(in value, type)));
                        body += 2; break;
                    case 3:
                    {
                        Span<byte> field = output.AsSpan(body, 3); long integer = StoredBits<T>(in value, type);
                        field[0] = unchecked((byte)(integer >> 16));
                        BinaryPrimitives.WriteUInt16BigEndian(field[1..], unchecked((ushort)integer));
                        body += 3; break;
                    }
                    case 4:
                        BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(body, 4), unchecked((int)StoredBits<T>(in value, type)));
                        body += 4; break;
                    case 5:
                    {
                        Span<byte> field = output.AsSpan(body, 6); long integer = StoredBits<T>(in value, type);
                        BinaryPrimitives.WriteInt16BigEndian(field, unchecked((short)(integer >> 32)));
                        BinaryPrimitives.WriteUInt32BigEndian(field[2..], unchecked((uint)integer));
                        body += 6; break;
                    }
                    case 6:
                        BinaryPrimitives.WriteInt64BigEndian(output.AsSpan(body, 8), StoredBits<T>(in value, type));
                        body += 8; break;
                    case 7:
                        BinaryPrimitives.WriteUInt64BigEndian(output.AsSpan(body, 8), unchecked((ulong)StoredBits<T>(in value, type)));
                        body += 8; break;
                    default:
                        int size = SerialLength(type);
                        value.Bytes.CopyTo(output.AsSpan(body, size)); body += size; break;
                }
            }
            return output;
        }
        finally { if (rented is not null) ArrayPool<uint>.Shared.Return(rented); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsNull<T>(ReadOnlySpan<SqlValue> values, T columns, int i) where T : struct, IColumns
    {
        int ordinal = columns.Ordinal(i);
        return columns.IsNull(ordinal) || values[ordinal].Type == StorageClass.Null;
    }

    private static int WriteNumeric<T>(ReadOnlySpan<SqlValue> values, T columns, Span<byte> output, int count)
        where T : struct, IColumns
    {
        int header = count + (count < 127 ? 1 : 2);
        int at = SqliteVarint.Write(output, (ulong)header), body = header;
        ref byte bytes = ref MemoryMarshal.GetReference(output);
        for (int i = 0; i < count; i++)
        {
            int ordinal = columns.Ordinal(i);
            ref readonly SqlValue value = ref values[ordinal];
            uint type;
            int size;
            if (columns.IsNull(ordinal) || value.Type == StorageClass.Null) { type = 0; size = 0; }
            else if (value.Type == StorageClass.Integer) type = (uint)IntegerSerialType(value.NumericBits, out size);
            else if (value.Type == StorageClass.Real)
            {
                if (T.PacksReals && columns.IsReal(ordinal) && CompactRealInteger(in value, out long integer))
                    type = (uint)IntegerSerialType(integer, out size);
                else { type = 7; size = 8; }
            }
            else return 0;
            Unsafe.Add(ref bytes, at++) = (byte)type;
            if (size == 0) continue;
            // Like OP_MakeRecord's OVERRUN area, private scratch has seven
            // spare bytes. Only the logical record is copied to the owner.
            ulong bits = unchecked((ulong)StoredBits<T>(in value, type)) << ((8 - size) * 8);
            if (BitConverter.IsLittleEndian) bits = BinaryPrimitives.ReverseEndianness(bits);
            Unsafe.WriteUnaligned(ref Unsafe.Add(ref bytes, body), bits);
            body += size;
        }
        return body;
    }

    // Keep OP_MakeRecord's sizing loop separate from output allocation, varint
    // emission and the pool-return finally. This lets the JIT keep its two
    // counters and input references in registers instead of spilling each field.
    private static (long Serials, long Payload) SizeFields<T, TNullRuns>(ReadOnlySpan<SqlValue> values,
        T columns, TextEncoding encoding, Span<uint> serials, out SqlValue[]? converted) where T : struct, IColumns where TNullRuns : struct, INullRuns
    {
        converted = null;
        int count = serials.Length;
        long serialBytes = count, payloadBytes = 0;
        for (int i = 0; i < count; i++)
        {
            int ordinal = columns.Ordinal(i);
            ref readonly SqlValue value = ref values[ordinal];
            if (columns.IsNull(ordinal) || value.Type == StorageClass.Null)
            {
                int run = 1;
                if (TNullRuns.Group && count - i >= 8)
                {
                    while (i + run < count)
                    {
                        int next = columns.Ordinal(i + run);
                        if (!columns.IsNull(next) && values[next].Type != StorageClass.Null) break;
                        run++;
                    }
                }
                if (run == 1) serials[i] = 0;
                else serials.Slice(i, run).Clear();
                i += run - 1;
                continue;
            }
            if (value.Type == StorageClass.Integer)
            {
                serials[i] = (uint)IntegerSerialType(value.NumericBits, out int size);
                payloadBytes += size;
                continue;
            }
            if (value.Type == StorageClass.Real)
            {
                if (T.PacksReals && columns.IsReal(ordinal) && CompactRealInteger(in value, out long integer))
                {
                    serials[i] = (uint)IntegerSerialType(integer, out int size);
                    payloadBytes += size;
                }
                else { serials[i] = 7; payloadBytes += 8; }
                continue;
            }
            if (value.Type == StorageClass.Text && value.Encoding != encoding)
            {
                values = converted = ConvertField(values, converted, ordinal, encoding);
                value = ref values[ordinal];
            }
            if (value.Type is not (StorageClass.Text or StorageClass.Blob))
                throw new EngineException(ResultCode.Misuse, "Invalid value storage class.");
            int bytes = value.ByteLength;
            if (bytes > DatabaseConstants.MaximumAllocationSize)
                throw new EngineException(ResultCode.TooBig, "Record field exceeds allocation limits.");
            uint type = (uint)bytes * 2 + (value.Type == StorageClass.Text ? 13U : 12U);
            payloadBytes += bytes;
            serials[i] = type;
            // The size validation above bounds the type to uint. Numeric and
            // NULL fields always occupy one byte, already included in count.
            if (type >= 128) serialBytes += (38 - BitOperations.LeadingZeroCount((uint)type)) / 7 - 1;
        }
        return (serialBytes, payloadBytes);
    }

    // Equality proves all serial types fit one header byte. Keep the same
    // payload writes and ownership while removing the general varint branch
    // from every column of a wide, short-header record.
    private static void WriteSingleByteSerials<T>(ReadOnlySpan<SqlValue> values, T columns,
        ReadOnlySpan<uint> serials, byte[] output, int at, int body, int length) where T : struct, IColumns
    {
        int count = serials.Length;
        ref byte destination = ref MemoryMarshal.GetArrayDataReference(output);
        for (int i = 0; i < count; i++)
        {
            uint type = serials[i];
            // NULL serial types occupy one zero header byte and no body
            // bytes. Batch long runs after the sizing pass, preserving
            // every column and the ordinary OP_MakeRecord layout.
            if (type == 0 && count - i >= 8 && serials[i + 1] == 0 && serials[i + 2] == 0 && serials[i + 3] == 0)
            {
                int following = serials[(i + 4)..].IndexOfAnyExcept(0U);
                int zeros = following < 0 ? count - i : following + 4;
                output.AsSpan(at, zeros).Clear();
                at += zeros; i += zeros - 1; continue;
            }
            // The sizing pass proves that the header has exactly count bytes.
            Unsafe.Add(ref destination, at++) = (byte)type;
            if (type is 0 or 8 or 9) continue;
            ref readonly SqlValue value = ref values[columns.Ordinal(i)];
            if (type == 2)
            {
                // The sizing pass already proved this complete field fits.
                // A two-byte store needs neither allocator padding nor the
                // wide-store tail guard used for variable numeric widths.
                short integer = unchecked((short)StoredBits<T>(in value, type));
                if (BitConverter.IsLittleEndian) integer = BinaryPrimitives.ReverseEndianness(integer);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, body), integer);
                body += 2;
                continue;
            }
            if (type <= 7 && length - body >= 8)
            {
                // OP_MakeRecord uses an eight-byte store and advances by the
                // actual serial width. Unlike native's seven-byte overrun area,
                // this exact-size owned array permits it only while eight bytes
                // remain; later fields overwrite the speculative trailing bytes.
                ReadOnlySpan<byte> sizes = [0, 1, 2, 3, 4, 6, 8, 8];
                int size = sizes[(int)type];
                ulong bits = unchecked((ulong)StoredBits<T>(in value, type)) << ((8 - size) * 8);
                if (BitConverter.IsLittleEndian) bits = BinaryPrimitives.ReverseEndianness(bits);
                Unsafe.WriteUnaligned(ref Unsafe.Add(ref destination, body), bits);
                body += size;
                continue;
            }
            // OP_MakeRecord already has the serial type. Write its fixed
            // width directly instead of selecting a width twice through
            // the general-purpose signed-integer writer. Each complete
            // destination field is still checked before it is written.
            switch (type)
            {
                case 1:
                    output[body++] = unchecked((byte)StoredBits<T>(in value, type)); break;
                case 2:
                    BinaryPrimitives.WriteInt16BigEndian(output.AsSpan(body, 2), unchecked((short)StoredBits<T>(in value, type)));
                    body += 2; break;
                case 3:
                {
                    Span<byte> field = output.AsSpan(body, 3); long integer = StoredBits<T>(in value, type);
                    field[0] = unchecked((byte)(integer >> 16));
                    BinaryPrimitives.WriteUInt16BigEndian(field[1..], unchecked((ushort)integer));
                    body += 3; break;
                }
                case 4:
                    BinaryPrimitives.WriteInt32BigEndian(output.AsSpan(body, 4), unchecked((int)StoredBits<T>(in value, type)));
                    body += 4; break;
                case 5:
                {
                    Span<byte> field = output.AsSpan(body, 6); long integer = StoredBits<T>(in value, type);
                    BinaryPrimitives.WriteInt16BigEndian(field, unchecked((short)(integer >> 32)));
                    BinaryPrimitives.WriteUInt32BigEndian(field[2..], unchecked((uint)integer));
                    body += 6; break;
                }
                case 6:
                    BinaryPrimitives.WriteInt64BigEndian(output.AsSpan(body, 8), StoredBits<T>(in value, type));
                    body += 8; break;
                case 7:
                    BinaryPrimitives.WriteUInt64BigEndian(output.AsSpan(body, 8), unchecked((ulong)StoredBits<T>(in value, type)));
                    body += 8; break;
                default:
                    int size = SerialLength(type);
                    value.Bytes.CopyTo(output.AsSpan(body, size)); body += size; break;
            }
        }
    }

    public static SqlValue[] Decode(ReadOnlySpan<byte> record, TextEncoding encoding = TextEncoding.Utf8,
        int maximumColumns = 2000, int maximumBytes = 1_000_000_000)
    {
        WorkDiagnostics.Count(WorkCounter.RecordDecodes);
        SqliteText.Validate(encoding);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumColumns);
        if (record.Length > maximumBytes) throw new EngineException(ResultCode.TooBig, "string or blob too big");
        ulong headerLength = SqliteVarint.Read(record, out int at);
        if (headerLength < (ulong)at || headerLength > (ulong)record.Length)
        {
            if(headerLength==0 && record.Length==1)return [];
            throw EngineException.CorruptStorage("Invalid record header length.");
        }
        int header = (int)headerLength;
        int first = at, count = header - at;
        // Every one-byte serial type is a column. A bounded vector scan can
        // count this common header without a temporary serial-type array.
        if (record[at..header].ContainsAnyInRange((byte)128, byte.MaxValue))
        {
            count = 0;
            while (at < header)
            {
                if (count == maximumColumns) throw new EngineException(ResultCode.TooBig, "Record exceeds the configured column limit.");
                SqliteVarint.Read(record[at..header], out int used); at += used; count++;
            }
        }
        else if (count > maximumColumns) throw new EngineException(ResultCode.TooBig, "Record exceeds the configured column limit.");
        at = first;
        SqlValue[] values = new SqlValue[count];
        WorkDiagnostics.Count(WorkCounter.DecodedFields,count);
        int body = header;
        for (int column = 0; column < count; column++)
        {
            ulong type = record[at++];
            if (type >= 128) { type = SqliteVarint.Read(record[(at - 1)..header], out int used); at += used - 1; }
            if (type == 0) continue; // newly allocated cells are SQL NULL
            if (type is 8 or 9) { values[column] = SqlValue.FromInteger((long)type - 8); continue; }
            // A bounded wide load supplies every integer width. Extra bytes
            // are discarded by the arithmetic shift; the final fields retain
            // exact-width loads when fewer than eight record bytes remain.
            if (type <= 6 && record.Length - body >= 8)
            {
                ReadOnlySpan<byte> sizes = [0, 1, 2, 3, 4, 6, 8];
                int width = sizes[(int)type];
                long integer = BinaryPrimitives.ReadInt64BigEndian(record[body..]) >> (64 - width * 8);
                values[column] = SqlValue.FromInteger(integer);
                body += width; continue;
            }
            int size = SerialLength(type);
            if (size > record.Length - body) throw EngineException.CorruptStorage("Truncated record payload.");
            ReadOnlySpan<byte> data = record.Slice(body, size);
            WorkDiagnostics.Count(WorkCounter.DecodedPayloadBytes,type>=12?size:0);
            values[column] = type switch
            {
                1 => SqlValue.FromInteger((sbyte)data[0]),
                2 => SqlValue.FromInteger(BinaryPrimitives.ReadInt16BigEndian(data)),
                3 => SqlValue.FromInteger(((long)(sbyte)data[0] << 16) | BinaryPrimitives.ReadUInt16BigEndian(data[1..])),
                4 => SqlValue.FromInteger(BinaryPrimitives.ReadInt32BigEndian(data)),
                5 => SqlValue.FromInteger(((long)BinaryPrimitives.ReadInt16BigEndian(data) << 32) | BinaryPrimitives.ReadUInt32BigEndian(data[2..])),
                6 => SqlValue.FromInteger(BinaryPrimitives.ReadInt64BigEndian(data)),
                7 => SqlValue.FromReal(BitConverter.UInt64BitsToDouble(BinaryPrimitives.ReadUInt64BigEndian(data))),
                _ => (type & 1) == 0 ? SqlValue.FromBlob(data) : SqlValue.FromText(data, encoding, stripBom: false)
            };
            body += size;
        }
        if (body != record.Length) throw EngineException.CorruptStorage("Record contains unclaimed payload bytes.");
        return values;
    }

    // OP_Column-style decoding into VM-owned cells. The complete payload is
    // validated, including stored fields beyond the requested logical columns.
    internal static int DecodeInto(ReadOnlySpan<byte> record, Span<SqlValue> values, TextEncoding encoding, ReadOnlySpan<bool> required = default)
    {
        WorkDiagnostics.Count(WorkCounter.RecordDecodes);
        SqliteText.Validate(encoding);
        ulong headerLength = SqliteVarint.Read(record, out int at);
        if (headerLength < (ulong)at || headerLength > (ulong)record.Length)
        {
            if(headerLength==0 && record.Length==1){values.Clear();return 0;}
            throw EngineException.CorruptStorage("Invalid record header length.");
        }
        int header = (int)headerLength, body = header, count = 0;
        while (at < header)
        {
            if (count == 2000) throw new EngineException(ResultCode.TooBig, "Record exceeds the configured column limit.");
            ulong type = record[at];
            if (type < 128) at++; else { type = SqliteVarint.Read(record[at..header], out int used); at += used; }
            int size = SerialLength(type);
            if (size > record.Length - body) throw EngineException.CorruptStorage("Truncated record payload.");
            ReadOnlySpan<byte> data = record.Slice(body, size);
            if (count < values.Length && (required.IsEmpty || required[count]))
            {
                WorkDiagnostics.Count(WorkCounter.DecodedFields);
                WorkDiagnostics.Count(WorkCounter.DecodedPayloadBytes,type>=12?size:0);
                values[count] = type switch
                {
                    0 => SqlValue.Null,
                    8 or 9 => SqlValue.FromInteger((long)type - 8),
                    1 => SqlValue.FromInteger((sbyte)data[0]),
                    2 => SqlValue.FromInteger(BinaryPrimitives.ReadInt16BigEndian(data)),
                    3 => SqlValue.FromInteger(((long)(sbyte)data[0] << 16) | BinaryPrimitives.ReadUInt16BigEndian(data[1..])),
                    4 => SqlValue.FromInteger(BinaryPrimitives.ReadInt32BigEndian(data)),
                    5 => SqlValue.FromInteger(((long)BinaryPrimitives.ReadInt16BigEndian(data) << 32) | BinaryPrimitives.ReadUInt32BigEndian(data[2..])),
                    6 => SqlValue.FromInteger(BinaryPrimitives.ReadInt64BigEndian(data)),
                    7 => SqlValue.FromReal(BitConverter.UInt64BitsToDouble(BinaryPrimitives.ReadUInt64BigEndian(data))),
                    _ => (type & 1) == 0 ? SqlValue.FromBlob(data) : SqlValue.FromText(data, encoding, stripBom: false)
                };
            }
            body += size; count++;
        }
        if (body != record.Length) throw EngineException.CorruptStorage("Record contains unclaimed payload bytes.");
        if (count < values.Length) values[count..].Clear();
        return count;
    }

    /// <summary>Lexicographic SQL field ordering; bytewise record ordering is not SQL ordering.</summary>
    public static int Compare(ReadOnlySpan<SqlValue> left, ReadOnlySpan<SqlValue> right,
        ReadOnlySpan<KeyField> fields = default, TextEncoding encoding = TextEncoding.Utf8)
    {
        int count = Math.Min(left.Length, right.Length);
        if (!fields.IsEmpty && fields.Length < count) throw new ArgumentException("Missing key-field metadata.", nameof(fields));
        for (int i = 0; i < count; i++)
        {
            KeyField field = fields.IsEmpty ? default : fields[i];
            int compared = Math.Sign(SqlValue.Compare(left[i], right[i], field.Collation, encoding));
            if (field.BigNull && (left[i].Type == StorageClass.Null || right[i].Type == StorageClass.Null)) compared = -compared;
            if (compared != 0) return field.Descending ? -compared : compared;
        }
        return left.Length.CompareTo(right.Length);
    }
}

public readonly record struct KeyField(BuiltinCollation Collation = BuiltinCollation.Binary,
    bool Descending = false, bool BigNull = false);
