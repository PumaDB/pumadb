using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private interface ILocalMutation
    {
        static abstract bool Table { get; }
        static abstract bool Delete { get; }
    }
    private readonly struct TableInsert : ILocalMutation { public static bool Table => true; public static bool Delete => false; }
    private readonly struct TableDelete : ILocalMutation { public static bool Table => true; public static bool Delete => true; }
    private readonly struct IndexInsert : ILocalMutation { public static bool Table => false; public static bool Delete => false; }
    private readonly struct IndexDelete : ILocalMutation { public static bool Table => false; public static bool Delete => true; }

    // Keep ordinary multi-page working sets from repeatedly colliding while
    // retaining a fixed bound independent of database size. Every hit still
    // proves page identity, content version and the current validation layout.
    private const int ResidentHintCount = 64;
    [InlineArray(ResidentHintCount)]
    private struct ResidentPageHints { private PageReference _first; }
    private ResidentPageHints _residentPageHints;
    private PageReference _recentPage;
    private PageReference RememberResidentPage(PageReference page)
    {
        if (page.PageNumber != 0) _residentPageHints[(int)(page.PageNumber & (ResidentHintCount - 1))] = page;
        return _recentPage = page;
    }
    // Consume the proven bytes immediately. Combining validation and borrowing
    // avoids rechecking the same resident version in layout, record and Span
    // accessors without introducing an unchecked page accessor.
    private ReadOnlySpan<byte> ReadValidatedBytes(uint page, int usable, bool index = false, ulong maximumPayload = 0, uint pageCount = 0)
    {
        // A seek may pass the count from its immediately preceding CheckPage.
        // The span is consumed before another pager operation or callback.
        uint pages = pageCount == 0 ? Pager.PageCount : pageCount;
        if (_recentPage.PageNumber == page && _recentPage.TryGetBtreeSpan(pages, usable, index, out var bytes)) return bytes;
        PageReference hint = _residentPageHints[(int)(page & (ResidentHintCount - 1))];
        if (hint.PageNumber == page && hint.TryGetBtreeSpan(pages, usable, index, out bytes))
        { _recentPage = hint; return bytes; }
        return (index ? ReadValidatedIndexPage(page, usable, maximumPayload) : ReadValidatedPage(page, usable)).Span;
    }
    private PageReference ReadValidatedPage(uint page, int usable)
    {
        uint pages = Pager.PageCount;
        if (_recentPage.PageNumber == page && _recentPage.HasBtreeLayout(pages, usable)) return _recentPage;
        PageReference hint = _residentPageHints[(int)(page & (ResidentHintCount - 1))];
        if (hint.PageNumber == page && hint.HasBtreeLayout(pages, usable)) return _recentPage = hint;
        PageReference reference = Pager.ReferencePage(page);
        if (reference.HasBtreeLayout(pages, usable)) return RememberResidentPage(reference);
        _ = ValidateNode(page, reference.Span, usable); // Complete freeblock, overlap, rowid and cell validation on first visit.
        reference.RememberBtreeLayout(pages, usable);
        return RememberResidentPage(reference);
    }

    private PageReference ReadValidatedIndexPage(uint page, int usable, ulong maximumPayload)
    {
        PageReference reference = ReadValidatedPage(page, usable);
        ValidateIndexRecords(reference, page, usable, maximumPayload);
        return reference;
    }

    private static void ValidateIndexRecords(PageReference reference, uint page, int usable, ulong maximumPayload)
    {
        if (reference.HasIndexRecords) return;
        ReadOnlySpan<byte> bytes = reference.Span; int h = page == 1 ? 100 : 0;
        if (bytes[h] is not (2 or 10)) throw Corrupt("Expected an index B-tree.");
        bool leaf = bytes[h] == 10; int pointers = h + (leaf ? 8 : 12), count = U16(bytes, h + 3);
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        for (int i = 0; i < count; i++)
        {
            Cell cell = ParseIndexCell(bytes, U16(bytes, pointers + i * 2), leaf, content, usable, maximumPayload, out int payload);
            if (cell.Overflow == 0) BtreeRecordComparer.ValidateRecord(bytes.Slice(payload, cell.Local));
        }
        reference.RememberIndexRecords();
    }

    // Mirrors btree.c's initialized MemPage / insertCell / dropCell paths.
    // Splits, overflow cells and structural deletion retain the balancing path.
    // Layout validation survives only our proven local edits and resident versions;
    // direct pager writes, eviction, rollback and changed snapshots invalidate it.
    [SkipLocalsInit] // Only initialized cell/header/pointer ranges are published below.
    private bool TryLocalMutation<T>(uint root, long rowid, ReadOnlySpan<byte> record, KeyField[]? fields,
        out bool changed, ReadOnlySpan<SqlValue> key = default) where T : struct, ILocalMutation
    {
        // Native table/index movement and insertion/deletion have separate hot
        // paths. Value-type specialization lets the JIT erase the other modes
        // here while keeping one implementation of their shared invariants.
        bool table = T.Table, delete = T.Delete;
        changed = false;
        int usable = UsableSize;
        int maximumLocal = (usable - 12) * 64 / 255 - 23;
        if (!delete && LocalPayload(record.Length, table, usable) != record.Length) return false;
        TextEncoding encoding = table ? TextEncoding.Utf8 : Encoding;
        bool firstInteger = !key.IsEmpty && key[0].Type == StorageClass.Integer;
        long integerKey = firstInteger ? key[0].Integer : 0;
        bool descendingFirst = fields is { Length: > 0 } && fields[0].Descending;
        if (!table) SqliteText.Validate(encoding);
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        ulong beforeImage = Pager.ImageVersion;
        uint page = root, parent = 0; int parentSlot = 0; long? lower = null, upper = null;
        bool positionedIndex = !table && !delete && !key.IsEmpty && HasIndexInsertion(root, key, fields);
        int indexSlot = -1; bool rightmostIndex = true;
        uint deletePage = 0; int deleteSlot = -1;
        bool positionedDelete = !table && delete && fields is not null &&
            TryUseIndexDeletion(root, key, fields, usable, maximumLocal, maximumPayload, encoding, out deletePage, out deleteSlot);
        if (positionedDelete)
        {
            page = deletePage; indexSlot = deleteSlot;
            parent = _indexDeleteParent; parentSlot = _indexDeleteParentSlot;
            rightmostIndex = _indexTail.Root == root && _indexTail.Page == page && _indexTail.Image == beforeImage;
        }
        else if (positionedIndex)
        {
            page = _indexInsertPosition!.Page; indexSlot = _indexInsertPosition.Slot;
            rightmostIndex = _indexTail.Root == root && _indexTail.Page == page && _indexTail.Image == beforeImage;
        }
        else if (!table && !delete && !key.IsEmpty &&
            TrySeekPastIndexEnd(root, key, fields, encoding, false, usable, maximumPayload, out uint lastPage, out int lastSlot))
        { page = lastPage; indexSlot = lastSlot; }
        if (table && HasTablePosition(root, rowid))
        { page = _tablePosition.Page; lower = _tablePosition.Lower; upper = _tablePosition.Upper; }
        Span<uint> seen = stackalloc uint[64]; int depth = 0;
        while (true)
        {
            CheckPage(page);
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
            seen[depth++] = page;
            ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable, !table, maximumPayload);
            int h = page == 1 ? 100 : 0; byte flags = bytes[h];
            if (table ? flags is not (5 or 13) : flags is not (2 or 10))
                throw Corrupt(table ? "Expected a rowid table B-tree." : "Expected an index B-tree.");
            bool leaf = flags is 10 or 13;
            int count = U16(bytes, h + 3), pointers = h + (leaf ? 8 : 12);
            int content = U16(bytes, h + 5); if (content == 0) content = 65536;
            int low = 0, high = count, comparison = 1;
            Cell candidate = default;
            if (table)
            {
                low = TableSlot(bytes, root, page, pointers, count, leaf, usable, rowid, out bool matches);
                comparison = matches ? 0 : 1;
                if (low < count) candidate = ParseTableCell(bytes, U16(bytes, pointers + low * 2), leaf, content, usable, maximumPayload, out _);
            }
            else if (indexSlot >= 0) { low = indexSlot; if (positionedDelete) comparison = 0; }
            else while (low < high)
            {
                int middle = (low + high) / 2, offset = U16(bytes, pointers + middle * 2);
                if (!TryLocalIndexRecord(bytes, offset, leaf, content, usable, maximumLocal, maximumPayload, out int payloadOffset, out int payloadLength)) return false;
                int compared;
                if (firstInteger && BtreeRecordComparer.TryCompareFirstInteger(bytes[payloadOffset..usable], integerKey, out compared))
                {
                    if (compared == 0)
                        compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(payloadOffset, payloadLength),
                            key, fields, encoding, prefixOnly: false, firstIntegerEqual: true);
                    else if (descendingFirst) compared = -compared;
                }
                else compared = key.IsEmpty ? BtreeRecordComparer.Compare(bytes.Slice(payloadOffset, payloadLength), record, fields, encoding)
                    : BtreeRecordComparer.CompareValidatedValues(bytes.Slice(payloadOffset, payloadLength), key, fields, encoding, prefixOnly: false);
                // Full index keys include their unique suffix. As in
                // sqlite3BtreeIndexMoveto, equality ends this exact-key seek;
                // public prefix seeks still find the leftmost matching entry.
                if (compared == 0) { low = middle; comparison = 0; break; }
                if (compared < 0) low = middle + 1;
                else { high = middle; comparison = compared; }
            }
            if (!table && low < count) candidate = ParseIndexCell(bytes, U16(bytes, pointers + low * 2), leaf, content, usable, maximumPayload, out _);
            bool equal = low < count && comparison == 0;
            if (!leaf)
            {
                if (!table && equal)
                    return !delete || TryDeleteIndexInteriorLocal(page, low, candidate, seen[..depth], usable, maximumPayload, out changed);
                if (table)
                {
                    if (low > 0) lower = TableKeyAt(bytes, pointers, low - 1, false, usable);
                    if (low < count) upper = candidate.RowId;
                }
                if (!table) rightmostIndex &= low == count;
                parent = page; parentSlot = low;
                page = low < count ? candidate.Child : U32(bytes, h + 8);
                continue;
            }
            if (table) RememberTablePosition(root, page, lower, upper, rowid, low, equal, count);
            if (delete && !equal || !table && !delete && equal) return true;
            if (equal && candidate.Overflow != 0) return false;
            if (!table && delete && parent != 0 && count > 1 &&
                IndexLeafWouldUnderfill(bytes, h, count, content, candidate.Size, usable))
            {
                if (TryBalanceThreeIndexLeaves(parent, parentSlot, page, usable, maximumPayload, low))
                { changed = true; return true; }
                bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
            }
            if (delete && count == 1 && page != root)
            {
                if (table || !TryMergeEmptyIndexLeaf(parent, parentSlot, page, usable, maximumPayload)) return false;
                changed = true; return true;
            }

            int size = delete ? 0 : Math.Max(4, SqliteVarint.Length((ulong)record.Length) +
                (table ? SqliteVarint.Length(unchecked((ulong)rowid)) : 0) + record.Length);
            int destination = equal ? candidate.Offset : content - size;
            int freeLink = 0, freeBlock = 0, freeRemainder = 0;
            if (!delete && !equal && pointers + (count + 1) * 2 <= content)
            {
                // allocateSpace/pageFindSlot prefer reusable freeblocks before
                // consuming the cell-content gap or defragmenting the page.
                int link = h + 1;
                for (int free = U16(bytes, link); free != 0; link = free, free = U16(bytes, free))
                {
                    int remainder = U16(bytes, free + 2) - size;
                    if (remainder < 0) continue;
                    if (remainder < 4 && bytes[h + 7] > 57) break;
                    freeLink = link; freeBlock = free; freeRemainder = remainder;
                    destination = remainder < 4 ? free : free + remainder;
                    break;
                }
            }
            if (!delete && !equal && destination < pointers + (count + 1) * 2) return false;

            if (delete)
                DeleteLocalCell(page, bytes, h, low, count, candidate, content);
            else if (equal && size != candidate.Size)
            {
                if (!ResizeLocalTableCell(page, bytes, h, low, count, content, candidate, rowid, record, size, usable, maximumPayload))
                    return false;
            }
            else
                InsertLocalCell<T>(page, h, low, count, destination, size, rowid, record, equal,
                    freeLink, freeBlock, freeRemainder, freeBlock == 0 ? 0 : U16(bytes, freeBlock));
            RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
            if (!table && _recentPage.IsCurrent) _recentPage.RememberIndexRecords();
            if (_indexDeleteImage == beforeImage) _indexDeleteImage = Pager.ImageVersion;
            if (!table && delete) RememberIndexDeletion(root, _recentPage, low, count - 1, parent, parentSlot);
            if (table)
            {
                PreserveOtherLocalTablePosition(root, page, beforeImage);
                RememberTablePosition(root, page, lower, upper, rowid, low, !delete, count + (delete ? -1 : equal ? 0 : 1));
            }
            // A local leaf edit changes no parent or sibling topology.
            if (_indexTail.Page != 0 && _indexTail.Image == beforeImage) _indexTail.Image = Pager.ImageVersion;
            if (!table && rightmostIndex) RememberIndexTail(root, page, fields);
            changed = true;
            return true;
        }
    }

    private void DeleteLocalCell(uint number, ReadOnlySpan<byte> source,
        int h, int slot, int count, Cell cell, int content)
    {
        // freeSpace computes links from the validated old image before making
        // it writable. dropCell can then shift pointers within each private
        // image, without staging a second copy of the entire pointer prefix.
        int start = cell.Offset, end = start + cell.Size;
        int next = U16(source, h + 1), previous = 0, fragments = source[h + 7];
        while (next != 0 && next < start) { previous = next; next = U16(source, next); }
        if (next != 0 && next - end <= 3)
        {
            fragments -= next - end; end = next + U16(source, next + 2); next = U16(source, next);
        }
        if (previous != 0 && start - (previous + U16(source, previous + 2)) <= 3)
        {
            fragments -= start - (previous + U16(source, previous + 2));
            start = previous;
        }
        if (fragments < 0) throw Corrupt("Invalid B-tree fragment accounting.");
        Pager.PatchPage(number, new DeleteCellPatch(h, slot, count, cell.Offset, cell.Size,
            start, end, next, previous, fragments, start == content));
    }

    private readonly struct DeleteCellPatch(int h, int slot, int count, int offset, int size,
        int start, int end, int next, int previous, int fragments, bool reclaimContent) : IPagePatch
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Validate(int pageSize)
        {
            if (h < 0 || count <= 0 || (uint)slot >= (uint)count || h > pageSize - 8 - count * 2 ||
                offset < 0 || size < 4 || offset > pageSize - size || previous < 0 || previous > pageSize - 4)
                throw new ArgumentOutOfRangeException(nameof(offset));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(scoped Span<byte> page)
        {
            int pointer = h + 8 + slot * 2;
            page.Slice(pointer + 2, (count - slot - 1) * 2).CopyTo(page[pointer..]);
            Put16(page, h + 3, count - 1);
            // Retain the existing erased-byte contract, including when the
            // freed range immediately joins contiguous page space.
            page.Slice(offset, size).Clear();
            if (start == previous)
            { Put16(page, previous, next); Put16(page, previous + 2, end - start); }
            else
            {
                Put16(page, previous == 0 ? h + 1 : previous, start);
                Put16(page, offset, next); Put16(page, offset + 2, end - start);
            }
            page[h + 7] = (byte)fragments;
            if (reclaimContent) { Put16(page, h + 1, next); Put16(page, h + 5, end); }
        }
    }

    private static int FreeLocalCell(Span<byte> page, int h, int start, int size, int content)
    {
        // freeSpace(): ordered freeblocks coalesce across at most three fragment
        // bytes. A block at the content boundary becomes contiguous free space.
        int link = h + 1, next = U16(page, link), previous = 0, end = start + size;
        while (next != 0 && next < start) { previous = next; link = next; next = U16(page, next); }
        page.Slice(start, size).Clear();
        int changedStart = previous == 0 ? start : previous;
        int fragments = page[h + 7];
        if (next != 0 && next - end <= 3)
        {
            fragments -= next - end;
            end = next + U16(page, next + 2); next = U16(page, next);
        }
        if (previous != 0 && start - (previous + U16(page, previous + 2)) <= 3)
        {
            fragments -= start - (previous + U16(page, previous + 2));
            start = previous;
            Put16(page, start, next); Put16(page, start + 2, end - start);
        }
        else
        {
            Put16(page, link, start); Put16(page, start, next); Put16(page, start + 2, end - start);
        }
        if (fragments < 0) throw Corrupt("Invalid B-tree fragment accounting.");
        page[h + 7] = (byte)fragments;
        if (start == content) { Put16(page, h + 1, next); Put16(page, h + 5, end); }
        return changedStart;
    }
}
