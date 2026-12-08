using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private sealed class BtreeEdit(Node node, List<byte[]> cells)
    {
        internal readonly uint Page = node.Number;
        internal byte Flags = node.Flags;
        internal readonly byte[] Bytes = node.Bytes;
        internal List<byte[]> Cells = cells;
        internal uint Right = node.Right;
        internal bool Leaf => Flags is 10 or 13;
    }

    // sqlite3BtreeDelete moves an interior key's predecessor up, then balances
    // the affected leaf and its ancestors. Plan bounded page edits before any
    // write; a growing separator that needs insertion balancing retains fallback.
    private bool TryDeleteIndexStructural(uint root, Node target, int slot, List<(Node Node, int Child)> path)
    {
        var edits = new Dictionary<uint, BtreeEdit>(); var freed = new HashSet<uint>();
        BtreeEdit Edit(Node node)
        {
            if (!edits.TryGetValue(node.Number, out var edit)) edits.Add(node.Number, edit = new(node, RawCells(node)));
            return edit;
        }
        BtreeEdit current = Edit(target); Cell removed = target.Cells[slot];
        if (!target.Leaf)
        {
            path.Add((target, slot)); uint page = removed.Child;
            Span<uint> seen = stackalloc uint[64]; int depth = 0;
            foreach (var parent in path)
            {
                if (depth == seen.Length || seen[..depth].Contains(parent.Node.Number)) throw Corrupt("Cyclic index ancestry.");
                seen[depth++] = parent.Node.Number;
            }
            Node predecessor;
            while (true)
            {
                if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep index B-tree.");
                seen[depth++] = page; predecessor = ReadNode(page);
                if (predecessor.Table || predecessor.Cells.Length == 0) throw Corrupt("Invalid index predecessor page.");
                if (predecessor.Leaf) break;
                path.Add((predecessor, predecessor.Cells.Length)); page = predecessor.Right;
            }
            BtreeEdit leaf = Edit(predecessor);
            current.Cells[slot] = IndexInteriorCell(leaf.Cells[^1], true, removed.Child);
            if (!Fits(current.Page, false, current.Cells)) return false;
            leaf.Cells.RemoveAt(leaf.Cells.Count - 1); current = leaf;
        }
        else current.Cells.RemoveAt(slot);

        if (!RepairEmptyNode(root, ref current, path, edits, freed)) return false;
        ReleaseOverflow(removed);
        foreach (var edit in edits.Values)
            if (!freed.Contains(edit.Page)) WriteNode(edit.Page, edit.Flags, edit.Cells, edit.Right, edit.Bytes);
        foreach (uint page in freed) FreePage(page);
        return true;
    }
    // Index leaves and empty interior nodes in either B-tree format rotate or
    // merge with one sibling. Rowid-table leaves are pruned before this stage.
    private bool RepairEmptyNode(uint root, ref BtreeEdit current, List<(Node Node, int Child)> path,
        Dictionary<uint, BtreeEdit> edits, HashSet<uint> freed)
    {
        BtreeEdit Edit(Node node)
        {
            if (!edits.TryGetValue(node.Number, out var edit)) edits.Add(node.Number, edit = new(node, RawCells(node)));
            return edit;
        }
        while (current.Cells.Count == 0 && current.Page != root)
        {
            if (path.Count == 0) throw Corrupt("Missing index parent.");
            var ancestor = path[^1]; path.RemoveAt(path.Count - 1);
            BtreeEdit parent = Edit(ancestor.Node); int child = ancestor.Child;
            if (parent.Leaf || child > parent.Cells.Count || parent.Cells.Count == 0) throw Corrupt("Invalid index parent.");
            uint Child(int at) => at < parent.Cells.Count ? U32(parent.Cells[at], 0) : parent.Right;
            if (Child(child) != current.Page) throw Corrupt("Index parent does not reference its child.");
            bool siblingOnRight = child < parent.Cells.Count;
            int separator = siblingOnRight ? child : child - 1;
            uint siblingPage = Child(siblingOnRight ? child + 1 : child - 1);
            if (siblingPage == current.Page || siblingPage == parent.Page || path.Any(p => p.Node.Number == siblingPage))
                throw Corrupt("Cyclic index sibling.");
            Node siblingNode = ReadNode(siblingPage);
            if (siblingNode.Table != (current.Flags is 5 or 13) || siblingNode.Leaf != current.Leaf || siblingNode.Cells.Length == 0)
                throw Corrupt("Invalid index sibling.");
            BtreeEdit sibling = Edit(siblingNode);
            BtreeEdit left = siblingOnRight ? current : sibling, right = siblingOnRight ? sibling : current;
            byte[] divider = current.Leaf ? IndexLeafCell(parent.Cells[separator]) : parent.Cells[separator].ToArray();
            if (!current.Leaf) Put32(divider, 0, left.Right);
            var combined = new List<byte[]>(left.Cells.Count + right.Cells.Count + 1);
            combined.AddRange(left.Cells); combined.Add(divider); combined.AddRange(right.Cells);
            if (Fits(left.Page, left.Leaf, combined))
            {
                left.Cells = combined; left.Right = right.Right; freed.Add(right.Page);
                parent.Cells.RemoveAt(separator);
                if (separator < parent.Cells.Count) Put32(parent.Cells[separator], 0, left.Page); else parent.Right = left.Page;
                current = parent;
                continue;
            }

            // A full sibling cannot merge. Rotate one key through the parent,
            // preserving interior child pointers and ownership of overflow data.
            if (sibling.Cells.Count < 2) return false;
            byte[] borrowed = siblingOnRight ? sibling.Cells[0] : sibling.Cells[^1];
            byte[] replacement = sibling.Leaf ? IndexInteriorCell(borrowed, true, Child(separator)) : borrowed.ToArray();
            Put32(replacement, 0, Child(separator)); parent.Cells[separator] = replacement;
            if (!Fits(parent.Page, false, parent.Cells)) return false;
            if (siblingOnRight)
            {
                current.Cells.Add(divider);
                if (!current.Leaf) current.Right = U32(borrowed, 0);
                sibling.Cells.RemoveAt(0);
            }
            else
            {
                current.Cells.Add(divider);
                if (!current.Leaf) sibling.Right = U32(borrowed, 0);
                sibling.Cells.RemoveAt(sibling.Cells.Count - 1);
            }
            if (!Fits(current.Page, current.Leaf, current.Cells)) return false;
            break;
        }
        if (current.Page == root && current.Cells.Count == 0 && !current.Leaf)
        {
            BtreeEdit child = edits.TryGetValue(current.Right, out var existing) ? existing : Edit(ReadNode(current.Right));
            if (child.Page == root) throw Corrupt("Cyclic index root.");
            // Page 1 has 100 fewer bytes than its child. SQLite's balance
            // keeps an empty interior root when the child will not fit there.
            if(Fits(root,child.Leaf,child.Cells))
            {
                current.Flags = child.Flags; current.Cells = child.Cells; current.Right = child.Right;
                freed.Add(child.Page);
            }
        }
        return true;
    }
    private static byte[] IndexLeafCell(byte[] interior)
    {
        byte[] cell = new byte[Math.Max(4, interior.Length - 4)];
        interior.AsSpan(4).CopyTo(cell); return cell;
    }
}
