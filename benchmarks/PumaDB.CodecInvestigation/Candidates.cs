using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PumaDB.Core;

namespace PumaDB.CodecInvestigation;

internal interface ICodec
{
    static abstract int Write(Span<byte> destination, ulong value);
    static abstract ulong Read(ReadOnlySpan<byte> source, out int consumed);
}
// Preserve the original M1 implementation so later production optimizations do
// not silently change the meaning of the historical investigation baseline.
internal readonly struct Baseline : ICodec
{
    public static int Write(Span<byte> destination, ulong value)
    {
        int size = SqliteVarint.Length(value);
        if (destination.Length < size) throw new ArgumentException("Destination is too short.", nameof(destination));
        int i = size - 1;
        if (size == 9)
        {
            destination[i--] = (byte)value;
            value >>= 8;
            for (; i >= 0; i--) { destination[i] = (byte)((value & 0x7f) | 0x80); value >>= 7; }
        }
        else
        {
            destination[i--] = (byte)(value & 0x7f);
            value >>= 7;
            for (; i >= 0; i--) { destination[i] = (byte)((value & 0x7f) | 0x80); value >>= 7; }
        }
        return size;
    }
    public static ulong Read(ReadOnlySpan<byte> source, out int consumed)
    {
        if (!TryRead(source, out ulong value, out consumed))
            throw new EngineException(ResultCode.Corrupt, "Truncated SQLite varint.");
        return value;
    }
    private static bool TryRead(ReadOnlySpan<byte> source, out ulong value, out int consumed)
    {
        value = 0;
        consumed = 0;
        int n = Math.Min(source.Length, 8);
        for (int i = 0; i < n; i++)
        {
            byte b = source[i];
            value = (value << 7) | (uint)(b & 0x7f);
            if (b < 0x80) { consumed = i + 1; return true; }
        }
        if (source.Length >= 9)
        {
            value = (value << 8) | source[8];
            consumed = 9;
            return true;
        }
        value = 0;
        return false;
    }
}
internal readonly struct InlineLoops : ICodec
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> destination, ulong value)
    {
        int size = SqliteVarint.Length(value);
        if (destination.Length < size) throw new ArgumentException("Destination is too short.", nameof(destination));
        int i = size - 1;
        if (size == 9)
        {
            destination[i--] = (byte)value;
            value >>= 8;
            for (; i >= 0; i--) { destination[i] = (byte)((value & 0x7f) | 0x80); value >>= 7; }
        }
        else
        {
            destination[i--] = (byte)(value & 0x7f);
            value >>= 7;
            for (; i >= 0; i--) { destination[i] = (byte)((value & 0x7f) | 0x80); value >>= 7; }
        }
        return size;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> source, out int consumed)
    {
        ulong value = 0;
        int n = Math.Min(source.Length, 8);
        for (int i = 0; i < n; i++)
        {
            byte b = source[i];
            value = (value << 7) | (uint)(b & 0x7f);
            if (b < 0x80) { consumed = i + 1; return value; }
        }
        if (source.Length >= 9) { consumed = 9; return (value << 8) | source[8]; }
        throw new EngineException(ResultCode.Corrupt, "Truncated SQLite varint.");
    }
}
internal readonly struct UnrolledRead : ICodec
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> d, ulong v) => Baseline.Write(d, v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> source, out int consumed)
    {
        // The full-width path proves all following ref accesses are in bounds.
        // Keep the checked production fallback for a varint near the end of a page.
        if (source.Length < 9) return Baseline.Read(source, out consumed);
        ref byte p = ref MemoryMarshal.GetReference(source);
        ulong v = p;
        if (v < 128) { consumed = 1; return v; }
        v &= 127;
        byte b = Unsafe.Add(ref p, 1); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 2; return v; }
        b = Unsafe.Add(ref p, 2); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 3; return v; }
        b = Unsafe.Add(ref p, 3); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 4; return v; }
        b = Unsafe.Add(ref p, 4); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 5; return v; }
        b = Unsafe.Add(ref p, 5); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 6; return v; }
        b = Unsafe.Add(ref p, 6); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 7; return v; }
        b = Unsafe.Add(ref p, 7); v = (v << 7) | (uint)(b & 127);
        if (b < 128) { consumed = 8; return v; }
        consumed = 9; return (v << 8) | Unsafe.Add(ref p, 8);
    }
}
internal readonly struct FastWrite : ICodec
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> s, out int n) => Baseline.Read(s, out n);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> destination, ulong value)
    {
        int size = SqliteVarint.Length(value);
        if (destination.Length < size) throw new ArgumentException("Destination is too short.", nameof(destination));
        ref byte p = ref MemoryMarshal.GetReference(destination);
        if (size == 1) { p = (byte)value; return 1; }
        if (size == 2) { p = (byte)((value >> 7) | 128); Unsafe.Add(ref p, 1) = (byte)(value & 127); return 2; }
        int i = size - 1;
        if (size == 9) { Unsafe.Add(ref p, i--) = (byte)value; value >>= 8; }
        else { Unsafe.Add(ref p, i--) = (byte)(value & 127); value >>= 7; }
        for (; i >= 0; i--) { Unsafe.Add(ref p, i) = (byte)((value & 127) | 128); value >>= 7; }
        return size;
    }
}
internal readonly struct Combined : ICodec
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> d, ulong v) => FastWrite.Write(d, v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> s, out int n) => UnrolledRead.Read(s, out n);
}
internal readonly struct UnrolledWrite : ICodec
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> s, out int n) => Baseline.Read(s, out n);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> destination, ulong value)
    {
        if (value <= 127)
        {
            if (destination.IsEmpty) throw new ArgumentException("Destination is too short.", nameof(destination));
            destination[0] = (byte)value; return 1;
        }
        if (value <= 16383)
        {
            if (destination.Length < 2) throw new ArgumentException("Destination is too short.", nameof(destination));
            destination[0] = (byte)((value >> 7) | 128); destination[1] = (byte)(value & 127); return 2;
        }
        int size = SqliteVarint.Length(value);
        if (destination.Length < size) throw new ArgumentException("Destination is too short.", nameof(destination));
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
        Unsafe.Add(ref p, size - 1) = (byte)(value & 127); value >>= 7;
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
internal readonly struct UnrolledBoth : ICodec
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Write(Span<byte> d, ulong v) => UnrolledWrite.Write(d, v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong Read(ReadOnlySpan<byte> s, out int n) => UnrolledRead.Read(s, out n);
}
