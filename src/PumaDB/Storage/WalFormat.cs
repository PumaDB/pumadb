using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PumaDB.Core;

namespace PumaDB.Storage;

// Layout and checksum algorithm: SQLite 3.54.0 src/wal.c, walChecksumBytes,
// walEncodeFrame, walDecodeFrame and WalIndexHdr. File words are big endian;
// index words are native endian (the current macOS targets are little endian).
internal static class WalFormat
{
    internal const uint Magic = 0x377f0682;
    internal const uint Version = 3007000;
    internal const int HeaderSize = 32;
    internal const int FrameHeaderSize = 24;
    internal const int IndexBlockSize = 32768;
    internal const int IndexHeaderSize = 136;
    internal const int FirstBlockPages = 4062;
    internal const long PendingByte = 0x40000000;
    internal const long SharedFirst = PendingByte + 2;
    internal const int SharedSize = 510;
    internal static long FrameOffset(uint frame, int pageSize) => 32L + ((long)frame - 1) * (pageSize + 24);
    internal static uint Big(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadUInt32BigEndian(b[offset..]);
    internal static void PutBig(Span<byte> b, int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(b[offset..], value);
    internal static uint Little(ReadOnlySpan<byte> b, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(b[offset..]);
    internal static void PutLittle(Span<byte> b, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(b[offset..], value);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static (uint, uint) Checksum(ReadOnlySpan<byte> b, bool bigEndian, uint s1 = 0, uint s2 = 0)
    {
        // Frame headers contain exactly two words. Keep their checksum in the
        // caller without inlining the page-size unrolled kernel as well.
        if (b.Length != 8) return ChecksumBlock(b, bigEndian, s1, s2);
        uint first = BinaryPrimitives.ReadUInt32LittleEndian(b);
        uint second = BinaryPrimitives.ReadUInt32LittleEndian(b[4..]);
        if (bigEndian) { first = BinaryPrimitives.ReverseEndianness(first); second = BinaryPrimitives.ReverseEndianness(second); }
        s1 = unchecked(s1 + first + s2);
        s2 = unchecked(s2 + second + s1);
        return (s1, s2);
    }

    private static (uint, uint) ChecksumBlock(ReadOnlySpan<byte> b, bool bigEndian, uint s1, uint s2)
    {
        if ((b.Length & 7) != 0) throw new ArgumentException("WAL checksums require groups of eight bytes.");
        if (b.IsEmpty) return (s1, s2);
        // The complete input is checked before any unaligned loads. Each loop
        // reads whole eight-byte groups; the unrolled branch requires whole
        // 64-byte groups. No read can reach beyond this supplied span.
        ref byte data = ref MemoryMarshal.GetReference(b);
        unchecked
        {
            if (bigEndian == BitConverter.IsLittleEndian)
            {
                // walChecksumBytes selects swapped words once, outside the loop.
                for (int i = 0; i < b.Length; i += 8)
                {
                    s1 += BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i))) + s2;
                    s2 += BinaryPrimitives.ReverseEndianness(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 4))) + s1;
                }
            }
            else if ((b.Length & 63) == 0)
            {
                // SQLite unrolls native-endian database pages in 64-byte groups.
                for (int i = 0; i < b.Length; i += 64)
                {
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 4)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 8)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 12)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 16)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 20)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 24)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 28)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 32)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 36)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 40)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 44)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 48)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 52)) + s1;
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 56)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 60)) + s1;
                }
            }
            else
            {
                for (int i = 0; i < b.Length; i += 8)
                {
                    s1 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i)) + s2;
                    s2 += Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref data, i + 4)) + s1;
                }
            }
        }
        return (s1, s2);
    }

    internal static byte[] EmptyDatabase(int pageSize)
    {
        byte[] page = new byte[pageSize];
        "SQLite format 3\0"u8.CopyTo(page);
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(16), (ushort)(pageSize == 65536 ? 1 : pageSize));
        page[18] = page[19] = 2;
        page[21] = 64; page[22] = page[23] = 32;
        PutBig(page, 24, 1); PutBig(page, 28, 1);
        PutBig(page, 44, 4); PutBig(page, 56, 1);
        PutBig(page, 92, 1); PutBig(page, 96, 3054000);
        page[100] = 13; // Empty sqlite_schema table leaf.
        BinaryPrimitives.WriteUInt16BigEndian(page.AsSpan(105), (ushort)(pageSize == 65536 ? 0 : pageSize));
        return page;
    }

    internal static (int Size, uint Pages, bool Wal, bool ReadOnly) DatabaseHeader(ReadOnlySpan<byte> b, long length)
    {
        if (b.Length < 100 || !b[..16].SequenceEqual("SQLite format 3\0"u8))
            throw new EngineException(ResultCode.NotADatabase, "file is not a database");
        int size = BinaryPrimitives.ReadUInt16BigEndian(b[16..]);
        if (size == 1) size = 65536;
        if (size < 512 || size > 65536 || (size & (size - 1)) != 0 || b[20] > size - 480 ||
            b[21] != 64 || b[22] != 32 || b[23] != 32 || b[19] > 2)
            throw new EngineException(ResultCode.NotADatabase, "file is not a database");
        // prepare.c narrows the schema format to u8 before checking it.
        // Reserved high bits do not make a format-4 database unreadable.
        byte format = (byte)Big(b, 44);
        if (format > 4) throw new EngineException(ResultCode.Error, "unsupported file format");
        if (format is not (0 or 4)) throw new EngineException(ResultCode.Format, "Legacy schema formats 1–3 are not supported.");
        // prepare.c uses only the low two encoding bits; reserved high bits
        // must not reject an otherwise readable native database at open.
        uint count = Big(b, 28);
        if (count == 0 || Big(b, 24) != Big(b, 92))
        {
            // SQLite ignores stale in-header counts. Validate the effective count
            // before narrowing: damaged lengths must report a database error,
            // rather than wrap or escape as an OverflowException.
            long inferred = length / size;
            if (inferred is < 1 or > DatabaseConstants.MaximumPageCount)
                throw new EngineException(ResultCode.Corrupt, "Database page count is outside the format limits.");
            count = (uint)inferred;
        }
        if (count > DatabaseConstants.MaximumPageCount)
            throw new EngineException(ResultCode.Corrupt, "Database page count is outside the format limits.");
        // lockBtree selects the journal reader using byte 19. A future write
        // version only prohibits writes; an understood read version remains
        // usable. The two bytes need not match.
        return (size, count, b[19] == 2, b[18] > 2);
    }
}

