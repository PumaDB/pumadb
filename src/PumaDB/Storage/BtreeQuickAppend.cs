using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // btree.c balance_quick: a full rightmost table leaf can stay untouched.
    // Put the appended cell on one new leaf and add its predecessor's maximum
    // as the parent's last separator. Overflow payload belongs to that new
    // cell and does not require redistributing the full predecessor leaf.
    private bool TryQuickTableAppend(uint root, long rowid, ReadOnlySpan<byte> record, int usable)
    {
        if (!HasTablePosition(root, rowid) || _tablePosition.Found || !_tablePosition.AtEnd || _tablePosition.Upper.HasValue) return false;
        if (_tablePosition.Page == root) return TryDeepenTableForAppend(root, rowid, record, usable);
        uint leafPage = _tablePosition.Page, page = root, parent = 0;
        int parentH = 0, parentCount = 0, parentContent = 0;
        Span<byte> parentHeader = stackalloc byte[12];
        Span<uint> seen = stackalloc uint[64]; int depth = 0;
        while (true)
        {
            CheckPage(page);
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
            seen[depth++] = page;
            ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable);
            int h = page == 1 ? 100 : 0;
            if (bytes[h] == 13)
            {
                if (page != leafPage || parent == 0) return false;
                int count = U16(bytes, h + 3), content = U16(bytes, h + 5); if (content == 0) content = 65536;
                if (count == 0) return false;
                long last = TableKeyAt(bytes, h + 8, count - 1, true, usable);
                if (rowid <= last) return false;
                int available = content - (h + 8 + count * 2) + bytes[h + 7];
                for (int free = U16(bytes, h + 1); free != 0; free = U16(bytes, free)) available += U16(bytes, free + 2);
                if (available >= CellSize(true, rowid, record.Length, usable) + 2)
                    return false; // Defragment/reuse existing free space first.

                Span<byte> separator = stackalloc byte[13]; Put32(separator, 0, leafPage);
                int size = 4 + SqliteVarint.Write(separator[4..], unchecked((ulong)last));
                int destination = parentContent - size, pointer = parentH + 12 + parentCount * 2;
                if (destination < pointer + 2) return false;
                uint next = AllocatePage();
                WriteNode(next, 13, [EncodeCell(next, true, rowid, record, usable: usable)], 0);
                Put16(parentHeader, 3, parentCount + 1); Put16(parentHeader, 5, destination); Put32(parentHeader, 8, next);
                Span<byte> addedPointer = stackalloc byte[2]; Put16(addedPointer, 0, destination);
                Pager.PatchPage(parent, destination, separator[..size], parentH, parentHeader, pointer, addedPointer);
                Pager.RememberBtreeLayout(parent, usable);
                PutPointerMap(next, 5, parent);
                RememberResidentPage(Pager.RememberBtreeLayout(next, usable));
                RememberTablePosition(root, next, last, null, rowid, 0, true, 1);
                return true;
            }
            if (bytes[h] != 5) throw Corrupt("Expected a rowid table B-tree.");
            parent = page; parentH = h; parentCount = U16(bytes, h + 3);
            parentContent = U16(bytes, h + 5); if (parentContent == 0) parentContent = 65536;
            bytes.Slice(h, 12).CopyTo(parentHeader); page = U32(bytes, h + 8);
        }
    }

    private bool TryDeepenTableForAppend(uint root, long rowid, ReadOnlySpan<byte> record, int usable)
    {
        // balance_deeper copies a full root into a child before balance_quick.
        // No existing cell payload needs decoding/reencoding. Page one and
        // pointer-map databases retain general balancing for their extra metadata.
        if (root == 1 || AutoVacuum) return false;
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(root, usable);
        if (bytes[0] != 13) return false;
        int count = U16(bytes, 3), content = U16(bytes, 5); if (content == 0) content = 65536;
        if (count == 0) return false;
        long last = TableKeyAt(bytes, 8, count - 1, true, usable);
        if (rowid <= last) return false;
        int available = content - (8 + count * 2) + bytes[7];
        for (int free = U16(bytes, 1); free != 0; free = U16(bytes, free)) available += U16(bytes, free + 2);
        int needed = CellSize(true, rowid, record.Length, usable) + 2;
        if (available >= needed) return false;

        byte[] previous = bytes.ToArray(); // Own it before allocations may evict the borrowed root.
        uint left = AllocatePage(), right = AllocatePage();
        Pager.WritePage(left, previous);
        WriteNode(right, 13, [EncodeCell(right, true, rowid, record, usable: usable)], 0);
        byte[] separator = new byte[4 + SqliteVarint.Length(unchecked((ulong)last))];
        Put32(separator, 0, left); SqliteVarint.Write(separator.AsSpan(4), unchecked((ulong)last));
        WriteNode(root, 5, [separator], right);
        RememberResidentPage(Pager.RememberBtreeLayout(right, usable));
        RememberTablePosition(root, right, last, null, rowid, 0, true, 1);
        return true;
    }
}
