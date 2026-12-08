using System.Buffers;
using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private PageReference _replacementNonleafTable;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryReplaceTableRow(uint root, long oldRowid, long newRowid, ReadOnlySpan<byte> record)
    {
        if (oldRowid == newRowid || _replacementNonleafTable.PageNumber == root && _replacementNonleafTable.IsCurrent) return false;
        return TryReplaceTableRootLeaf(root, oldRowid, newRowid, record);
    }

    // The prepared UPDATE has checked constraints and uniqueness. A local
    // root-leaf cell can move to its new rowid in one publication,
    // matching the index replacement's single atomic private-page publication.
    [SkipLocalsInit]
    private bool TryReplaceTableRootLeaf(uint root, long oldRowid, long newRowid, ReadOnlySpan<byte> record)
    {
        int h = root == 1 ? 100 : 0;
        PageReference hint = _residentPageHints[(int)(root & 7)];
        if (hint.PageNumber == root && hint.IsCurrent && hint.Span[h] != 13)
        { _replacementNonleafTable = hint; return false; }
        int usable = UsableSize;
        if (record.Length > usable - 35) return false;
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(root, usable);
        if (bytes[h] != 13) { _replacementNonleafTable = _recentPage; return false; }
        int count = U16(bytes, h + 3), pointers = h + 8;
        int oldSlot = TableSlot(bytes, root, root, pointers, count, true, usable, oldRowid, out bool found);
        if (!found) return false;
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        Cell old = ParseTableCell(bytes, U16(bytes, pointers + oldSlot * 2), true, content, usable, maximumPayload, out _);
        int size = Math.Max(4, SqliteVarint.Length((ulong)record.Length) + SqliteVarint.Length(unchecked((ulong)newRowid)) + record.Length);
        if (old.Overflow != 0) return false;
        int newSlot = TableSlot(bytes, root, root, pointers, count, true, usable, newRowid, out bool duplicate);
        if (duplicate) return false;
        if (newSlot > oldSlot) newSlot--;
        ulong before;
        if (old.Size != size)
        {
            BeginMutation(); before = Pager.ImageVersion;
            if (!TryPatchResizedLeafCell(root, bytes, h, oldSlot, count, content, old,
                newRowid, record, size, newSlot)) return false;
        }
        else
        {
            byte[]? rented = null;
            Span<byte> cell = size <= 4096 ? stackalloc byte[size] :
                (rented = ArrayPool<byte>.Shared.Rent(size)).AsSpan(0, size);
            try
            {
                int at = SqliteVarint.Write(cell, (ulong)record.Length);
                at += SqliteVarint.Write(cell[at..], unchecked((ulong)newRowid));
                record.CopyTo(cell[at..]); cell[(at + record.Length)..].Clear();
                BeginMutation(); before = Pager.ImageVersion;
                Pager.PatchPage(root, new ReorderCellPatch(pointers + oldSlot * 2, pointers + newSlot * 2, old.Offset, cell));
            }
            finally { if (rented is not null) ArrayPool<byte>.Shared.Return(rented, clearArray: true); }
        }
        RememberResidentPage(Pager.RememberBtreeLayout(root, usable));
        if (_indexDeleteImage == before) _indexDeleteImage = Pager.ImageVersion;
        if (_otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == before)
            _otherTablePosition.Image = Pager.ImageVersion;
        if (_indexTail.Page != 0 && _indexTail.Root != root && _indexTail.Image == before)
            _indexTail.Image = Pager.ImageVersion;
        RememberTablePosition(root, root, null, null, newRowid, newSlot, true, count);
        return true;
    }
}
