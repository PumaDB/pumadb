using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // OP_NoConflict leaves a proven absent prefix and cursor slot for
    // OP_IdxInsert. On a leaf with a contiguous gap, insertCell needs neither
    // another tree descent nor the general mutation loop's traversal state.
    private bool TryInsertPositionedIndex(uint root, ReadOnlySpan<byte> record,
        KeyField[]? fields, ReadOnlySpan<SqlValue> key)
    {
        if (key.IsEmpty || !HasIndexInsertion(root, key, fields)) return false;
        int usable = UsableSize;
        if (record.Length > (usable - 12) * 64 / 255 - 23) return false;
        uint page = _indexInsertPosition!.Page;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
        int h = page == 1 ? 100 : 0;
        if (bytes[h] != 10 || U16(bytes, h + 1) != 0) return false;
        int count = U16(bytes, h + 3), slot = _indexInsertPosition.Slot;
        if ((uint)slot > (uint)count) return false;
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        int size = Math.Max(4, SqliteVarint.Length((ulong)record.Length) + record.Length), destination = content - size;
        if (destination < h + 8 + (count + 1) * 2) return false;
        ulong before = Pager.ImageVersion;
        Pager.PatchPage(page, new PositionedIndexCellPatch(h, slot, count, destination, size, record));
        RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
        if (_recentPage.IsCurrent) _recentPage.RememberIndexRecords();
        if (_indexDeleteImage == before) _indexDeleteImage = Pager.ImageVersion;
        if (_indexTail.Page != 0 && _indexTail.Image == before) _indexTail.Image = Pager.ImageVersion;
        return true;
    }

    private readonly ref struct PositionedIndexCellPatch(int h, int slot, int count, int destination,
        int size, ReadOnlySpan<byte> record) : IPagePatch
    {
        private readonly ReadOnlySpan<byte> _record = record;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Validate(int pageSize)
        {
            if (h < 0 || count < 0 || (uint)slot > (uint)count || h > pageSize - 8 - (count + 1) * 2 ||
                size < 4 || destination < h + 8 + (count + 1) * 2 || destination > pageSize - size)
                throw new ArgumentOutOfRangeException(nameof(destination));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(scoped Span<byte> page)
        {
            Span<byte> cell = page.Slice(destination, size);
            int at = SqliteVarint.Write(cell, (ulong)_record.Length);
            _record.CopyTo(cell[at..]); cell[(at + _record.Length)..].Clear();
            int pointer = h + 8 + slot * 2;
            if (slot != count) page.Slice(pointer, (count - slot) * 2).CopyTo(page[(pointer + 2)..]);
            Put16(page, pointer, destination); Put16(page, h + 3, count + 1); Put16(page, h + 5, destination);
        }
    }
}
