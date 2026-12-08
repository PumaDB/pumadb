using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private bool TryPruneTableLeaf(uint root, long rowid, Node leaf)
    {
        var path = new List<(Node Node, int Child)>();
        uint page = root; Span<uint> seen = stackalloc uint[64]; int depth = 0;
        while (page != leaf.Number)
        {
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep table B-tree.");
            seen[depth++] = page; Node node = ReadNode(page);
            if (!node.Table || node.Leaf) throw Corrupt("Invalid table ancestry.");
            int child = TableCellPosition(node.Cells, rowid); path.Add((node, child));
            page = child < node.Cells.Length ? node.Cells[child].Child : node.Right;
        }
        if (path.Count == 0) return false;
        var ancestor = path[^1]; path.RemoveAt(path.Count - 1);
        if (ancestor.Node.Cells.Length == 0)
        {
            // A page-1 root may retain one larger child after a prior prune.
            // Deleting its final record now makes an ordinary empty root.
            if(ancestor.Node.Number!=root || path.Count!=0 || ancestor.Child!=0 || ancestor.Node.Right!=leaf.Number)
                throw Corrupt("Empty table parent.");
            ReleaseOverflow(leaf.Cells[0]);WriteNode(root,13,[],0);FreePage(leaf.Number);return true;
        }
        var current = new BtreeEdit(ancestor.Node, RawCells(ancestor.Node));
        // Table separators hold upper rowid bounds, not row payloads. Removing
        // an empty child removes its bound; surviving bounds may remain loose.
        if (ancestor.Child < current.Cells.Count) current.Cells.RemoveAt(ancestor.Child);
        else
        { current.Right = U32(current.Cells[^1], 0); current.Cells.RemoveAt(current.Cells.Count - 1); }
        var edits = new Dictionary<uint, BtreeEdit> { [current.Page] = current };
        var freed = new HashSet<uint> { leaf.Number };
        if (!RepairEmptyNode(root, ref current, path, edits, freed)) return false;
        ReleaseOverflow(leaf.Cells[0]);
        foreach (var edit in edits.Values)
            if (!freed.Contains(edit.Page)) WriteNode(edit.Page, edit.Flags, edit.Cells, edit.Right, edit.Bytes);
        foreach (uint removed in freed) FreePage(removed);
        return true;
    }
}
