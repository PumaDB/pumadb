using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private void InsertIndexBalanced(uint root, ReadOnlySpan<byte> record, KeyField[]? fields, ReadOnlySpan<SqlValue> key = default,
        bool encoded = false)
    {
        if (!encoded) BtreeRecordComparer.ValidateRecord(record);
        BeginMutation();
        bool preserveTable = _tablePosition.Page != 0 && _tablePosition.Root != root && _tablePosition.Image == Pager.ImageVersion;
        bool preserveOther = _otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == Pager.ImageVersion;
        InsertIndexCore(root, record, fields, key);
        // saveAllCursors in btree.c invalidates cursors on the modified root.
        // An index edit cannot change a different rowid table's search bounds.
        // Advance this proof only after a successful owned mutation; arbitrary
        // pager writes, rollback, vacuum and a changed snapshot still invalidate it.
        if (preserveTable) _tablePosition.Image = Pager.ImageVersion;
        if (preserveOther) _otherTablePosition.Image = Pager.ImageVersion;
    }
    private void InsertIndexCore(uint root, ReadOnlySpan<byte> record, KeyField[]? fields, ReadOnlySpan<SqlValue> key)
    {
        if (_indexInsertPosition is not null && TryInsertPositionedIndex(root, record, fields, key)) return;
        if (TryLocalMutation<IndexInsert>(root, 0, record, fields, out _, key)) return;
        if (TryAppendIndexPage(root, record, fields, key)) return;
        BeginMutation(); List<(Node Node, int Child)>? path = null; uint page = root;
        int usable = UsableSize;
        Span<uint> seen = stackalloc uint[64]; int depth = 0; Node node; int low;
        while (true)
        {
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep index B-tree.");
            seen[depth++] = page;
            node = ReadNode(page, usable); if (node.Table) throw Corrupt("Expected an index B-tree.");
            low = 0; int high = node.Cells.Length;
            while (low < high) { int mid = (low + high) / 2; if (CompareRecords(Payload(node, node.Cells[mid]), record, fields) < 0) low = mid + 1; else high = mid; }
            if (low < node.Cells.Length && CompareRecords(Payload(node, node.Cells[low]), record, fields) == 0) return;
            if (node.Leaf) break;
            (path ??= []).Add((node, low)); page = low < node.Cells.Length ? node.Cells[low].Child : node.Right;
        }
        byte[] added = EncodeCell(page, false, 0, record, usable: usable);
        if (LeafUsedBytes(node) + added.Length + 2 <= usable)
        {
            WriteLeafEdit(node, low, added, replace: false, usable); return;
        }
        var cells = RawCells(node); cells.Insert(low, added); uint right = 0;
        while (true)
        {
            if (Fits(node.Number, node.Leaf, cells)) { WriteNode(node.Number, node.Flags, cells, right, node.Bytes); return; }
            int total = cells.Sum(c => c.Length + 2), used = 0, split = -1, closest = int.MaxValue;
            for (int i = 0; i < cells.Count; i++)
            {
                int after = total - used - cells[i].Length - 2;
                if (i > 0 && i < cells.Count - 1 && used + (node.Leaf ? 8 : 12) <= UsableSize && after + (node.Leaf ? 8 : 12) <= UsableSize)
                {
                    int distance = Math.Abs(used - after); if (distance < closest) { closest = distance; split = i; }
                }
                used += cells[i].Length + 2;
            }
            if (split < 0) throw Corrupt("Cannot balance overfull index page.");
            uint leftPage = node.Number == root ? AllocatePage() : node.Number, rightPage = AllocatePage();
            uint leftRight = node.Leaf ? 0 : U32(cells[split], 0);
            WriteNode(leftPage, node.Flags, cells.GetRange(0, split), leftRight);
            WriteNode(rightPage, node.Flags, cells.GetRange(split + 1, cells.Count - split - 1), right);
            byte[] promoted = IndexInteriorCell(cells[split], node.Leaf, leftPage);
            if (path is null || path.Count == 0) { WriteNode(root, 2, [promoted], rightPage); return; }
            var parent = path[^1]; path.RemoveAt(path.Count - 1); cells = RawCells(parent.Node); right = parent.Node.Right;
            if (parent.Child < cells.Count) Put32(cells[parent.Child], 0, rightPage); else right = rightPage;
            cells.Insert(parent.Child, promoted); node = parent.Node;
        }
    }
    private byte[] IndexInteriorCell(byte[] cell, bool sourceLeaf, uint child)
    {
        int offset = sourceLeaf ? 0 : 4;
        int length = checked((int)SqliteVarint.Read(cell.AsSpan(offset), out int prefix));
        int local = LocalPayload(length, false), bodyLength = prefix + local + (local < length ? 4 : 0);
        byte[] result = new byte[4 + bodyLength]; Put32(result, 0, child); cell.AsSpan(offset, bodyLength).CopyTo(result.AsSpan(4));
        return result;
    }
}
