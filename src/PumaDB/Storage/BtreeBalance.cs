using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // Local splits propagate page/upper-bound pairs up the path, preserving the
    // B+tree convention that table interior keys are bounds rather than records.
    // Bulk replacement uses the packed bottom-up builder in BtreeMutation.cs.
    private void InsertTableBalanced(uint root, long rowid, ReadOnlySpan<byte> record, Node leaf)
    {
        var path = new List<(Node Node, int Child)>();
        uint page = root; Span<uint> seen = stackalloc uint[64]; int depth = 0; Node node;
        while (true)
        {
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
            seen[depth++] = page;
            // The caller just decoded this leaf to prove a split is needed.
            // Like SQLite's positioned balance cursor, retain that owned image
            // instead of copying and materializing every cell a second time.
            node = page == leaf.Number ? leaf : ReadNode(page);
            if (!node.Table) throw Corrupt("Expected a rowid table B-tree.");
            if (node.Leaf) break;
            int low = TableCellPosition(node.Cells, rowid);
            path.Add((node, low)); page = low < node.Cells.Length ? node.Cells[low].Child : node.Right;
        }
        var cells = RawCells(node); int at = TableCellPosition(node.Cells, rowid);
        bool replace = at < node.Cells.Length && node.Cells[at].RowId == rowid;
        if (replace) ReleaseOverflow(node.Cells[at]);
        byte[] added = EncodeCell(node.Number, true, rowid, record);
        if (replace) cells[at] = added; else cells.Insert(at, added);
        uint right = 0;
        while (true)
        {
            if (Fits(node.Number, node.Leaf, cells)) { WriteNode(node.Number, node.Flags, cells, right, node.Bytes); return; }
            var split = SplitTableNode(node.Number == root, node, cells, right);
            if (path.Count == 0) { WriteTableInterior(root, split); return; }
            var parent = path[^1]; path.RemoveAt(path.Count - 1);
            var parentCells = RawCells(parent.Node);
            var separators = split.Take(split.Count - 1).Select(n => EncodeCell(parent.Node.Number, true, n.Maximum, [], n.Page)).ToList();
            right = parent.Node.Right;
            if (parent.Child < parentCells.Count)
            {
                byte[] old = parentCells[parent.Child]; Put32(old, 0, split[^1].Page);
            }
            else right = split[^1].Page;
            parentCells.InsertRange(parent.Child, separators); node = parent.Node; cells = parentCells;
        }
    }
    private static List<byte[]> RawCells(Node node)
    {
        var cells = new List<byte[]>(node.Cells.Length + 1);
        foreach (Cell cell in node.Cells) cells.Add(node.Bytes.AsSpan(cell.Offset, cell.Size).ToArray());
        return cells;
    }
    private List<(uint Page, long Maximum)> SplitTableNode(bool root, Node node, List<byte[]> cells, uint right)
    {
        var result = new List<(uint Page, long Maximum)>(); int at = 0;
        if (node.Leaf)
        {
            // balance_nonroot redistributes cells between output pages. Packing
            // the left page full and leaving a tiny right page is only suitable
            // for rightmost appends (handled by balance_quick). During growing
            // UPDATEs it causes another split for almost every subsequent row.
            var boundaries = new List<int> { 0 }; var used = new List<int>();
            while (at < cells.Count)
            {
                int first = at, bytes = 8;
                while (at < cells.Count && bytes + cells[at].Length + 2 <= UsableSize) bytes += cells[at++].Length + 2;
                if (at == first) throw Corrupt("A table cell exceeds an empty page.");
                boundaries.Add(at); used.Add(bytes - 8);
            }
            for (int i = used.Count - 2; i >= 0; i--)
            {
                while (boundaries[i + 1] - boundaries[i] > 1)
                {
                    int size = cells[boundaries[i + 1] - 1].Length + 2;
                    if (used[i + 1] + size > UsableSize - 8 ||
                        Math.Abs(used[i] - used[i + 1] - 2 * size) >= Math.Abs(used[i] - used[i + 1])) break;
                    boundaries[i + 1]--; used[i] -= size; used[i + 1] += size;
                }
            }
            for (int i = 0; i < used.Count; i++)
            {
                int first = boundaries[i]; at = boundaries[i + 1];
                uint destination = !root && first == 0 ? node.Number : AllocatePage();
                // RawCells already owns every input cell. Reuse the decoded
                // page as scratch for successive output pages; WriteNode copies
                // it into pager-owned storage before the next output is built.
                // Incremental FTS merges insert leaves below persisted doclist
                // indexes, so this general split path matters as well as append.
                WriteNode(destination, 13, cells.GetRange(first, at - first), 0, node.Bytes);
                byte[] last = cells[at - 1]; SqliteVarint.Read(last, out int prefix);
                long maximum = unchecked((long)SqliteVarint.Read(last.AsSpan(prefix), out _));
                result.Add((destination, maximum));
            }
        }
        else
        {
            // Each group consumes children; the boundary cell moves to its parent.
            int childCount = cells.Count + 1;
            while (at < childCount)
            {
                int first = at++, bytes = 12;
                while (at < childCount && bytes + cells[at - 1].Length + 2 <= UsableSize) bytes += cells[at++ - 1].Length + 2;
                if (childCount - at == 1 && at - first > 2) at--;
                uint destination = !root && first == 0 ? node.Number : AllocatePage();
                uint lastChild = at <= cells.Count ? U32(cells[at - 1], 0) : right;
                long maximum = at <= cells.Count ? unchecked((long)SqliteVarint.Read(cells[at - 1].AsSpan(4), out _)) : long.MaxValue;
                WriteNode(destination, 5, cells.GetRange(first, at - first - 1), lastChild, node.Bytes);
                result.Add((destination, maximum));
            }
        }
        return result;
    }
}
