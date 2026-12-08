using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace PumaDB.Values;

public enum TextEncoding : byte { Utf8 = 1, Utf16LittleEndian = 2, Utf16BigEndian = 3 }
public enum BuiltinCollation { Binary, NoCase, RTrim }

/// <summary>Length-delimited encodings and SQLite's ASCII-only built-in collations.</summary>
public static class SqliteText
{
    // Source: utf.c READ_UTF8, WRITE_UTF8/UTF16, sqlite3VdbeMemTranslate; main.c collations.
    // Deliberately preserves upstream's permissive handling of ill-formed Unicode.
    public static byte[] Convert(ReadOnlySpan<byte> source, TextEncoding from, TextEncoding to)
    {
        ReadOnlyMemory<byte> result = ConvertOwned(source, from, to);
        // The public array contract exposes exactly the logical bytes. Internally,
        // values can retain a single translated buffer plus its logical length,
        // just as sqlite3VdbeMemTranslate does, without copying it to trim capacity.
        return MemoryMarshal.TryGetArray(result, out ArraySegment<byte> segment)
            && segment.Offset == 0 && segment.Count == segment.Array!.Length
            ? segment.Array : result.Span.ToArray();
    }

    internal static ReadOnlyMemory<byte> ConvertOwned(ReadOnlySpan<byte> source, TextEncoding from, TextEncoding to)
    {
        if (to == TextEncoding.Utf8 && from is TextEncoding.Utf16LittleEndian or TextEncoding.Utf16BigEndian && source.Length is > 0 and < 16)
        {
            byte[] shortOutput = new byte[source.Length / 2 * 3];
            int count = from == TextEncoding.Utf16LittleEndian
                ? FromShortUtf16(source, shortOutput, true) : FromShortUtf16(source, shortOutput, false);
            return shortOutput.AsMemory(0, count);
        }
        return ConvertOwnedLong(source, from, to);
    }

    private static ReadOnlyMemory<byte> ConvertOwnedLong(ReadOnlySpan<byte> source, TextEncoding from, TextEncoding to)
    {
        Validate(from); Validate(to);
        if (source.IsEmpty) return Array.Empty<byte>();
        if (from == to) return source.ToArray();
        if (from != TextEncoding.Utf8 && to != TextEncoding.Utf8)
        {
            byte[] swapped = source.ToArray();
            for (int i = 0; i + 1 < swapped.Length; i += 2) (swapped[i], swapped[i + 1]) = (swapped[i + 1], swapped[i]);
            return swapped;
        }
        // A UTF-16 code unit emits at most three UTF-8 bytes. Surrogate
        // handling consumes two units for its four-byte output, including
        // SQLite's permissive treatment of invalid pairs. Odd tails emit none.
        // The ASCII vector store has at least eight remaining units (24 bytes
        // of reserved capacity), so its speculative eight-byte write also fits.
        int capacity = from == TextEncoding.Utf8 ? checked(source.Length * 2 + 2) : checked(source.Length / 2 * 3);
        byte[] output = new byte[capacity];
        // Upstream selects endian-specific loops before processing characters.
        // Constant arguments plus inlining let the JIT make the same selection.
        int written = from == TextEncoding.Utf8
            ? to == TextEncoding.Utf16LittleEndian ? FromUtf8(source, output, true) : FromUtf8(source, output, false)
            : from == TextEncoding.Utf16LittleEndian ? FromUtf16(source, output, true) : FromUtf16(source, output, false);
        return output.AsMemory(0, written);
    }

