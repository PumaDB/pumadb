using System.Buffers;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    public uint CreateTable() => CreateTree(true);
    public uint CreateIndex() => CreateTree(false);
    private uint CreateTree(bool table)
    {
        BeginMutation();
        uint page;
        if (AutoVacuum)
        {
            uint wanted = GetMeta(4) + 1;
            while (IsPointerMap(wanted) || IsPending(wanted)) wanted++;
            SortedSet<uint> free = ReadFreelist();
            if (free.Remove(wanted))
            {
                WriteFreelist(free); page = wanted; Pager.WritePage(page, new byte[Pager.PageSize]);
            }
            else
            {
                page = AllocatePage();
                if (page != wanted)
                {
                    // Root pages form a packed prefix in auto-vacuum files.
                    RelocatePage(wanted, page); page = wanted;
                }
            }
            SetMeta(4, page);
        }
        else page = AllocatePage();
        WriteNode(page, table ? (byte)13 : (byte)10, [], 0);
        PutPointerMap(page, 1, 0);
        return page;
    }
    private bool IsPending(uint page) => page == Pager.ReservedPage;
    private uint PointerMapPage(uint page)
    {
        if (page < 2) return 0;
        uint group = (uint)(UsableSize / 5 + 1);
        uint map = (page - 2) / group * group + 2;
        return IsPending(map) ? map + 1 : map;
    }
    private bool IsPointerMap(uint page) => AutoVacuum && page == PointerMapPage(page);
    private void PutPointerMap(uint page, byte type, uint parent)
    {
        if (page <= 1 || !AutoVacuum) return;
        uint mapNumber = PointerMapPage(page);
        if (mapNumber == page) throw Corrupt("A pointer-map page cannot store B-tree content.");
        int offset = checked((int)(page - mapNumber - 1) * 5);
        if (offset < 0 || offset > UsableSize - 5) throw Corrupt("Invalid pointer-map offset.");
        byte[] map;
        using (var lease = Pager.ReadPage(mapNumber))
        {
            if (lease.Span[offset] == type && U32(lease.Span, offset + 1) == parent) return;
            map = lease.Span.ToArray();
        }
        map[offset] = type; Put32(map, offset + 1, parent); Pager.WritePage(mapNumber, map);
    }
    private (byte Type, uint Parent) ReadPointerMap(uint page)
    {
        uint mapNumber = PointerMapPage(page);
        // ptrmapGet treats a map page used as content as corruption. Guard
        // the unsigned subtraction before converting its offset to int.
        if (page <= mapNumber) throw Corrupt("Invalid pointer-map offset.");
        int offset = checked((int)(page - mapNumber - 1) * 5);
        if (offset < 0 || offset > UsableSize - 5) throw Corrupt("Invalid pointer-map offset.");
        using var map = Pager.ReadPage(mapNumber);
        return (map.Span[offset], U32(map.Span, offset + 1));
    }
    private uint AllocatePage()
    {
        var sourceHeader = Header;
        uint head = U32(sourceHeader, 32), freeCount = U32(sourceHeader, 36);
        if (head != 0)
        {
            byte[] header = sourceHeader.ToArray();
            CheckPage(head);
            if (freeCount == 0) throw Corrupt("Freelist head without a freelist count.");
            byte[] trunk = CopyPage(head); uint count = U32(trunk, 4), page;
            if (count > UsableSize / 4 - 2) throw Corrupt("Oversized freelist trunk.");
            if (count == 0) { page = head; Put32(header, 32, U32(trunk, 0)); }
            else
            {
                page = U32(trunk, checked(8 + (int)(count - 1) * 4)); CheckPage(page);
                if (page == head || page == 1 || IsPointerMap(page)) throw Corrupt("Invalid freelist leaf.");
                ValidateFreePageOwner(page);
                Put32(trunk, 4, count - 1); Pager.WritePage(head, trunk);
            }
            if (count == 0) ValidateFreePageOwner(page);
            Put32(header, 36, freeCount - 1); Pager.WritePage(1, header);
            Pager.WritePage(page, EmptyPage);
            return page;
        }
        if (freeCount != 0) throw Corrupt("Freelist count without a freelist head.");
        uint number = checked(Pager.PageCount + 1);
        while (IsPending(number) || IsPointerMap(number))
        {
            if (!IsPending(number)) Pager.WritePage(number, EmptyPage);
            number++;
        }
        if (number == uint.MaxValue) throw new EngineException(ResultCode.Full, "Maximum database page count exceeded.");
        Pager.WritePage(number, EmptyPage);
        return number;
    }

    private void ValidateFreePageOwner(uint page)
    {
        // btreeGetUnusedPage rejects a freelist page still pinned by a cursor.
        // Managed cursors can own copies instead of pager leases. Auto-vacuum's
        // pointer map supplies the corresponding persistent ownership check.
        if (AutoVacuum && ReadPointerMap(page) is not (2, 0))
            throw Corrupt("Freelist page is still owned by a B-tree or overflow chain.");
    }
    // WritePage copies into private pager ownership synchronously. Reusing this
    // immutable zero image avoids two page-sized allocations per appended page.
    private byte[]? _emptyPage;
    private ReadOnlySpan<byte> EmptyPage
    {
        get
        {
            // A rolled-back CREATE can leave this tree empty again, allowing
            // PRAGMA page_size to resize its pager without replacing the tree.
            int size = Pager.PageSize;
            if (_emptyPage?.Length != size) _emptyPage = new byte[size];
            return _emptyPage;
        }
    }
    private void FreePage(uint page)
    {
        CheckPage(page);
        if (page == 1 || IsPointerMap(page)) throw Corrupt("Cannot free a schema or pointer-map page.");
        byte[] header = CopyPage(1); uint head = U32(header, 32), count = U32(header, 36);
        if (head == page || count >= Pager.PageCount) throw Corrupt("Invalid duplicate page release.");
        if(SecureDelete)Pager.WritePage(page,new byte[Pager.PageSize]);
        if (head != 0)
        {
            byte[] trunk = CopyPage(head); uint leaves = U32(trunk, 4);
            if (leaves > UsableSize / 4 - 2) throw Corrupt("Oversized freelist trunk.");
            // Leave six entries unused, matching SQLite's compatibility rule.
            if (leaves < UsableSize / 4 - 8)
            {
                Put32(trunk, 8 + (int)leaves * 4, page); Put32(trunk, 4, leaves + 1); Pager.WritePage(head, trunk);
            }
            else head = 0;
        }
        if (head == 0)
        {
            byte[] trunk = new byte[Pager.PageSize]; Put32(trunk, 0, U32(header, 32));
            Pager.WritePage(page, trunk); Put32(header, 32, page);
        }
        Put32(header, 36, count + 1); Pager.WritePage(1, header); PutPointerMap(page, 2, 0);
    }
    private List<uint> TreePages(uint root)
    {
        var seen = new HashSet<uint>(); CollectTreePages(root, seen, 0); return seen.ToList();
    }
    private void CollectTreePages(uint number, HashSet<uint> pages, int depth)
    {
        if (depth > 64 || !pages.Add(number)) throw Corrupt("Cyclic or multiply referenced B-tree.");
        Node node = ReadNode(number);
        foreach (Cell cell in node.Cells)
        {
            if (!node.Leaf) CollectTreePages(cell.Child, pages, depth + 1);
            if (cell.Overflow != 0) CollectOverflow(cell, pages);
        }
        if (!node.Leaf) CollectTreePages(node.Right, pages, depth + 1);
    }
    private void CollectOverflow(Cell cell, HashSet<uint> seen)
    {
        int remaining = cell.PayloadLength - cell.Local, usable = UsableSize; uint page = cell.Overflow;
        while (remaining > 0)
        {
            CheckPage(page);
            if (!seen.Add(page)) throw Corrupt("Cyclic or multiply referenced overflow page.");
            byte[] data = CopyPage(page); page = U32(data, 0); remaining -= Math.Min(remaining, usable - 4);
        }
        if (page != 0) throw Corrupt("Overflow chain is longer than its payload.");
    }
    private void ReleaseOverflow(Cell cell)
    {
        if (cell.Overflow == 0) return;
        var pages = new HashSet<uint>(); CollectOverflow(cell, pages);
        foreach (uint page in pages) FreePage(page);
    }
    private byte[] EncodeCell(uint owner, bool table, long rowid, ReadOnlySpan<byte> payload, uint child = 0, int usable = 0)
    {
        bool interior = child != 0;
        if (table && interior)
        {
            byte[] pointerCell = new byte[4 + SqliteVarint.Length(unchecked((ulong)rowid))];
            Put32(pointerCell, 0, child); SqliteVarint.Write(pointerCell.AsSpan(4), unchecked((ulong)rowid));
            return pointerCell;
        }
        if (usable == 0) usable = UsableSize;
        int local = LocalPayload(payload.Length, table, usable), prefix = (interior ? 4 : 0) + SqliteVarint.Length((ulong)payload.Length);
        if (table) prefix += SqliteVarint.Length(unchecked((ulong)rowid));
        byte[] cell = new byte[Math.Max(4, prefix + local + (local < payload.Length ? 4 : 0))];
        int at = 0; if (interior) { Put32(cell, 0, child); at = 4; }
        at += SqliteVarint.Write(cell.AsSpan(at), (ulong)payload.Length);
        if (table) at += SqliteVarint.Write(cell.AsSpan(at), unchecked((ulong)rowid));
        payload[..local].CopyTo(cell.AsSpan(at)); at += local;
        if (local < payload.Length)
        {
            uint first = AllocatePage(), current = first, parent = owner; int copied = local; byte type = 3;
            Span<byte> link = stackalloc byte[4];
            while (copied < payload.Length)
            {
                int take = Math.Min(usable - 4, payload.Length - copied);
                uint next = copied + take < payload.Length ? AllocatePage() : 0;
                // AllocatePage already initialized the private page. Patch its
                // header and payload in place, retaining savepoint COW proofs.
                Put32(link, 0, next);
                Pager.PatchPage(current, 0, link, 4, payload.Slice(copied, take), 0, []);
                PutPointerMap(current, type, parent);
                copied += take; parent = current; current = next; type = 4;
            }
            Put32(cell, at, first);
        }
        return cell;
    }
    private int CellSize(bool table, long rowid, int length, bool interior = false)
        => table && interior ? 4 + SqliteVarint.Length(unchecked((ulong)rowid)) :
            CellSize(table, rowid, length, UsableSize, interior);
    private static int CellSize(bool table, long rowid, int length, int usable, bool interior = false)
    {
        if (table && interior) return 4 + SqliteVarint.Length(unchecked((ulong)rowid));
        int local = LocalPayload(length, table, usable);
        return Math.Max(4, (interior ? 4 : 0) + SqliteVarint.Length((ulong)length) +
            (table ? SqliteVarint.Length(unchecked((ulong)rowid)) : 0) + local + (local < length ? 4 : 0));
    }
    private bool Fits(uint page, bool leaf, IEnumerable<byte[]> cells) =>
        (page == 1 ? 100 : 0) + (leaf ? 8 : 12) + cells.Sum(c => c.Length + 2) <= UsableSize;
    private void WriteNode(uint number, byte flags, IReadOnlyList<byte[]> cells, uint right, byte[]? reuse = null)
    {
        bool leaf = flags is 10 or 13;
        int h = number == 1 ? 100 : 0, header = h + (leaf ? 8 : 12), end = UsableSize;
        if (header + cells.Sum(c => c.Length + 2) > end) throw new EngineException(ResultCode.Full, "B-tree page is overfull.");
        byte[] page = number == 1 ? CopyPage(1) : reuse ?? new byte[Pager.PageSize]; page.AsSpan(h, end - h).Clear();
        page[h] = flags; Put16(page, h + 3, cells.Count);
        if (!leaf) Put32(page, h + 8, right);
        for (int i = 0; i < cells.Count; i++)
        {
            end -= cells[i].Length; cells[i].CopyTo(page, end); Put16(page, header + i * 2, end);
        }
        Put16(page, h + 5, end); Pager.WritePage(number, page);
        if (AutoVacuum)
        {
            foreach (byte[] cell in cells)
            {
                int at = leaf ? 0 : 4;
                if (!leaf) PutPointerMap(U32(cell, 0), 5, number);
                if (flags == 5) continue;
                int length = checked((int)SqliteVarint.Read(cell.AsSpan(at), out int used)); at += used;
                if (flags == 13) { SqliteVarint.Read(cell.AsSpan(at), out used); at += used; }
                int local = LocalPayload(length, flags == 13);
                if (length > local) PutPointerMap(U32(cell, at + local), 3, number);
            }
            if (!leaf) PutPointerMap(right, 5, number);
        }
    }
    public void UpsertTable(uint root, long rowid, ReadOnlySpan<byte> record)
    {
        BeginMutation();
        SelectTablePosition(root, rowid);
        bool preserveOther = _otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == Pager.ImageVersion;
        bool preserveIndex = _indexTail.Page != 0 && _indexTail.Root != root && _indexTail.Image == Pager.ImageVersion;
        bool preserveDeletion = _indexDeleteRoot != root && _indexDeleteImage == Pager.ImageVersion;
        UpsertTableCore(root, rowid, record);
        if (preserveOther) _otherTablePosition.Image = Pager.ImageVersion;
        if (preserveIndex) _indexTail.Image = Pager.ImageVersion;
        if (preserveDeletion) _indexDeleteImage = Pager.ImageVersion;
    }
    private void UpsertTableCore(uint root, long rowid, ReadOnlySpan<byte> record)
    {
        if (_tablePosition.Found && _tablePosition.Key == rowid && TryOverwriteTableLocal(root, rowid, record)) return;
        if (TryAppendTableLocal(root, rowid, record)) return;
        if (TryLocalMutation<TableInsert>(root, rowid, record, null, out _)) return;
        int usable = UsableSize;
        if (TryQuickTableAppend(root, rowid, record, usable)) return;
        Node leaf = FindTableLeaf(root, rowid, usable);
        int position = TableCellPosition(leaf.Cells, rowid);
        bool replace = position < leaf.Cells.Length && leaf.Cells[position].RowId == rowid;
        int required = LeafUsedBytes(leaf) + CellSize(true, rowid, record.Length, usable) + 2;
        if (replace) required -= leaf.Cells[position].Size + 2;
        if (required <= usable)
        {
            if (replace) ReleaseOverflow(leaf.Cells[position]);
            byte[] encoded = EncodeCell(leaf.Number, true, rowid, record, usable: usable);
            WriteLeafEdit(leaf, position, encoded, replace, usable); return;
        }
        InsertTableBalanced(root, rowid, record, leaf);
    }
    private Node FindTableLeaf(uint root, long rowid, int usable = 0)
    {
        if (usable == 0) usable = UsableSize;
        uint page = root; Span<uint> seen = stackalloc uint[64]; int depth = 0;
        while (true)
        {
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
            seen[depth++] = page;
            Node node = ReadNode(page, usable); if (!node.Table) throw Corrupt("Expected a rowid table B-tree.");
            if (node.Leaf) return node;
            int low = TableCellPosition(node.Cells, rowid);
            page = low < node.Cells.Length ? node.Cells[low].Child : node.Right;
        }
    }
    public bool DeleteTable(uint root, long rowid)
    {
        BeginMutation();
        SelectTablePosition(root, rowid);
        bool preserveOther = _otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == Pager.ImageVersion;
        bool preserveIndex = _indexTail.Page != 0 && _indexTail.Root != root && _indexTail.Image == Pager.ImageVersion;
        bool preserveDeletion = _indexDeleteRoot != root && _indexDeleteImage == Pager.ImageVersion;
        bool removed = DeleteTableCore(root, rowid);
        if (preserveOther) _otherTablePosition.Image = Pager.ImageVersion;
        if (preserveIndex) _indexTail.Image = Pager.ImageVersion;
        if (preserveDeletion) _indexDeleteImage = Pager.ImageVersion;
        return removed;
    }
    private bool DeleteTableCore(uint root, long rowid)
    {
        if (TryLocalMutation<TableDelete>(root, rowid, [], null, out bool removed)) return removed;
        BeginMutation(); Node leaf = FindTableLeaf(root, rowid);
        int index = TableCellPosition(leaf.Cells, rowid);
        if (index == leaf.Cells.Length || leaf.Cells[index].RowId != rowid) return false;
        // Prune an empty child and repair only affected ancestors. A growing
        // separator that cannot fit retains the general rebuild fallback.
        if (leaf.Cells.Length == 1 && leaf.Number != root)
        {
            if (TryPruneTableLeaf(root, rowid, leaf)) return true;
            var rows = ReadTable(root).Where(r => r.RowId != rowid); ReplaceTable(root, rows); return true;
        }
        ReleaseOverflow(leaf.Cells[index]);
        WriteLeafEdit(leaf, index, [], replace: true);
        return true;
    }
    private static int TableCellPosition(Cell[] cells, long rowid)
    {
        int low = 0, high = cells.Length;
        while (low < high) { int mid = (low + high) / 2; if (cells[mid].RowId < rowid) low = mid + 1; else high = mid; }
        return low;
    }
    private static int LeafUsedBytes(Node leaf)
    {
        int size = leaf.Number == 1 ? 108 : 8;
        foreach (Cell cell in leaf.Cells) size += cell.Size + 2;
        return size;
    }
    private void WriteLeafEdit(Node leaf, int position, ReadOnlySpan<byte> replacement, bool replace, int usable = 0)
    {
        int h = leaf.Number == 1 ? 100 : 0, pointerStart = h + 8;
        int count = leaf.Cells.Length;
        if (usable == 0) usable = UsableSize;
        if (leaf.Number == 1)
        {
            // Overflow allocation/release may have changed the freelist header
            // after this schema leaf was read. Preserve those current fields.
            using var current = Pager.ReadPage(1);
            current.Span[..100].CopyTo(leaf.Bytes);
        }
        if (!replace)
        {
            // insertCell/allocateSpace first use the contiguous gap. Existing
            // payloads and freeblock links remain untouched; only pointers move.
            int top = U16(leaf.Bytes, h + 5); if (top == 0) top = 65536;
            if (top - replacement.Length >= pointerStart + (count + 1) * 2)
            {
                int offset = top - replacement.Length;
                leaf.Bytes.AsSpan(pointerStart + position * 2, (count - position) * 2)
                    .CopyTo(leaf.Bytes.AsSpan(pointerStart + (position + 1) * 2));
                replacement.CopyTo(leaf.Bytes.AsSpan(offset));
                Put16(leaf.Bytes, pointerStart + position * 2, offset);
                Put16(leaf.Bytes, h + 3, count + 1); Put16(leaf.Bytes, h + 5, offset);
                Pager.WritePage(leaf.Number, leaf.Bytes); return;
            }
        }
        else if (!replacement.IsEmpty && replacement.Length == leaf.Cells[position].Size)
        {
            // An equal-sized replacement cannot change free-space accounting.
            replacement.CopyTo(leaf.Bytes.AsSpan(leaf.Cells[position].Offset));
            Pager.WritePage(leaf.Number, leaf.Bytes); return;
        }

        // Defragment once into pooled scratch instead of allocating one owned
        // byte array per existing cell. Preserve page-1 metadata/reserved bytes.
        byte[] rented = ArrayPool<byte>.Shared.Rent(Pager.PageSize);
        try
        {
            Span<byte> output = rented.AsSpan(0, Pager.PageSize);
            leaf.Bytes.CopyTo(output); output.Slice(h, usable - h).Clear();
            int resultCount = count + (replacement.IsEmpty ? -1 : replace ? 0 : 1), end = usable;
            output[h] = leaf.Flags; Put16(output, h + 3, resultCount);
            for (int target = 0; target < resultCount; target++)
            {
                ReadOnlySpan<byte> cell;
                if (target == position && !replacement.IsEmpty) cell = replacement;
                else
                {
                    int source = target;
                    if (target >= position)
                    {
                        if (replacement.IsEmpty) source++;
                        else if (!replace) source--;
                    }
                    Cell original = leaf.Cells[source]; cell = leaf.Bytes.AsSpan(original.Offset, original.Size);
                }
                end -= cell.Length; cell.CopyTo(output[end..]); Put16(output, pointerStart + target * 2, end);
            }
            Put16(output, h + 5, end); Pager.WritePage(leaf.Number, output);
        }
        finally { ArrayPool<byte>.Shared.Return(rented); }
        // All surviving cells keep the same owning page. EncodeCell updates new
        // overflow ownership, and ReleaseOverflow handles removed chains.
    }
    private sealed class RowComparer : IComparer<BtreeRow>
    {
        public static readonly RowComparer Instance = new();
        public int Compare(BtreeRow a, BtreeRow b) => a.RowId.CompareTo(b.RowId);
    }
    public void ReplaceTable(uint root, IEnumerable<BtreeRow> records) => ReplaceTable(root, records, null);
    private void ReplaceTable(uint root, IEnumerable<BtreeRow> records, Action? progress)
    {
        ArgumentNullException.ThrowIfNull(records);
        var rows = records.OrderBy(r => r.RowId).ToList();
        for (int i = 1; i < rows.Count; i++) if (rows[i - 1].RowId == rows[i].RowId) throw new EngineException(ResultCode.ConstraintPrimaryKey, "Duplicate rowid.");
        BeginMutation(); Node old = ReadNode(root); if (!old.Table) throw Corrupt("Expected a rowid table B-tree.");
        List<uint> pages = TreePages(root); foreach (uint page in pages) if (page != root) FreePage(page);
        int total = rows.Sum(r => CellSize(true, r.RowId, r.Record.Length) + 2);
        if (total <= UsableSize - (root == 1 ? 108 : 8)) { WriteTableLeaf(root, rows, progress); return; }
        var level = new List<(uint Page, long Maximum)>(); int at = 0;
        while (at < rows.Count)
        {
            int first = at, used = 8;
            while (at < rows.Count && used + CellSize(true, rows[at].RowId, rows[at].Record.Length) + 2 <= UsableSize)
                used += CellSize(true, rows[at].RowId, rows[at++].Record.Length) + 2;
            if (at == first) throw Corrupt("A table cell cannot fit on an empty leaf.");
            uint page = AllocatePage(); WriteTableLeaf(page, rows.GetRange(first, at - first), progress); level.Add((page, rows[at - 1].RowId));
        }
        while (true)
        {
            int size = 12 + (root == 1 ? 100 : 0) + level.Take(level.Count - 1).Sum(n => CellSize(true, n.Maximum, 0, true) + 2);
            if (size <= UsableSize) { WriteTableInterior(root, level); return; }
            var parents = new List<(uint Page, long Maximum)>(); at = 0;
            while (at < level.Count)
            {
                int first = at++, used = 12;
                while (at < level.Count && used + CellSize(true, level[at - 1].Maximum, 0, true) + 2 <= UsableSize)
                { used += CellSize(true, level[at - 1].Maximum, 0, true) + 2; at++; }
                if (level.Count - at == 1 && at - first > 2) at--;
                uint page = AllocatePage(); var group = level.GetRange(first, at - first); WriteTableInterior(page, group);
                parents.Add((page, group[^1].Maximum));
            }
            level = parents;
        }
    }
    private void WriteTableLeaf(uint page, IReadOnlyList<BtreeRow> rows, Action? progress = null)
    {
        if (progress is null)
            WriteNode(page, 13, rows.Select(r => EncodeCell(page, true, r.RowId, r.Record)).ToArray(), 0);
        else WriteTableLeafWithProgress(page, rows, progress);
    }
    private void WriteTableLeafWithProgress(uint page, IReadOnlyList<BtreeRow> rows, Action progress) =>
        WriteNode(page, 13, rows.Select(r => { progress(); return EncodeCell(page, true, r.RowId, r.Record); }).ToArray(), 0);
    private void WriteTableInterior(uint page, List<(uint Page, long Maximum)> children) =>
        WriteNode(page, 5, children.Take(children.Count - 1).Select(c => EncodeCell(page, true, c.Maximum, [], c.Page)).ToArray(), children[^1].Page);

    public void InsertIndex(uint root, ReadOnlySpan<byte> record, KeyField[]? fields = null) => InsertIndexBalanced(root, record, fields);
    internal void InsertIndex(uint root, ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> key, KeyField[] fields) => InsertIndexBalanced(root, record, fields, key);
    // Only bytes emitted by RecordCodec in this execution frame. As with
    // OP_MakeRecord/OP_IdxInsert, no second format pass is needed before writing.
    internal void InsertEncodedIndex(uint root, ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> key, KeyField[] fields)
        => InsertIndexBalanced(root, record, fields, key, encoded: true);
    public bool DeleteIndex(uint root, ReadOnlySpan<byte> record, KeyField[]? fields = null)
        => DeleteIndexCore(root, record, fields, default);
    internal bool DeleteIndex(uint root, ReadOnlySpan<byte> record, ReadOnlySpan<SqlValue> key, KeyField[] fields)
        => DeleteIndexCore(root, record, fields, key);
    // OP_IdxDelete already has unpacked registers. Local deletion never needs a
    // serialized old key; the structural fallback encodes it only if required.
    internal bool DeleteIndex(uint root, ReadOnlySpan<SqlValue> key, KeyField[] fields)
        => DeleteIndexCore(root, default, fields, key);
    private bool DeleteIndexCore(uint root, ReadOnlySpan<byte> record, KeyField[]? fields, ReadOnlySpan<SqlValue> unpacked)
    {
        BeginMutation();
        bool preserveTable = _tablePosition.Page != 0 && _tablePosition.Root != root && _tablePosition.Image == Pager.ImageVersion;
        bool preserveOther = _otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == Pager.ImageVersion;
        bool removed = DeleteIndexEntry(root, record, fields, unpacked);
        if (preserveTable) _tablePosition.Image = Pager.ImageVersion;
        if (preserveOther) _otherTablePosition.Image = Pager.ImageVersion;
        return removed;
    }
    private bool DeleteIndexEntry(uint root, ReadOnlySpan<byte> record, KeyField[]? fields, ReadOnlySpan<SqlValue> unpacked)
    {
        if (TryLocalMutation<IndexDelete>(root, 0, record, fields, out bool removed, unpacked)) return removed;
        if (record.IsEmpty && !unpacked.IsEmpty) record = RecordCodec.Encode(unpacked, Encoding);
        BeginMutation(); uint page = root; Span<uint> seen = stackalloc uint[64]; int depth = 0;
        var path = new List<(Node Node, int Child)>();
        while (true)
        {
            if (depth == seen.Length || seen[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep index B-tree.");
            seen[depth++] = page;
            Node node = ReadNode(page); if (node.Table) throw Corrupt("Expected an index B-tree.");
            int low = 0, high = node.Cells.Length;
            while (low < high) { int mid = (low + high) / 2; if (CompareRecords(Payload(node, node.Cells[mid]), record, fields) < 0) low = mid + 1; else high = mid; }
            if (low < node.Cells.Length && CompareRecords(Payload(node, node.Cells[low]), record, fields) == 0)
            {
                if (node.Leaf && (node.Cells.Length > 1 || page == root))
                {
                    ReleaseOverflow(node.Cells[low]); WriteLeafEdit(node, low, [], replace: true); return true;
                }
                if (TryDeleteIndexStructural(root, node, low, path)) return true;
                var rows = ReadIndex(root, fields).ToList(); byte[] key = record.ToArray();
                int found = rows.BinarySearch(key, Comparer<byte[]>.Create((a, b) => CompareRecords(a, b, fields)));
                rows.RemoveAt(found); BuildIndex(root, rows); return true;
            }
            if (node.Leaf) return false;
            path.Add((node, low));
            page = low < node.Cells.Length ? node.Cells[low].Child : node.Right;
        }
    }
    public void ReplaceIndex(uint root, IEnumerable<byte[]> records, KeyField[]? fields = null)
    {
        var rows = records.ToList(); rows.Sort((a, b) => CompareRecords(a, b, fields));
        for (int i = 1; i < rows.Count; i++) if (CompareRecords(rows[i - 1], rows[i], fields) == 0)
            throw new EngineException(ResultCode.ConstraintPrimaryKey, "Duplicate index key.");
        BuildIndex(root, rows);
    }
    // The SQL sorter already checked ordering and complete-key uniqueness.
    // Records are produced by RecordCodec, not unvalidated caller bytes.
    internal void ReplaceSortedIndex(uint root, List<byte[]> records) => BuildIndex(root, records);
    private void BuildIndex(uint root, List<byte[]> rows, Action? progress = null)
    {
        BeginMutation(); if (ReadNode(root).Table) throw Corrupt("Expected an index B-tree.");
        foreach (uint page in TreePages(root)) if (page != root) FreePage(page);
        int usable = UsableSize, needed = 8;
        foreach (byte[] row in rows)
        {
            needed += CellSize(false, 0, row.Length, usable) + 2;
            if (needed > usable) break;
        }
        if (needed <= usable)
        { WriteIndexLeaf(root, rows, 0, rows.Count, usable, progress); return; }
        var children = new List<uint>(); var separators = new List<byte[]>(); int at = 0;
        while (at < rows.Count)
        {
            int first = at, used = 8;
            while (at < rows.Count)
            {
                int size = CellSize(false, 0, rows[at].Length, usable) + 2;
                if (used + size > usable) break;
                used += size; at++;
            }
            if (rows.Count - at == 1) at--;
            uint page = AllocatePage(); WriteIndexLeaf(page, rows, first, at - first, usable, progress);
            children.Add(page);
            if (at < rows.Count) separators.Add(rows[at++]);
        }
        while (true)
        {
            if (12 + separators.Sum(r => CellSize(false, 0, r.Length, usable, true) + 2) <= usable)
            { WriteIndexInterior(root, children, separators); return; }
            var nextChildren = new List<uint>(); var nextSeparators = new List<byte[]>(); at = 0;
            while (at < children.Count)
            {
                int first = at++, used = 12;
                while (at < children.Count && used + CellSize(false, 0, separators[at - 1].Length, usable, true) + 2 <= usable)
                { used += CellSize(false, 0, separators[at - 1].Length, usable, true) + 2; at++; }
                if (children.Count - at == 1 && at - first > 2) at--;
                uint page = AllocatePage(); WriteIndexInterior(page, children.GetRange(first, at - first), separators.GetRange(first, at - first - 1));
                nextChildren.Add(page); if (at < children.Count) nextSeparators.Add(separators[at - 1]);
            }
            children = nextChildren; separators = nextSeparators;
        }
    }
    private void WriteIndexLeaf(uint number, List<byte[]> records, int first, int count, int usable, Action? progress)
    {
        byte[] page = new byte[Pager.PageSize];
        page[0] = 10; Put16(page, 3, count);
        int end = usable, maximumLocal = (usable - 12) * 64 / 255 - 23;
        bool autoVacuum = AutoVacuum;
        for (int i = 0; i < count; i++)
        {
            progress?.Invoke();
            byte[] record = records[first + i];
            if (record.Length <= maximumLocal)
            {
                // Copy the sorter's record directly into its final cell. The
                // ordinary local key needs no second per-record byte array.
                int prefix = SqliteVarint.Length((ulong)record.Length);
                end -= Math.Max(4, prefix + record.Length);
                if (end < 8 + count * 2) throw new EngineException(ResultCode.Full, "B-tree page is overfull.");
                SqliteVarint.Write(page.AsSpan(end), (ulong)record.Length);
                record.CopyTo(page, end + prefix);
            }
            else
            {
                byte[] cell = EncodeCell(number, false, 0, record, usable: usable);
                end -= cell.Length;
                if (end < 8 + count * 2) throw new EngineException(ResultCode.Full, "B-tree page is overfull.");
                cell.CopyTo(page, end);
                if (autoVacuum)
                {
                    int local = LocalPayload(record.Length, false, usable);
                    if (local < record.Length)
                        PutPointerMap(U32(cell, SqliteVarint.Length((ulong)record.Length) + local), 3, number);
                }
            }
            Put16(page, 8 + i * 2, end);
        }
        Put16(page, 5, end); Pager.WritePage(number, page);
    }
    private void WriteIndexInterior(uint page, List<uint> children, List<byte[]> separators) =>
        WriteNode(page, 2, separators.Select((r, i) => EncodeCell(page, false, 0, r, children[i])).ToArray(), children[^1]);

    /// <summary>Drop a tree. In auto-vacuum databases returns the old root moved into this slot, or zero.</summary>
    public uint DropTree(uint root)
    {
        if (root == 1) throw new EngineException(ResultCode.Misuse, "Cannot drop sqlite_schema.");
        BeginMutation(); List<uint> pages = TreePages(root);
        foreach (uint page in pages) if (page != root) FreePage(page);
        if (!AutoVacuum) { FreePage(root); return 0; }
        uint maximum = GetMeta(4), moved = 0;
        if (root > maximum) throw Corrupt("Root exceeds the auto-vacuum root prefix.");
        if (root != maximum) { RelocatePage(maximum, root); moved = maximum; }
        FreePage(maximum);
        do { maximum--; } while (maximum > 1 && (IsPointerMap(maximum) || IsPending(maximum)));
        SetMeta(4, maximum); return moved;
    }
}
