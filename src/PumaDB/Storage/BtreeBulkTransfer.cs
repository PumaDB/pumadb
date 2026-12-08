using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // vacuum.c transfers rows in B-tree order. Rebuild a fresh destination
    // using one leaf buffer and one page worth of child descriptors per level.
    // The source pager is independent, so its borrowed row survives destination
    // allocations. No record list, sorting, or retained payload copies are needed.
    private void CopyTableFrom(uint root, BtreeDatabase source, uint sourceRoot, Action? progress)
    {
        if (ReferenceEquals(Pager, source.Pager) || root == 1) throw new ArgumentException("A fresh destination table is required.");
        BeginMutation(); var initial = ReadNode(root);
        if (!initial.Table || !initial.Leaf || initial.Cells.Length != 0) throw Corrupt("Transfer destination is not empty.");
        int usable = UsableSize, count = 0, content = usable;
        byte[] buffer = new byte[Pager.PageSize]; uint leaf = root;
        long maximum = 0; bool multiple = false, autoVacuum = AutoVacuum;
        var levels = new List<List<(uint Page, long Maximum)>>();
        var levelBytes = new List<int>();
        var cursor = source.CreateReadCursor(sourceRoot);
        if (cursor.SeekPosition(long.MinValue)) do
        {
            progress?.Invoke();
            var record = cursor.CurrentRecord(out long rowid);
            int size = CellSize(true, rowid, record.Length, usable);
            if (content - size < 8 + (count + 1) * 2)
            {
                if (count == 0) throw Corrupt("A table cell cannot fit on an empty leaf.");
                if (!multiple) { leaf = AllocatePage(); multiple = true; }
                FlushLeaf(); Feed(0, (leaf, maximum));
                leaf = AllocatePage(); count = 0; content = usable; buffer.AsSpan().Clear();
            }
            int at = content - size; Span<byte> cell = buffer.AsSpan(at, size);
            if (record.Length <= usable - 35)
            {
                int prefix = SqliteVarint.Write(cell, (ulong)record.Length);
                prefix += SqliteVarint.Write(cell[prefix..], unchecked((ulong)rowid));
                record.CopyTo(cell[prefix..]); cell[(prefix + record.Length)..].Clear();
            }
            else EncodeCell(leaf, true, rowid, record, usable: usable).CopyTo(cell);
            Put16(buffer, 8 + count++ * 2, at); content = at; maximum = rowid;
        } while (cursor.NextPosition());
        FlushLeaf();
        if (!multiple) return;
        Feed(0, (leaf, maximum));
        for (int level = 0; level < levels.Count; level++)
        {
            var children = levels[level];
            if (level == levels.Count - 1) { WriteTableInterior(root, children); return; }
            uint parent = AllocatePage(); WriteTableInterior(parent, children);
            Feed(level + 1, (parent, children[^1].Maximum));
        }

        void FlushLeaf()
        {
            buffer[0] = 13; Put16(buffer, 3, count); Put16(buffer, 5, content);
            Pager.WritePage(leaf, buffer);
            if (!autoVacuum) return;
            // The first leaf may have moved from the root after its overflow
            // chains were allocated. Reassign only their first-page owner.
            for (int i = 0; i < count; i++)
            {
                var cell = ParseTableCell(buffer, U16(buffer, 8 + i * 2), true, content, usable,
                    (ulong)DatabaseConstants.MaximumAllocationSize, out _);
                if (cell.Overflow != 0) PutPointerMap(cell.Overflow, 3, leaf);
            }
        }
        void Feed(int level, (uint Page, long Maximum) child)
        {
            if (level >= 64) throw Corrupt("Excessively deep transfer B-tree.");
            if (level == levels.Count) { levels.Add([]); levelBytes.Add(12); }
            var children = levels[level];
            // Every child except the final right pointer owns a separator.
            int size = levelBytes[level] + (children.Count == 0 ? 0 : CellSize(true, children[^1].Maximum, 0, usable, true) + 2);
            if (size > usable)
            {
                // Keep the previous rightmost child with the incoming child,
                // avoiding a one-child interior page at end of the stream.
                var pending = children[^1]; children.RemoveAt(children.Count - 1);
                uint parent = AllocatePage(); WriteTableInterior(parent, children);
                long last = children[^1].Maximum; children.Clear(); children.Add(pending);
                Feed(level + 1, (parent, last));
                size = 12 + CellSize(true, pending.Maximum, 0, usable, true) + 2;
            }
            children.Add(child); levelBytes[level] = size;
        }
    }
}
