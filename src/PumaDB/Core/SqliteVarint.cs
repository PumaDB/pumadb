using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace PumaDB.Core;

/// <summary>SQLite's big-endian base-128 encoding with an eight-bit ninth byte.</summary>
public static class SqliteVarint
{
    // Source: util.c sqlite3GetVarint / putVarint64 / sqlite3VarintLen.
    public static int Length(ulong value) => value > 0x00ffffffffffffffUL
        ? 9 : Math.Max(1, (64 - BitOperations.LeadingZeroCount(value) + 6) / 7);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> source, out int consumed)
    {
        // One bounds proof covers every fixed-offset read. The fallback is important
        // for cells at the end of a page: it must never inspect the following page.
        if (source.IsEmpty) return ReadShort(source, out consumed);
        ulong value = source[0];
        if ((value & 128) == 0) { consumed = 1; return value; }
        if (source.Length < 9) return ReadShort(source, out consumed);
        ref byte p = ref MemoryMarshal.GetReference(source);
        value &= 127;
        ulong b = Unsafe.Add(ref p, 1); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 2; return value; }
        b = Unsafe.Add(ref p, 2); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 3; return value; }
        b = Unsafe.Add(ref p, 3); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 4; return value; }
        b = Unsafe.Add(ref p, 4); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 5; return value; }
        b = Unsafe.Add(ref p, 5); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 6; return value; }
        b = Unsafe.Add(ref p, 6); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 7; return value; }
        b = Unsafe.Add(ref p, 7); value = (value << 7) | (b & 127);
        if ((b & 128) == 0) { consumed = 8; return value; }
        consumed = 9;
        return (value << 8) | Unsafe.Add(ref p, 8);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool TryRead(ReadOnlySpan<byte> source, out ulong value, out int consumed)
    {
        if (source.Length >= 9)
        {
            value = Read(source, out consumed);
            return true;
        }
        return TryReadShort(source, out value, out consumed);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong ReadShort(ReadOnlySpan<byte> source, out int consumed)
    {
        if (!TryReadShort(source, out ulong value, out consumed))
            throw EngineException.CorruptStorage("Truncated SQLite varint.");
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryReadShort(ReadOnlySpan<byte> source, out ulong value, out int consumed)
    {
        value = 0;
        consumed = 0;
        // This path has fewer than nine bytes. Each continuation is guarded by
        // its own length proof, including noncanonical and truncated encodings.
        if (source.IsEmpty) return false;
        value = source[0];
        if ((value & 128) == 0) { consumed = 1; return true; }
        if (source.Length <= 1) goto Truncated;
        ulong b = source[1]; value = (value << 7) ^ b;
        if ((b & 128) == 0) { consumed = 2; value ^= 0x4000; return true; }
        if (source.Length <= 2) goto Truncated;
        b = source[2]; value = (value << 7) ^ b;
        if ((b & 128) == 0) { consumed = 3; value ^= 0x204000; return true; }
        if (source.Length <= 3) goto Truncated;
        b = source[3]; value = (value << 7) ^ 0x10204000 ^ b;
        if ((b & 128) == 0) { consumed = 4; return true; }
        if (source.Length <= 4) goto Truncated;
        b = source[4]; value = (value << 7) ^ 0x4000 ^ b;
        if ((b & 128) == 0) { consumed = 5; return true; }
        if (source.Length <= 5) goto Truncated;
        b = source[5]; value = (value << 7) ^ 0x4000 ^ b;
        if ((b & 128) == 0) { consumed = 6; return true; }
        if (source.Length <= 6) goto Truncated;
        b = source[6]; value = (value << 7) ^ 0x4000 ^ b;
        if ((b & 128) == 0) { consumed = 7; return true; }
        if (source.Length <= 7) goto Truncated;
        b = source[7]; value = (value << 7) ^ 0x4000 ^ b;
        if ((b & 128) == 0) { consumed = 8; return true; }
    Truncated:
        value = 0;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> destination, ulong value)
    {
        if (value <= 127)
        {
            if (destination.IsEmpty) throw new ArgumentException("Destination is too short.", nameof(destination));
            destination[0] = (byte)value;
            return 1;
        }
        if (value <= 16383)
        {
            if (destination.Length < 2) throw new ArgumentException("Destination is too short.", nameof(destination));
            destination[0] = (byte)((value >> 7) | 128);
            destination[1] = (byte)(value & 127);
            return 2;
        }
        if (value <= 2097151)
        {
            if (destination.Length < 3) throw new ArgumentException("Destination is too short.", nameof(destination));
            destination[0] = (byte)((value >> 14) | 128);
            destination[1] = (byte)((value >> 7) | 128);
            destination[2] = (byte)(value & 127);
            return 3;
        }
        int size = Length(value);
        if (destination.Length < size) throw new ArgumentException("Destination is too short.", nameof(destination));
        // No ref access occurs until the complete output length is checked. The
        // ninth byte carries eight bits; every earlier byte carries seven.
        ref byte p = ref MemoryMarshal.GetReference(destination);
        if (size == 9)
        {
            p = (byte)((value >> 57) | 128);
            Unsafe.Add(ref p, 1) = (byte)((value >> 50) | 128);
            Unsafe.Add(ref p, 2) = (byte)((value >> 43) | 128);
            Unsafe.Add(ref p, 3) = (byte)((value >> 36) | 128);
            Unsafe.Add(ref p, 4) = (byte)((value >> 29) | 128);
            Unsafe.Add(ref p, 5) = (byte)((value >> 22) | 128);
            Unsafe.Add(ref p, 6) = (byte)((value >> 15) | 128);
            Unsafe.Add(ref p, 7) = (byte)((value >> 8) | 128);
            Unsafe.Add(ref p, 8) = (byte)value;
            return 9;
        }
        Unsafe.Add(ref p, size - 1) = (byte)(value & 127);
        value >>= 7;
        switch (size - 1)
        {
            case 7: Unsafe.Add(ref p, 6) = (byte)(value | 128); value >>= 7; goto case 6;
            case 6: Unsafe.Add(ref p, 5) = (byte)(value | 128); value >>= 7; goto case 5;
            case 5: Unsafe.Add(ref p, 4) = (byte)(value | 128); value >>= 7; goto case 4;
            case 4: Unsafe.Add(ref p, 3) = (byte)(value | 128); value >>= 7; goto case 3;
            case 3: Unsafe.Add(ref p, 2) = (byte)(value | 128); value >>= 7; goto case 2;
            case 2: Unsafe.Add(ref p, 1) = (byte)(value | 128); value >>= 7; goto case 1;
            case 1: p = (byte)(value | 128); break;
        }
        return size;
    }
}
