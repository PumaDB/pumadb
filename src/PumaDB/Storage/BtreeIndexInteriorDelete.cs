using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // sqlite3BtreeDelete replaces an interior key with its predecessor, then
    // drops that leaf cell. If both payloads are local, the separator size is
    // unchanged and the leaf stays nonempty, no topology or sibling edit is
    // needed. Keep this common path on resident spans instead of rebuilding
    // Node/Cell arrays and every serialized cell on both pages.
    [SkipLocalsInit]
    private bool TryDeleteIndexInteriorLocal(uint parent, int removedSlot, Cell removed, ReadOnlySpan<uint> ancestors,
        int usable, ulong maximumPayload, out bool changed)
    {
        changed = false;
        if (removed.Overflow != 0) return false;
        Span<uint> seen = stackalloc uint[64]; ancestors.CopyTo(seen); int depth = ancestors.Length;
        Span<byte> smallCell = stackalloc byte[512];
        uint page = removed.Child; bool directChild = true;
        while (true)
        {
            CheckPage(page);
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep index predecessor.");
            seen[depth++] = page;
            ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
            int h = page == 1 ? 100 : 0;
            if (bytes[h] == 2) { directChild = false; page = U32(bytes, h + 8); continue; }
            if (bytes[h] != 10) throw Corrupt("Expected an index predecessor leaf.");
            int count = U16(bytes, h + 3);
            if (count == 0) throw Corrupt("Invalid empty index predecessor page.");
            int content = U16(bytes, h + 5); if (content == 0) content = 65536;
            Cell predecessor = ParseIndexCell(bytes, U16(bytes, h + 8 + (count - 1) * 2), true,
                content, usable, maximumPayload, out int payload);
            if (predecessor.Overflow != 0) return false;
            int body = payload - predecessor.Offset + predecessor.Local;
            if (directChild && count > 1 && IndexLeafWouldUnderfill(bytes, h, count, content, predecessor.Size, usable))
            {
                if (TryBalanceThreeIndexLeaves(parent, removedSlot, page, usable, maximumPayload))
                { changed = true; return true; }
                // Preflight reads can recycle a one-page cache even on decline.
                bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
            }
            if (count == 1)
            {
                if (!directChild) return false;
                byte[]? rentedDivider = null;
                Span<byte> divider = body <= smallCell.Length ? smallCell[..body] :
                    (rentedDivider = ArrayPool<byte>.Shared.Rent(body)).AsSpan(0, body);
                try
                {
                    bytes.Slice(predecessor.Offset, body).CopyTo(divider);
                    changed = TryMergeEmptyIndexLeaf(parent, removedSlot, page, usable, maximumPayload, divider);
                    return changed;
                }
                finally { if (rentedDivider is not null) ArrayPool<byte>.Shared.Return(rentedDivider, clearArray: true); }
            }
            if (4 + body != removed.Size) return false;

            byte[]? rentedCell = null;
            Span<byte> cell = removed.Size <= smallCell.Length ? smallCell[..removed.Size] :
                (rentedCell = ArrayPool<byte>.Shared.Rent(removed.Size)).AsSpan(0, removed.Size);
            try
            {
                Put32(cell, 0, removed.Child); bytes.Slice(predecessor.Offset, body).CopyTo(cell[4..]);
                ulong before = Pager.ImageVersion;
                // Consume the borrowed leaf before the parent patch can recycle
                // its buffer. The replacement above owns all bytes it needs.
                DeleteLocalCell(page, bytes, h, count - 1, count, predecessor, content);
                PageReference leaf = Pager.RememberBtreeLayout(page, usable);
                if (leaf.IsCurrent) leaf.RememberIndexRecords();
                Pager.PatchPage(parent, removed.Offset, cell);
                RememberResidentPage(Pager.RememberBtreeLayout(parent, usable));
                if (_recentPage.IsCurrent) _recentPage.RememberIndexRecords();
                if (_indexTail.Page != 0 && _indexTail.Image == before) _indexTail.Image = Pager.ImageVersion;
                changed = true; return true;
            }
            finally
            {
                if (rentedCell is not null) ArrayPool<byte>.Shared.Return(rentedCell, clearArray: true);
            }
        }
    }
}