internal sealed record WalHeader(uint Change, uint Frames, uint Pages, int PageSize,
    bool BigChecksum, uint Checksum1, uint Checksum2, uint Salt1, uint Salt2)
{
    internal void Encode(Span<byte> b)
    {
        b = b[..48];
        b.Clear();
        WalFormat.PutLittle(b, 0, WalFormat.Version);
        WalFormat.PutLittle(b, 8, Change); b[12] = 1; b[13] = BigChecksum ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt16LittleEndian(b[14..], (ushort)(PageSize == 65536 ? 1 : PageSize));
        WalFormat.PutLittle(b, 16, Frames); WalFormat.PutLittle(b, 20, Pages);
        WalFormat.PutLittle(b, 24, Checksum1); WalFormat.PutLittle(b, 28, Checksum2);
        WalFormat.PutBig(b, 32, Salt1); WalFormat.PutBig(b, 36, Salt2);
        var (s1, s2) = WalFormat.Checksum(b[..40], false);
        WalFormat.PutLittle(b, 40, s1); WalFormat.PutLittle(b, 44, s2);
    }

    internal static WalHeader? Decode(ReadOnlySpan<byte> b, WalHeader? reuse = null)
    {
        if (b[12] != 1) return null;
        var sum = WalFormat.Checksum(b[..40], false);
        if (sum != (WalFormat.Little(b, 40), WalFormat.Little(b, 44))) return null;
        if (WalFormat.Little(b, 0) != WalFormat.Version)
            throw new EngineException(ResultCode.CannotOpen, "unable to open database file");
        int size = BinaryPrimitives.ReadUInt16LittleEndian(b[14..]);
        if (size == 1) size = 65536;
        uint change = WalFormat.Little(b, 8), frames = WalFormat.Little(b, 16), pages = WalFormat.Little(b, 20);
        uint checksum1 = WalFormat.Little(b, 24), checksum2 = WalFormat.Little(b, 28);
        uint salt1 = WalFormat.Big(b, 32), salt2 = WalFormat.Big(b, 36);
        bool bigChecksum = b[13] != 0;
        // A stable snapshot is read several times while acquiring locks. Reuse
        // its immutable value after validating both the bytes and checksum.
        if (reuse is not null && reuse.Change == change && reuse.Frames == frames && reuse.Pages == pages &&
            reuse.PageSize == size && reuse.BigChecksum == bigChecksum && reuse.Checksum1 == checksum1 &&
            reuse.Checksum2 == checksum2 && reuse.Salt1 == salt1 && reuse.Salt2 == salt2)
            return reuse;
        return new(change, frames, pages, size, bigChecksum, checksum1, checksum2, salt1, salt2);
    }
}
