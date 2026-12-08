using System.Buffers.Binary;
using System.Text;
using PumaDB.Extensions;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // Test-only equivalent of fts5_index.c's debug functions. Every field is
    // decoded from the supplied bytes, including continuation and index pages.
    private static string DecodeFtsPage(long id, ReadOnlySpan<byte> blob, bool detailNone)
    {
        int segment = (int)((id >> 37) & 65535), height = (int)((id >> 31) & 31);
        int page = (int)(id & 0x7fffffff);
        bool dlidx = (id & (1L << 36)) != 0, tombstone = (id & (1L << 53)) != 0;
        if (segment == 0 && !dlidx && !tombstone) return DecodeFtsMetadata(id, blob);
        var output = new StringBuilder($"{{{(dlidx ? "dlidx " : "")}{(tombstone ? "tombstone " : "")}segid={segment} h={height} pgno={page}}}");
        // SQLite's fixture appends its normal zero padding before decoding.
        // The logical page length still bounds every loop and term copy.
        byte[] padded = new byte[blob.Length + 16];
        blob.CopyTo(padded);
        ReadOnlySpan<byte> data = padded;
        int length = blob.Length;
        if (dlidx)
        {
            int at = 1;
            int leaf = DebugInt(data, ref at);
            long rowid = unchecked((long)DebugVarint(data, ref at));
            output.Append($" {leaf}({rowid})");
            while (at < length)
            {
                int start = at;
                while (at < length && data[at] == 0) at++;
                if (at == length) break;
                leaf += at - start + 1;
                rowid = unchecked(rowid + (long)DebugVarint(data, ref at));
                output.Append($" {leaf}({rowid})");
            }
        }
        else if (tombstone)
        {
            output.Append(" nElem=").Append(unchecked((int)BinaryPrimitives.ReadUInt32BigEndian(data[4..])));
            if (data[1] != 0) output.Append(" 0");
            int width = data[0] == 4 ? 4 : 8;
            for (int at = 8; at <= length - width; at += width)
            {
                ulong value = width == 4 ? BinaryPrimitives.ReadUInt32BigEndian(data[at..]) : BinaryPrimitives.ReadUInt64BigEndian(data[at..]);
                if (value != 0) output.Append(' ').Append(unchecked((long)value));
            }
        }
        else
        {
            if (length < 4) return "corrupt";
            int leaf = BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
            if (leaf > length) throw FtsVarint.Corrupt();
            int index = leaf, first = 0;
            if (index < length) { int peek = index; first = DebugInt(data, ref peek); }
            int offset = detailNone ? 4 : BinaryPrimitives.ReadUInt16BigEndian(data);
            if (!detailNone)
            {
                if (offset == 0) offset = first == 0 ? leaf : first;
                if (offset > length) throw FtsVarint.Corrupt();
                DebugPositions(output, data, 4, offset);
            }
            int boundary = first == 0 ? leaf : first;
            if (boundary > length) throw FtsVarint.Corrupt();
            DebugDocuments(output, data, offset, boundary, detailNone);
            byte[] term = [];
            int termOffset = 0;
            while (index < length)
            {
                bool firstTerm = index == leaf;
                termOffset = checked(termOffset + DebugInt(data, ref index));
                int end = leaf;
                if (index < length) { int peek = index; end = checked(termOffset + DebugInt(data, ref peek)); }
                if (end > leaf || termOffset < 0 || termOffset >= length) throw FtsVarint.Corrupt();
                offset = termOffset;
                int keep = firstTerm ? 0 : DebugInt(data, ref offset);
                int append = DebugInt(data, ref offset);
                if (keep < 0 || keep > term.Length || append < 0 || offset > length - append) throw FtsVarint.Corrupt();
                byte[] next = new byte[checked(keep + append)];
                term.AsSpan(0, keep).CopyTo(next);
                data.Slice(offset, append).CopyTo(next.AsSpan(keep));
                term = next;
                output.Append(" term=").Append(Encoding.UTF8.GetString(term).Replace("\0", "\\0", StringComparison.Ordinal));
                DebugDocuments(output, data, offset + append, end, detailNone);
            }
        }
        return output.ToString();
    }

    private static ulong DebugVarint(ReadOnlySpan<byte> data, ref int at)
    {
        if ((uint)at >= (uint)data.Length) throw FtsVarint.Corrupt();
        return FtsVarint.Read(data, ref at, true);
    }

    private static int DebugInt(ReadOnlySpan<byte> data, ref int at) => (int)(DebugVarint(data, ref at) & 0x7fffffff);

    private static void DebugPositions(StringBuilder output, ReadOnlySpan<byte> data, int at, int end)
    {
        while (at < end) output.Append(' ').Append(DebugInt(data, ref at));
    }

    private static void DebugDocuments(StringBuilder output, ReadOnlySpan<byte> data, int at, int end, bool detailNone)
    {
        long rowid = 0;
        while (at < end)
        {
            rowid = unchecked(rowid + (long)DebugVarint(data, ref at));
            if (detailNone)
            {
                output.Append(' ').Append(rowid);
                if (at < end && data[at] == 0)
                {
                    at++;
                    if (at < end && data[at] == 0) { at++; output.Append('+'); }
                    else output.Append('*');
                }
            }
            else
            {
                output.Append(" id=").Append(rowid);
                if (at >= end) break;
                int size = DebugInt(data, ref at);
                if (size < 0) throw FtsVarint.Corrupt();
                output.Append(" nPos=").Append(size >> 1);
                if ((size & 1) != 0) output.Append('*');
                int stop = at + Math.Min(end - at, size >> 1);
                DebugPositions(output, data, at, stop);
                at = stop;
            }
        }
    }
}
