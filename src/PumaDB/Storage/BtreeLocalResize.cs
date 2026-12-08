using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // dropCell + allocateSpace for a replacement whose record width changes.
    // Reuse existing slots first; only defragment when no individual slot fits.
    // The source page remains borrowed until the single pager publication.
    private bool TryResizeTableCell(uint page, ReadOnlySpan<byte> source, Span<byte> output, int h,
        int slot, int count, int content, Cell previous, long rowid, ReadOnlySpan<byte> record,
        int size, int usable, ulong maximumPayload)
    {
        int pointers = h + 8, gap = pointers + count * 2;
        int available = content - gap + source[h + 7] + previous.Size;
        for (int free = U16(source, h + 1); free != 0; free = U16(source, free)) available += U16(source, free + 2);
        if (available < size) return false;
        source.CopyTo(output);
        int changedStart = FreeLocalCell(output, h, previous.Offset, previous.Size, content);
        int changedEnd = previous.Offset + previous.Size;
        int destination = -1, link = h + 1;
        for (int free = U16(output, link); free != 0; link = free, free = U16(output, free))
        {
            int remainder = U16(output, free + 2) - size;
            if (remainder < 0) continue;
            if (remainder < 4)
            {
                if (output[h + 7] > 57) break;
                Put16(output, link, U16(output, free)); output[h + 7] += (byte)remainder; destination = free;
                if (link >= content) { changedStart = Math.Min(changedStart, link); changedEnd = Math.Max(changedEnd, link + 2); }
            }
            else
            {
                Put16(output, free + 2, remainder); destination = free + remainder;
                changedStart = Math.Min(changedStart, free + 2); changedEnd = Math.Max(changedEnd, free + 4);
            }
            break;
        }
        int top = U16(output, h + 5); if (top == 0) top = 65536;
        if (destination < 0 && top - size >= gap)
        { destination = top - size; Put16(output, h + 5, destination); }
        if (destination >= 0)
        {
            WriteReplacement(output.Slice(destination, size), rowid, record); Put16(output, pointers + slot * 2, destination);
            changedStart = Math.Min(changedStart, destination); changedEnd = Math.Max(changedEnd, destination + size);
            // The scratch copy permits ordered freeblock coalescing. Publish
            // only its changed header, pointer and content interval so private
            // storage and a resident cache do not each copy the whole page.
            Pager.PatchPage(page, h, output.Slice(h, 8), pointers + slot * 2,
                output.Slice(pointers + slot * 2, 2), changedStart, output.Slice(changedStart, changedEnd - changedStart));
            return true;
        }
        else
        {
            // Defragment directly from cell spans; avoid Node/Cell[] and owned
            // per-cell records. Header and reserved bytes remain initialized.
            output.Slice(pointers, usable - pointers).Clear();
            Put16(output, h + 1, 0); output[h + 7] = 0;
            int end = usable;
            for (int i = 0; i < count; i++)
            {
                if (i == slot) { end -= size; WriteReplacement(output.Slice(end, size), rowid, record); }
                else
                {
                    Cell cell = ParseTableCell(source, U16(source, pointers + i * 2), true, content, usable, maximumPayload, out _);
                    end -= cell.Size; source.Slice(cell.Offset, cell.Size).CopyTo(output[end..]);
                }
                Put16(output, pointers + i * 2, end);
            }
            Put16(output, h + 5, end);
        }
        Pager.WritePage(page, output);
        return true;

        static void WriteReplacement(Span<byte> cell, long rowid, ReadOnlySpan<byte> record)
        {
            cell.Clear(); int at = SqliteVarint.Write(cell, (ulong)record.Length);
            at += SqliteVarint.Write(cell[at..], unchecked((ulong)rowid)); record.CopyTo(cell[at..]);
        }
    }
}
