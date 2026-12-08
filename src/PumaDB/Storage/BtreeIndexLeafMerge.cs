using System.Buffers;
using System.Runtime.CompilerServices;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // balance_nonroot combines an empty index leaf, its divider and one sibling.
    // Keep this bounded case on serialized cells. The general balancer handles
    // overflow ownership, full siblings, auto-vacuum and an empty parent/root.
    [SkipLocalsInit]
    private bool TryMergeEmptyIndexLeaf(uint parent, int child, uint empty, int usable,
        ulong maximumPayload, ReadOnlySpan<byte> replacementDivider = default)
    {
        if (parent == 0 || AutoVacuum) return false;
        byte[]? rented = null;
        int workspaceSize = Pager.PageSize * 2;
        Span<byte> workspace = workspaceSize <= 8192 ? stackalloc byte[workspaceSize] :
            (rented = ArrayPool<byte>.Shared.Rent(workspaceSize)).AsSpan(0, workspaceSize);
        try
        {
            // Own the parent before loading its sibling: a one-page cache may
            // recycle every borrowed page during the preflight reads.
            Span<byte> parentBytes = workspace[..Pager.PageSize], merged = workspace[Pager.PageSize..];
            ReadValidatedBytes(parent, usable, true, maximumPayload).CopyTo(parentBytes);
            int h = parent == 1 ? 100 : 0, pointers = h + 12;
            if (parentBytes[h] != 2) throw Corrupt("Expected an index parent.");
            int count = U16(parentBytes, h + 3);
            if (count < 2) return false;
            if ((uint)child > (uint)count) throw Corrupt("Invalid empty index child.");
            uint childPage = child < count ? U32(parentBytes, U16(parentBytes, pointers + child * 2)) : U32(parentBytes, h + 8);
            if (childPage != empty) throw Corrupt("Index parent does not reference its empty child.");
            bool siblingOnRight = child < count;
            int separator = siblingOnRight ? child : child - 1;
            int siblingSlot = siblingOnRight ? child + 1 : child - 1;
            uint sibling = siblingSlot < count ? U32(parentBytes, U16(parentBytes, pointers + siblingSlot * 2)) : U32(parentBytes, h + 8);
            if (sibling == parent || sibling == empty || sibling == 1) throw Corrupt("Cyclic index sibling.");
            CheckPage(sibling);
            int parentContent = U16(parentBytes, h + 5); if (parentContent == 0) parentContent = 65536;
            Cell dividerCell = ParseIndexCell(parentBytes, U16(parentBytes, pointers + separator * 2), false,
                parentContent, usable, maximumPayload, out _);
            if (dividerCell.Overflow != 0) return false;
            ReadOnlySpan<byte> divider = replacementDivider.IsEmpty
                ? parentBytes.Slice(dividerCell.Offset + 4, dividerCell.Size - 4) : replacementDivider;
            int dividerSize = Math.Max(4, divider.Length);
            ReadOnlySpan<byte> source = ReadValidatedBytes(sibling, usable, true, maximumPayload);
            if (source[0] != 10) return false;
            int cells = U16(source, 3), content = U16(source, 5); if (content == 0) content = 65536;
            if (cells == 0) throw Corrupt("Invalid empty index sibling.");
            int maximumLocal = (usable - 12) * 64 / 255 - 23;
            int required = 8 + (cells + 1) * 2 + dividerSize;
            for (int i = 0; i < cells; i++)
            {
                int at = U16(source, 8 + i * 2);
                if (!TryLocalIndexRecord(source, at, true, content, usable, maximumLocal, maximumPayload, out int payload, out int length)) return false;
                required += Math.Max(4, payload - at + length);
            }
            if (required > usable) return false;

            source.CopyTo(merged); merged[..usable].Clear(); merged[0] = 10;
            Put16(merged, 3, cells + 1);
            int end = usable, outputSlot = 0;
            if (siblingOnRight)
            { end -= dividerSize; divider.CopyTo(merged[end..]); Put16(merged, 8, end); outputSlot++; }
            for (int i = 0; i < cells; i++)
            {
                int at = U16(source, 8 + i * 2);
                TryLocalIndexRecord(source, at, true, content, usable, maximumLocal, maximumPayload, out int payload, out int length);
                int size = Math.Max(4, payload - at + length);
                end -= size; source.Slice(at, size).CopyTo(merged[end..]); Put16(merged, 8 + outputSlot++ * 2, end);
            }
            if (!siblingOnRight)
            { end -= dividerSize; divider.CopyTo(merged[end..]); Put16(merged, 8 + outputSlot * 2, end); }
            Put16(merged, 5, end);
            uint left = siblingOnRight ? empty : sibling, right = siblingOnRight ? sibling : empty;
            FreeLocalCell(parentBytes, h, dividerCell.Offset, dividerCell.Size, parentContent);
            parentBytes.Slice(pointers + (separator + 1) * 2, (count - separator - 1) * 2)
                .CopyTo(parentBytes[(pointers + separator * 2)..]);
            Put16(parentBytes, h + 3, count - 1);
            if (separator < count - 1) Put32(parentBytes, U16(parentBytes, pointers + separator * 2), left);
            else Put32(parentBytes, h + 8, left);

            Pager.WritePage(left, merged); Pager.WritePage(parent, parentBytes); FreePage(right);
            PageReference leaf = Pager.RememberBtreeLayout(left, usable);
            if (leaf.IsCurrent) leaf.RememberIndexRecords();
            RememberResidentPage(Pager.RememberBtreeLayout(parent, usable));
            if (_recentPage.IsCurrent) _recentPage.RememberIndexRecords();
            return true;
        }
        finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
    }
}
