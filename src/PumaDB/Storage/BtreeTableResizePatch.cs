using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // Native dropCell/allocateSpace edit the free list and the replacement cell,
    // not the intervening payloads. Model the freed block without copying a
    // whole page; only defragmentation needs the existing scratch-page fallback.
    [SkipLocalsInit]
    private bool TryPatchResizedLeafCell(uint page, ReadOnlySpan<byte> source, int h, int slot,
        int count, int content, Cell old, long rowid, ReadOnlySpan<byte> record, int size,
        int newSlot = -1, bool index = false)
    {
        int start = old.Offset, end = start + old.Size;
        int first = U16(source, h + 1), next = first, previous = 0, fragments = source[h + 7];
        while (next != 0 && next < start) { previous = next; next = U16(source, next); }
        if (next != 0 && next - end <= 3)
        { fragments -= next - end; end = next + U16(source, next + 2); next = U16(source, next); }
        if (previous != 0 && start - (previous + U16(source, previous + 2)) <= 3)
        { fragments -= start - (previous + U16(source, previous + 2)); start = previous; }
        if (fragments < 0) throw Corrupt("Invalid B-tree fragment accounting.");

        bool reclaim = start == content;
        var freed = new FreedCellPatch(h, old.Offset, old.Size, start, end, next, previous, fragments, reclaim);
        int destination = -1, freeLink = h + 1, freeBlock = 0, remainder = 0, freeNext = 0;
        // Read the virtual list after freeSpace. Only the coalesced block and
        // its predecessor link differ from the original validated page.
        int head = reclaim ? next : previous == 0 ? start : first;
        for (int free = head; free != 0;)
        {
            int following = free == start ? next : free == previous ? start : U16(source, free);
            int length = free == start ? end - start : U16(source, free + 2);
            int left = length - size;
            if (left >= 0)
            {
                if (left < 4 && fragments > 57) break;
                freeBlock = free; remainder = left; freeNext = following;
                destination = left < 4 ? free : free + left;
                break;
            }
            freeLink = free; free = following;
        }
        if (destination < 0)
        {
            int top = reclaim ? end : content;
            if (top - size < h + 8 + count * 2) return false;
            destination = top - size;
        }

        byte[]? rented = null;
        Span<byte> cell = size <= 4096 ? stackalloc byte[size] :
            (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
        try
        {
            int at = SqliteVarint.Write(cell, (ulong)record.Length);
            if (!index) at += SqliteVarint.Write(cell[at..], unchecked((ulong)rowid));
            record.CopyTo(cell[at..]); cell[(at + record.Length)..].Clear();
            Pager.PatchPage(page, new ResizeCellPatch(freed, h + 8 + slot * 2,
                h + 8 + (newSlot < 0 ? slot : newSlot) * 2, destination, cell,
                freeLink, freeBlock, remainder, freeNext));
            return true;
        }
        finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }

    private readonly struct FreedCellPatch(int h, int offset, int size, int start, int end,
        int next, int previous, int fragments, bool reclaim)
    {
        internal int Header => h;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Validate(int pageSize)
        {
            if (h < 0 || h > pageSize - 8 || offset < 0 || size < 4 || offset > pageSize - size ||
                start < 0 || start > pageSize - 4 || end < start || end > pageSize ||
                previous < 0 || previous > pageSize - 4)
                throw new ArgumentOutOfRangeException(nameof(offset));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal void Apply(Span<byte> page)
        {
            page.Slice(offset, size).Clear();
            if (start == previous)
            { Put16(page, previous, next); Put16(page, previous + 2, end - start); }
            else
            {
                Put16(page, previous == 0 ? h + 1 : previous, start);
                Put16(page, offset, next); Put16(page, offset + 2, end - start);
            }
            page[h + 7] = (byte)fragments;
            if (reclaim) { Put16(page, h + 1, next); Put16(page, h + 5, end); }
        }
    }

    private readonly ref struct ResizeCellPatch(FreedCellPatch freed, int oldPointer, int pointer, int destination,
        ReadOnlySpan<byte> cell, int freeLink, int freeBlock, int remainder, int freeNext) : IPagePatch
    {
        private readonly ReadOnlySpan<byte> _cell = cell;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Validate(int pageSize)
        {
            freed.Validate(pageSize);
            if (oldPointer < 0 || oldPointer > pageSize - 2 || pointer < 0 || pointer > pageSize - 2 ||
                destination < 0 || destination > pageSize - _cell.Length ||
                freeLink < 0 || freeLink > pageSize - 2 || freeBlock < 0 || freeBlock > pageSize - 4)
                throw new ArgumentOutOfRangeException(nameof(destination));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(scoped Span<byte> page)
        {
            freed.Apply(page);
            int h = freed.Header;
            if (freeBlock == 0) Put16(page, h + 5, destination);
            else if (remainder < 4)
            { Put16(page, freeLink, freeNext); page[h + 7] += (byte)remainder; }
            else Put16(page, freeBlock + 2, remainder);
            if (pointer < oldPointer)
                page.Slice(pointer, oldPointer - pointer).CopyTo(page[(pointer + 2)..]);
            else if (pointer > oldPointer)
                page.Slice(oldPointer + 2, pointer - oldPointer).CopyTo(page[oldPointer..]);
            Put16(page, pointer, destination);
            _cell.CopyTo(page[destination..]);
        }
    }
}