    // Small strings avoid the runtime converter. A single bounded load handles
    // their ASCII prefix; utf.c's permissive surrogate pairing handles the rest.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FromShortUtf16(ReadOnlySpan<byte> source, byte[] output, bool littleEndian)
    {
        int at = 0, written = 0;
        if (Vector128.IsHardwareAccelerated && source.Length >= 8)
        {
            var wide = Vector128.CreateScalar(Unsafe.ReadUnaligned<ulong>(ref MemoryMarshal.GetReference(source))).AsUInt16();
            if (littleEndian != BitConverter.IsLittleEndian)
                wide = Vector128.ShiftLeft(wide, 8) | Vector128.ShiftRightLogical(wide, 8);
            ulong high = wide.AsUInt64().GetElement(0) & 0xff80ff80ff80ff80UL;
            int ascii = (BitConverter.IsLittleEndian ? BitOperations.TrailingZeroCount(high) : BitOperations.LeadingZeroCount(high)) / 16;
            if (ascii != 0)
            {
                // Four complete units reserve twelve bytes. The four-byte
                // speculative store stays private; the first non-ASCII unit
                // overwrites its suffix before the logical result is exposed.
                uint packed = Vector128.Narrow(wide, Vector128<ushort>.Zero).AsUInt32().GetElement(0);
                Unsafe.WriteUnaligned(ref MemoryMarshal.GetArrayDataReference(output), packed);
                at = ascii * 2; written = ascii;
            }
        }
        while (at + 1 < source.Length)
        {
            uint c = Read16(source, at, littleEndian); at += 2;
            if (c < 128)
            {
                Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(output), written++) = (byte)c;
                continue;
            }
            if (c is >= 0xd800 and < 0xe000 && at + 1 < source.Length)
            {
                uint next = Read16(source, at, littleEndian); at += 2;
                c = (next & 0x3ff) + ((c & 0x3f) << 10) + (((c & 0x3c0) + 0x40) << 10);
            }
            WriteUtf8(output, ref written, c);
        }
        return written;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FromUtf8(ReadOnlySpan<byte> source, byte[] output, bool littleEndian)
    {
        int at = 0, written = 0;
        while (at < source.Length)
        {
            // Translate up to eight ASCII characters at a time. SQLite's
            // permissive multibyte rules still apply as soon as a high bit is
            // encountered. Both the input load and full output store are bounded.
            if (Vector128.IsHardwareAccelerated && source.Length - at >= 8)
            {
                ulong ascii = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref MemoryMarshal.GetReference(source), at));
                ulong highBits = ascii & 0x8080808080808080UL;
                int count = BitConverter.IsLittleEndian ? BitOperations.TrailingZeroCount(highBits) / 8 : BitOperations.LeadingZeroCount(highBits) / 8;
                if (count != 0)
                {
                    Vector128<ushort> wide = Vector128.WidenLower(Vector128.CreateScalar(ascii).AsByte());
                    if (littleEndian != BitConverter.IsLittleEndian)
                        wide = Vector128.ShiftLeft(wide, 8) | Vector128.ShiftRightLogical(wide, 8);
                    // Speculative bytes beyond the ASCII prefix stay inside the
                    // reserved capacity and are overwritten before publication.
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(output), written), wide);
                    at += count; written += count * 2; continue;
                }
            }
            // READ_UTF8 in utf.c is a macro: its one-byte branch stays in
            // the conversion loop. Keep that common path inline here too.
            uint c = source[at];
            if (c < 0xc0) at++;
            else c = ReadUtf8(source, ref at);
            if (c <= 0xffff) Write16(output, ref written, (ushort)c, littleEndian);
            else
            {
                // This spelling also matches SQLite's out-of-Unicode-range behavior.
                byte firstLow = (byte)(((c >> 10) & 0x3f) + (((c - 0x10000) >> 10) & 0xc0));
                byte firstHigh = (byte)(0xd8 + (((c - 0x10000) >> 18) & 3));
                ushort first = (ushort)(firstLow | (firstHigh << 8));
                ushort second = (ushort)((c & 0xff) | ((0xdc + ((c >> 8) & 3)) << 8));
                Write16(output, ref written, first, littleEndian);
                Write16(output, ref written, second, littleEndian);
            }
        }
        return written;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int FromUtf16(ReadOnlySpan<byte> source, byte[] output, bool littleEndian)
    {
        if (littleEndian != BitConverter.IsLittleEndian && source.Length >= 16)
            return FromOppositeUtf16(source, output);
        int at = 0, written = 0;
        // The runtime vectorizes valid native-endian UTF-16. Stop at the first
        // malformed unit instead of replacing it: SQLite pairs any surrogate
        // with the next unit, even another high surrogate or an ordinary letter.
        // Continue at the unconsumed unit with the permissive upstream rules.
        // Cast ignores an odd trailing byte, as sqlite3VdbeMemTranslate does.
        if (littleEndian == BitConverter.IsLittleEndian && source.Length >= 16)
        {
            System.Buffers.OperationStatus status = System.Text.Unicode.Utf8.FromUtf16(
                MemoryMarshal.Cast<byte, char>(source), output, out int read, out written,
                replaceInvalidSequences: false);
            if (status == System.Buffers.OperationStatus.Done) return written;
            System.Diagnostics.Debug.Assert(status == System.Buffers.OperationStatus.InvalidData);
            at = read * 2;
        }
        while (at + 1 < source.Length)
        {
            if (Vector128.IsHardwareAccelerated && source.Length - at >= 16)
            {
                Vector128<ushort> wide = Unsafe.ReadUnaligned<Vector128<ushort>>(ref Unsafe.Add(ref MemoryMarshal.GetReference(source), at));
                if (littleEndian != BitConverter.IsLittleEndian)
                    wide = Vector128.ShiftLeft(wide, 8) | Vector128.ShiftRightLogical(wide, 8);
                Vector128<ulong> words = wide.AsUInt64();
                ulong highBits = words.GetElement(0) & 0xff80ff80ff80ff80UL;
                int count = BitConverter.IsLittleEndian ? BitOperations.TrailingZeroCount(highBits) / 16 : BitOperations.LeadingZeroCount(highBits) / 16;
                if (highBits == 0)
                {
                    highBits = words.GetElement(1) & 0xff80ff80ff80ff80UL;
                    count += BitConverter.IsLittleEndian ? BitOperations.TrailingZeroCount(highBits) / 16 : BitOperations.LeadingZeroCount(highBits) / 16;
                }
                if (count != 0)
                {
                    ulong ascii = Vector128.Narrow(wide, Vector128<ushort>.Zero).AsUInt64().GetElement(0);
                    Unsafe.WriteUnaligned(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(output), written), ascii);
                    at += count * 2; written += count; continue;
                }
            }
            uint c = Read16(source, at, littleEndian); at += 2;
            if (c is >= 0xd800 and < 0xe000 && at + 1 < source.Length)
            {
                uint next = Read16(source, at, littleEndian); at += 2;
                c = (next & 0x3ff) + ((c & 0x3f) << 10) + (((c & 0x3c0) + 0x40) << 10);
            }
            WriteUtf8(output, ref written, c);
        }
        return written;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    [SkipLocalsInit] // ReverseEndianness initializes every complete unit before translation.
    private static int FromOppositeUtf16(ReadOnlySpan<byte> source, byte[] output)
    {
        int units = source.Length / 2;
        ushort[]? rented = units > 256 ? System.Buffers.ArrayPool<ushort>.Shared.Rent(units) : null;
        Span<ushort> native = rented is null ? stackalloc ushort[units] : rented.AsSpan(0, units);
        try
        {
            BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, ushort>(source), native);
            return FromUtf16(MemoryMarshal.AsBytes(native), output, BitConverter.IsLittleEndian);
        }
        finally { if (rented is not null) System.Buffers.ArrayPool<ushort>.Shared.Return(rented); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint ReadUtf8(ReadOnlySpan<byte> bytes, ref int offset)
    {
        if ((uint)offset >= (uint)bytes.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        uint c = bytes[offset++];
        if (c >= 0xc0)
        {
            c = c < 0xe0 ? c & 0x1f : c < 0xf0 ? c & 0x0f : c < 0xf8 ? c & 7 : c < 0xfc ? c & 3 : c < 0xfe ? c & 1 : 0;
            while (offset < bytes.Length && (bytes[offset] & 0xc0) == 0x80)
                c = unchecked((c << 6) + (uint)(bytes[offset++] & 0x3f));
            if (c < 0x80 || (c & 0xfffff800) == 0xd800) c = 0xfffd;
        }
        return c;
    }

    /// <summary>SQL length(TEXT): stops at first NUL; counts permissive UTF-8 sequences.</summary>
    public static int CharacterLength(ReadOnlySpan<byte> utf8)
    {
        int n = 0;
        for (int i = 0; i < utf8.Length && utf8[i] != 0; n++)
        {
            // func.c, tag-20260418-01: every non-ASCII byte begins a
            // permissive sequence, including standalone continuation bytes.
            if (utf8[i++] >= 0x80)
                while (i < utf8.Length && (utf8[i] & 0xc0) == 0x80) i++;
        }
        return n;
    }

    public static byte FoldAscii(byte value) => value is >= (byte)'A' and <= (byte)'Z' ? (byte)(value + 32) : value;

    public static int Compare(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, BuiltinCollation collation = BuiltinCollation.Binary)
    {
        if ((int)collation >= 3) return PumaDB.Api.CollationCallbacks.Compare(collation, a, b);
        if (collation == BuiltinCollation.RTrim)
        {
            while (!a.IsEmpty && a[^1] == ' ') a = a[..^1];
            while (!b.IsEmpty && b[^1] == ' ') b = b[..^1];
        }
        if (collation != BuiltinCollation.NoCase) return a.SequenceCompareTo(b);
        for (int i = 0, end = Math.Min(a.Length, b.Length); i < end; i++)
        {
            int difference = FoldAscii(a[i]) - FoldAscii(b[i]);
            if (difference != 0) return difference;
            if (a[i] == 0) break; // NOCASE stops at NUL, then breaks ties by total byte length.
        }
        return a.Length.CompareTo(b.Length);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Validate(TextEncoding encoding)
    {
        if (encoding is not (TextEncoding.Utf8 or TextEncoding.Utf16LittleEndian or TextEncoding.Utf16BigEndian))
            throw new ArgumentOutOfRangeException(nameof(encoding));
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort Read16(ReadOnlySpan<byte> data, int offset, bool littleEndian)
    {
        // Both call sites in FromUtf16 prove offset+1 < Length before reading.
        ushort value = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref MemoryMarshal.GetReference(data), offset));
        return littleEndian == BitConverter.IsLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value);
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Write16(byte[] data, ref int offset, ushort c, bool littleEndian)
    {
        // ConvertOwned reserves two output bytes per input byte plus two extra.
        // Each UTF-8 input byte emits at most two UTF-16 bytes, so this write
        // is within that one allocation without repeated slice/bounds checks.
        if (littleEndian != BitConverter.IsLittleEndian) c = BinaryPrimitives.ReverseEndianness(c);
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(data), offset), c);
        offset += 2;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WriteUtf8(byte[] target, ref int offset, uint c)
    {
        // One UTF-16 unit emits at most three bytes; a paired surrogate
        // consumes two units and emits four. ConvertOwned reserves three
        // bytes per complete unit, so all these writes are bounded.
        ref byte output = ref MemoryMarshal.GetArrayDataReference(target);
        if (c < 0x80) Unsafe.Add(ref output, offset++) = (byte)c;
        else if (c < 0x800)
        {
            Unsafe.Add(ref output, offset++) = (byte)(0xc0 + ((c >> 6) & 0x1f));
            Unsafe.Add(ref output, offset++) = (byte)(0x80 + (c & 0x3f));
        }
        else if (c < 0x10000)
        {
            Unsafe.Add(ref output, offset++) = (byte)(0xe0 + ((c >> 12) & 0xf));
            Unsafe.Add(ref output, offset++) = (byte)(0x80 + ((c >> 6) & 0x3f));
            Unsafe.Add(ref output, offset++) = (byte)(0x80 + (c & 0x3f));
        }
        else
        {
            Unsafe.Add(ref output, offset++) = (byte)(0xf0 + ((c >> 18) & 7));
            Unsafe.Add(ref output, offset++) = (byte)(0x80 + ((c >> 12) & 0x3f));
            Unsafe.Add(ref output, offset++) = (byte)(0x80 + ((c >> 6) & 0x3f));
            Unsafe.Add(ref output, offset++) = (byte)(0x80 + (c & 0x3f));
        }
    }
}
