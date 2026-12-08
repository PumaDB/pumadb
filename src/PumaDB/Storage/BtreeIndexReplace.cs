using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private PageReference _replacementNonleafIndex;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryReplaceEncodedIndex(uint root, ReadOnlySpan<SqlValue> oldKey,
        ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> newKey, KeyField[] fields)
    {
        if (_replacementNonleafIndex.PageNumber == root && _replacementNonleafIndex.IsCurrent) return false;
        return TryReplaceIndexRootLeaf(root, oldKey, record, newKey, fields);
    }

    // A root leaf bounds the complete index. Combine dropCell/insertCell into
    // one publication. Equal-size cells only reorder their pointer; different
    // sizes use the existing freeblock allocator without changing topology.
    // Only the prepared writer supplies RecordCodec output to this method.
    [SkipLocalsInit]
    private bool TryReplaceIndexRootLeaf(uint root, ReadOnlySpan<SqlValue> oldKey,
        ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> newKey, KeyField[] fields)
    {
        int h = root == 1 ? 100 : 0;
        PageReference hint = _residentPageHints[(int)(root & 7)];
        if (hint.PageNumber == root && hint.IsCurrent && hint.Span[h] != 10)
        { _replacementNonleafIndex = hint; return false; }
        int usable = UsableSize, maximumLocal = (usable - 12) * 64 / 255 - 23;
        if (record.Length > maximumLocal) return false;
        TextEncoding encoding = Encoding; SqliteText.Validate(encoding);
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(root, usable, true, maximumPayload);
        if (bytes[h] != 10) { _replacementNonleafIndex = _recentPage; return false; }
        int count = U16(bytes, h + 3), pointers = h + 8;
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        bool found = TryUseIndexDeletion(root, oldKey, fields, usable, maximumLocal, maximumPayload, encoding, out _, out int oldSlot);
        if (!found) oldSlot = FindLocalIndexSlot(bytes, pointers, count, content, usable, maximumLocal,
            maximumPayload, oldKey, fields, encoding, out found);
        if (!found) return false;
        int offset = U16(bytes, pointers + oldSlot * 2);
        Cell old = ParseIndexCell(bytes, offset, true, content, usable, maximumPayload, out _);
        int size = Math.Max(4, SqliteVarint.Length((ulong)record.Length) + record.Length);
        if (old.Overflow != 0) return false;
        bool duplicate = false;
        int newSlot;
        if (TrySeekPastIndexEnd(root, newKey, fields, encoding, false, usable, maximumPayload, out _, out int endSlot))
            newSlot = endSlot;
        else newSlot = FindLocalIndexSlot(bytes, pointers, count, content, usable, maximumLocal,
            maximumPayload, newKey, fields, encoding, out duplicate);
        if (newSlot < 0 || duplicate && newSlot != oldSlot) return false;
        if (newSlot > oldSlot) newSlot--;
        ulong before;
        if (old.Size != size)
        {
            BeginMutation(); before = Pager.ImageVersion;
            if (!TryPatchResizedLeafCell(root, bytes, h, oldSlot, count, content, old,
                0, record, size, newSlot, index: true)) return false;
        }
        else
        {
            byte[]? rented = null;
            Span<byte> cell = size <= 4096 ? stackalloc byte[size] :
                (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
            try
            {
                int at = SqliteVarint.Write(cell, (ulong)record.Length);
                record.CopyTo(cell[at..]); cell[(at + record.Length)..].Clear();
                BeginMutation(); before = Pager.ImageVersion;
                Pager.PatchPage(root, new ReorderCellPatch(pointers + oldSlot * 2, pointers + newSlot * 2, offset, cell));
            }
            finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
        }
        RememberResidentPage(Pager.RememberBtreeLayout(root, usable));
        if (_recentPage.IsCurrent) _recentPage.RememberIndexRecords();
        RememberIndexDeletion(root, _recentPage, oldSlot, count);
        if (_tablePosition.Page != 0 && _tablePosition.Root != root && _tablePosition.Image == before)
            _tablePosition.Image = Pager.ImageVersion;
        if (_otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == before)
            _otherTablePosition.Image = Pager.ImageVersion;
        RememberIndexTail(root, root, fields);
        return true;
    }

    private static int FindLocalIndexSlot(ReadOnlySpan<byte> bytes, int pointers, int count, int content,
        int usable, int maximumLocal, ulong maximumPayload, ReadOnlySpan<SqlValue> key,
        KeyField[] fields, TextEncoding encoding, out bool found)
    {
        int low = 0, high = count;
        bool firstInteger = !key.IsEmpty && key[0].Type == StorageClass.Integer;
        long integerKey = firstInteger ? key[0].Integer : 0;
        bool descending = fields.Length > 0 && fields[0].Descending;
        found = false;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (!TryLocalIndexRecord(bytes, U16(bytes, pointers + middle * 2), true, content, usable,
                maximumLocal, maximumPayload, out int at, out int length)) return -1;
            int compared;
            if (firstInteger && BtreeRecordComparer.TryCompareFirstInteger(bytes[at..usable], integerKey, out compared))
            {
                if (compared == 0) compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(at, length),
                    key, fields, encoding, prefixOnly: false, firstIntegerEqual: true);
                else if (descending) compared = -compared;
            }
            else compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(at, length), key, fields, encoding, prefixOnly: false);
            if (compared == 0) { found = true; return middle; }
            if (compared < 0) low = middle + 1; else high = middle;
        }
        return low;
    }

    private readonly ref struct ReorderCellPatch(int oldPointer, int newPointer, int offset, ReadOnlySpan<byte> cell) : IPagePatch
    {
        private readonly ReadOnlySpan<byte> _cell = cell;
        public void Validate(int pageSize)
        {
            if (oldPointer < 0 || oldPointer > pageSize - 2 || newPointer < 0 || newPointer > pageSize - 2 ||
                offset < 0 || offset > pageSize - _cell.Length)
                throw new ArgumentOutOfRangeException(nameof(offset));
        }
        public void Apply(scoped Span<byte> page)
        {
            if (newPointer < oldPointer)
                page.Slice(newPointer, oldPointer - newPointer).CopyTo(page[(newPointer + 2)..]);
            else if (newPointer > oldPointer)
                page.Slice(oldPointer + 2, newPointer - oldPointer).CopyTo(page[oldPointer..]);
            Put16(page, newPointer, offset); _cell.CopyTo(page[offset..]);
        }
    }
}
