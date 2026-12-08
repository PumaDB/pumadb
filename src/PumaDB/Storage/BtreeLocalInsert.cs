using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    [SkipLocalsInit]
    private void InsertLocalCell<T>(uint page, int h, int slot, int count, int destination, int size,
        long rowid, ReadOnlySpan<byte> record, bool replace, int freeLink, int freeBlock, int freeRemainder, int freeNext)
        where T : struct, ILocalMutation
    {
        byte[]? rented = null;
        Span<byte> cell = size <= 4096 ? stackalloc byte[size] :
            (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
        try
        {
            int at = SqliteVarint.Write(cell, (ulong)record.Length);
            if (T.Table) at += SqliteVarint.Write(cell[at..], unchecked((ulong)rowid));
            record.CopyTo(cell[at..]);
            cell[(at + record.Length)..].Clear();
            if (replace) Pager.PatchPage(page, destination, cell);
            else Pager.PatchPage(page, new InsertCellPatch(h, slot, count, destination, cell,
                freeLink, freeBlock, freeRemainder, freeNext));
        }
        finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }

    [SkipLocalsInit]
    private bool ResizeLocalTableCell(uint page, ReadOnlySpan<byte> bytes, int h, int slot, int count,
        int content, Cell old, long rowid, ReadOnlySpan<byte> record, int size, int usable, ulong maximumPayload)
    {
        if (TryPatchResizedLeafCell(page, bytes, h, slot, count, content, old, rowid, record, size)) return true;
        byte[]? rented = null;
        Span<byte> output = Pager.PageSize <= 4096 ? stackalloc byte[Pager.PageSize] :
            (rented = ArrayPool<byte>.Shared.Rent(Pager.PageSize)).AsSpan(0, Pager.PageSize);
        try { return TryResizeTableCell(page, bytes, output, h, slot, count, content, old, rowid, record, size, usable, maximumPayload); }
        finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }

    // insertCell shifts pointers within the writable page and changes just the
    // affected header/freeblock fields. The cell itself remains an owned span
    // while the pager performs copy-on-write or retires a pinned cache entry.
    private readonly ref struct InsertCellPatch(int h, int slot, int count, int destination, ReadOnlySpan<byte> cell,
        int freeLink, int freeBlock, int freeRemainder, int freeNext) : IPagePatch
    {
        private readonly ReadOnlySpan<byte> _cell = cell;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Validate(int pageSize)
        {
            if (h < 0 || count < 0 || (uint)slot > (uint)count || h > pageSize - 8 - (count + 1) * 2 ||
                destination < 0 || destination > pageSize - _cell.Length ||
                freeLink < 0 || freeLink > pageSize - 2 || freeBlock < 0 || freeBlock > pageSize - 4)
                throw new ArgumentOutOfRangeException(nameof(destination));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(scoped Span<byte> page)
        {
            int pointer = h + 8 + slot * 2;
            page.Slice(pointer, (count - slot) * 2).CopyTo(page[(pointer + 2)..]);
            Put16(page, pointer, destination); Put16(page, h + 3, count + 1);
            if (freeBlock == 0) Put16(page, h + 5, destination);
            else if (freeRemainder < 4)
            { Put16(page, freeLink, freeNext); page[h + 7] += (byte)freeRemainder; }
            else Put16(page, freeBlock + 2, freeRemainder);
            _cell.CopyTo(page[destination..]);
        }
    }
}
