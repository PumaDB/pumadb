using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // Right-edge index balancing: promote the full leaf's last key and start a
    // new sibling with the incoming key. Use the dense-left packing of native
    // balance_nonroot's bulk mode, with a nonempty right sibling. Parent overflow,
    // nonlocal payloads and general insertion retain the balancing path.
    [SkipLocalsInit]
    private bool TryAppendIndexPage(uint root, ReadOnlySpan<byte> record, KeyField[]? fields, ReadOnlySpan<SqlValue> key)
    {
        int usable = UsableSize, maximumLocal = (usable - 12) * 64 / 255 - 23;
        if (record.Length > maximumLocal || root == 1) return false;
        TextEncoding encoding = Encoding; bool autoVacuum = AutoVacuum;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        uint page = root, parent = 0; int parentCount = 0, parentContent = 0;
        Span<byte> parentHeader = stackalloc byte[12];
        Span<uint> seen = stackalloc uint[64]; int depth = 0;
        while (true)
        {
            CheckPage(page);
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep index B-tree.");
            seen[depth++] = page;
            ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
            if (bytes[0] == 2)
            {
                parent = page; parentCount = U16(bytes, 3); parentContent = U16(bytes, 5);
                if (parentContent == 0) parentContent = 65536;
                bytes[..12].CopyTo(parentHeader); page = U32(bytes, 8); continue;
            }
            if (bytes[0] != 10) throw Corrupt("Expected an index leaf.");
            int count = U16(bytes, 3), content = U16(bytes, 5); if (content == 0) content = 65536;
            if (count < 2) return false;
            Cell last = ParseIndexCell(bytes, U16(bytes, 8 + (count - 1) * 2), true, content, usable, maximumPayload, out int payload);
            if (last.Overflow != 0) return false;
            int compared = key.IsEmpty ? BtreeRecordComparer.Compare(bytes.Slice(payload, last.Local), record, fields, encoding)
                : BtreeRecordComparer.CompareValidatedValues(bytes.Slice(payload, last.Local), key, fields, encoding, prefixOnly: false);
            if (compared >= 0) return false;
            int available = content - (8 + count * 2) + bytes[7];
            for (int free = U16(bytes, 1); free != 0; free = U16(bytes, free)) available += U16(bytes, free + 2);
            int needed = Math.Max(4, SqliteVarint.Length((ulong)record.Length) + record.Length) + 2;
            if (available >= needed) return false; // Reuse/defragment the current leaf first.
            int body = SqliteVarint.Length((ulong)last.PayloadLength) + last.Local;
            if (parent != 0 && parentContent - (4 + body) < 12 + (parentCount + 1) * 2) return false;
            // Moving a whole auto-vacuum root requires all overflow pointer-map
            // owners to move with it; retain the general implementation there.
            if (parent == 0 && autoVacuum) return false;
            byte[] separator = new byte[4 + body]; bytes.Slice(last.Offset, body).CopyTo(separator.AsSpan(4));
            if (parent == 0)
            {
                byte[] leftBytes = bytes.ToArray();
                FreeLocalCell(leftBytes, 0, last.Offset, last.Size, content); Put16(leftBytes, 3, count - 1);
                uint left = AllocatePage(), right = AllocatePage(); Put32(separator, 0, left);
                Pager.WritePage(left, leftBytes);
                WriteNode(right, 10, [EncodeCell(right, false, 0, record, usable: usable)], 0);
                WriteNode(root, 2, [separator], right);
                RememberIndexTail(root, right, fields);
                return true;
            }

            uint next = AllocatePage(); Put32(separator, 0, page);
            WriteNode(next, 10, [EncodeCell(next, false, 0, record, usable: usable)], 0);
            // Allocation may recycle either source page. Reacquire the leaf;
            // the small parent header and promoted cell above are owned bytes.
            bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
            DeleteLocalCell(page, bytes, 0, count - 1, count, last, content);
            PageReference leftPage = Pager.RememberBtreeLayout(page, usable);
            if (leftPage.IsCurrent) leftPage.RememberIndexRecords();
            int destination = parentContent - separator.Length;
            Put16(parentHeader, 3, parentCount + 1); Put16(parentHeader, 5, destination); Put32(parentHeader, 8, next);
            Span<byte> pointer = stackalloc byte[2]; Put16(pointer, 0, destination);
            Pager.PatchPage(parent, destination, separator, 0, parentHeader, 12 + parentCount * 2, pointer);
            PutPointerMap(next, 5, parent);
            RememberResidentPage(Pager.RememberBtreeLayout(parent, usable));
            if (_recentPage.IsCurrent) _recentPage.RememberIndexRecords();
            RememberIndexTail(root, next, fields);
            return true;
        }
    }
}
