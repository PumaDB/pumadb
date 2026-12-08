using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace PumaDB.Core;

public static class BinaryCodec
{
    public static ushort ReadUInt16(ReadOnlySpan<byte> source) { Require(source.Length, 2); return BinaryPrimitives.ReadUInt16BigEndian(source); }
    public static uint ReadUInt32(ReadOnlySpan<byte> source) { Require(source.Length, 4); return BinaryPrimitives.ReadUInt32BigEndian(source); }
    public static ulong ReadUInt64(ReadOnlySpan<byte> source) { Require(source.Length, 8); return BinaryPrimitives.ReadUInt64BigEndian(source); }
    public static void WriteUInt16(Span<byte> target, ushort value) => BinaryPrimitives.WriteUInt16BigEndian(target, value);
    public static void WriteUInt32(Span<byte> target, uint value) => BinaryPrimitives.WriteUInt32BigEndian(target, value);
    public static void WriteUInt64(Span<byte> target, ulong value) => BinaryPrimitives.WriteUInt64BigEndian(target, value);

    /// <summary>Reads SQLite's signed 1/2/3/4/6/8 byte, big-endian integers.</summary>
    public static long ReadSigned(ReadOnlySpan<byte> source, int size)
    {
        if (size is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(size));
        Require(source.Length, size);
        // Native sqlite3VdbeSerialGet uses fixed-width loads for record integers.
        switch (size)
        {
            case 1: return (sbyte)source[0];
            case 2: return BinaryPrimitives.ReadInt16BigEndian(source);
            case 3: return ((long)(sbyte)source[0] << 16) | BinaryPrimitives.ReadUInt16BigEndian(source[1..]);
            case 4: return BinaryPrimitives.ReadInt32BigEndian(source);
            case 6: return ((long)BinaryPrimitives.ReadInt16BigEndian(source) << 32) | BinaryPrimitives.ReadUInt32BigEndian(source[2..]);
            case 8: return BinaryPrimitives.ReadInt64BigEndian(source);
        }
        long value = (sbyte)source[0];
        for (int i = 1; i < size; i++) value = unchecked((value << 8) | source[i]);
        return value;
    }

    public static void WriteSigned(Span<byte> target, long value, int size)
    {
        if (size is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(size));
        if (target.Length < size) throw new ArgumentException("Destination is too short.", nameof(target));
        switch (size)
        {
            case 1: target[0] = (byte)value; return;
            case 2: BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)value); return;
            case 3: target[0] = (byte)(value >> 16); BinaryPrimitives.WriteUInt16BigEndian(target[1..], (ushort)value); return;
            case 4: BinaryPrimitives.WriteUInt32BigEndian(target, (uint)value); return;
            case 6: BinaryPrimitives.WriteUInt16BigEndian(target, (ushort)(value >> 32)); BinaryPrimitives.WriteUInt32BigEndian(target[2..], (uint)value); return;
            case 8: BinaryPrimitives.WriteInt64BigEndian(target, value); return;
        }
        for (int i = size - 1; i >= 0; i--) { target[i] = (byte)value; value >>= 8; }
    }

    internal static void Require(int available, int needed)
    {
        if (available < needed) throw new EngineException(ResultCode.Corrupt, "Truncated binary input.");
    }
}

public static class IntegerArithmetic
{
    // Source: util.c sqlite3AddInt64, sqlite3SubInt64, sqlite3MulInt64.
    public static bool TryAdd(long a, long b, out long result)
    {
        result = unchecked(a + b);
        return ((a ^ result) & (b ^ result)) >= 0;
    }
    public static bool TrySubtract(long a, long b, out long result)
    {
        result = unchecked(a - b);
        return ((a ^ b) & (a ^ result)) >= 0;
    }
    // The typed interpreter is optimized before tiered callers have warmed
    // this helper. Inline the wide multiply so Tier0 Int128 call overhead does
    // not remain on every numeric operation in short complete queries.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryMultiply(long a, long b, out long result)
    {
        Int128 wide = (Int128)a * b;
        result = unchecked((long)wide);
        return wide >= long.MinValue && wide <= long.MaxValue;
    }
    public static long RealToInteger(double value) => value >= 9223372036854775808.0 ? long.MaxValue
        : value <= -9223372036854775808.0 ? long.MinValue : double.IsNaN(value) ? 0 : (long)value;
}

public static class WalChecksum
{
    // Source: wal.c walChecksumBytes. The checksum byte order is selected by WAL magic's low bit.
    public static (uint S1, uint S2) Update(ReadOnlySpan<byte> bytes, bool littleEndian, uint s1 = 0, uint s2 = 0)
    {
        if ((bytes.Length & 7) != 0) throw new ArgumentException("WAL checksum input must contain complete pairs of words.", nameof(bytes));
        unchecked
        {
            for (int i = 0; i < bytes.Length; i += 8)
            {
                uint x = littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[i..]) : BinaryPrimitives.ReadUInt32BigEndian(bytes[i..]);
                uint y = littleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[(i + 4)..]) : BinaryPrimitives.ReadUInt32BigEndian(bytes[(i + 4)..]);
                s1 += x + s2;
                s2 += y + s1;
            }
        }
        return (s1, s2);
    }
}
