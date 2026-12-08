using System.Buffers;
using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public readonly record struct BtreeRow(long RowId, byte[] Record);

/// <summary>
/// SQLite format-3 B-trees. The caller owns the pager and its transaction boundaries.
/// Source mapping: btree.c cell parsing, payload overflow, allocation and balancing;
/// btreeInt.h on-disk page flags and pointer-map entries.
/// </summary>
public sealed partial class BtreeDatabase
{
    public BtreeDatabase(PagePager pager) => Pager = pager ?? throw new ArgumentNullException(nameof(pager));
    public PagePager Pager { get; }
    internal bool SecureDelete;
    private PageReference _headerReference;
    private PageReference _formatReference;
    private int _formatUsable;
    private uint _formatEncoding;
    private ReadOnlySpan<byte> Header
    {
        get
        {
            Pager.BeginRead();
            if (_headerReference.TryGetSpan(out ReadOnlySpan<byte> bytes)) return bytes;
            _headerReference = Pager.ReferencePage(1);
            return _headerReference.Span;
        }
    }
    private void BeginMutation() { if (Pager.TransactionState != PagerTransactionState.Write) Pager.BeginWrite(); }
    public TextEncoding Encoding
    {
        get { ReadFormat(out _,out uint value); return value == 0 ? TextEncoding.Utf8 : (TextEncoding)value; }
        set
        {
            SqliteText.Validate(value);
            SetMeta(5, (uint)value);
        }
    }
    public uint SchemaCookie { get => GetMeta(1); set => SetMeta(1, value); }
    public bool AutoVacuum => GetMeta(4) != 0;
    public bool IncrementalVacuum => GetMeta(7) != 0;
    public uint GetMeta(int index)
    {
        if ((uint)index > 15) throw new ArgumentOutOfRangeException(nameof(index));
        return U32(Header, 36 + index * 4);
    }
    public void SetMeta(int index, uint value)
    {
        if ((uint)index > 15) throw new ArgumentOutOfRangeException(nameof(index));
        BeginMutation();
        byte[] page = CopyPage(1); Put32(page, 36 + index * 4, value); Pager.WritePage(1, page);
    }
    public uint FreePageCount => GetMeta(0);
    private int UsableSize { get { ReadFormat(out int usable,out _);return usable; } }
    // BtShared retains usableSize/encoding. The page-one resident version
    // covers direct header writes, eviction, rollback and external snapshots.
    // Other page writes must not invalidate these unchanged format fields.
    // Acquire/check the read transaction before consulting even a cache hit.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void ReadFormat(out int usable,out uint encoding)
    {
        Pager.BeginRead();
        if(!_formatReference.IsCurrent)LoadFormat();
        usable=_formatUsable;encoding=_formatEncoding;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private void LoadFormat()
    {
        ReadOnlySpan<byte> header=Header;
        _formatUsable=Pager.PageSize-header[20];_formatEncoding=U32(header,56)&3;
        _formatReference=_headerReference;
    }
    private static EngineException Corrupt(string detail) => new(ResultCode.Corrupt, detail)
        { SqlDiagnostic = "database disk image is malformed" };
    // Fixed-width slices prove the complete field range in one bounds check.
    private static ushort U16(ReadOnlySpan<byte> page, int at) => BinaryPrimitives.ReadUInt16BigEndian(page.Slice(at, 2));
    private static uint U32(ReadOnlySpan<byte> page, int at) => BinaryPrimitives.ReadUInt32BigEndian(page.Slice(at, 4));
    private static void Put16(Span<byte> page, int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(page.Slice(at, 2), unchecked((ushort)value));
    private static void Put32(Span<byte> page, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(page.Slice(at, 4), value);
    private byte[] CopyPage(uint number) => Pager.BorrowPage(number).ToArray();
    private uint CheckPage(uint page)
    {
        uint pages = Pager.PageCount;
        if (page == 0 || page > pages || page == Pager.ReservedPage)
            throw Corrupt("B-tree page reference is outside the database.");
        return pages;
    }
    private readonly record struct Cell(long RowId, int PayloadLength, int Local, uint Overflow, uint Child, int Offset, int Size);
    private sealed record Node(uint Number, byte[] Bytes, byte Flags, Cell[] Cells, uint Right)
    {
        public bool Table => Flags is 5 or 13;
        public bool Leaf => Flags is 10 or 13;
    }
    private int LocalPayload(int payload, bool tableLeaf)
    {
        return LocalPayload(payload, tableLeaf, UsableSize);
    }
    private static int LocalPayload(int payload, bool tableLeaf, int usable)
    {
        int maximum = tableLeaf ? usable - 35 : (usable - 12) * 64 / 255 - 23;
        if (payload <= maximum) return payload;
        int minimum = (usable - 12) * 32 / 255 - 23;
        int local = minimum + (payload - minimum) % (usable - 4);
        return local <= maximum ? local : minimum;
    }
    private Node ReadNode(uint pageNumber) => ReadNode(pageNumber, UsableSize);
    private Node ReadNode(uint pageNumber, int usable)
    {
        CheckPage(pageNumber);
        byte[] page = CopyPage(pageNumber);
        var layout = ValidateNode(pageNumber, page, usable, materialize: true);
        return new(pageNumber, page, layout.Flags, layout.Cells!, layout.Right);
    }
    // Like an initialized native MemPage, a borrowed reader only needs proof
    // that the resident layout is valid. Materialize cells for structural edits
    // without making every first read allocate a page copy and Cell array.
    private (byte Flags, Cell[]? Cells, uint Right) ValidateNode(uint pageNumber,
        ReadOnlySpan<byte> page, int usable, bool materialize = false, bool readOnly = false)
    {
        int h = pageNumber == 1 ? 100 : 0;
        byte flags = page[h];
        if (flags is not (2 or 5 or 10 or 13)) throw Corrupt("Invalid B-tree page type.");
        bool leaf = flags is 10 or 13, table = flags is 5 or 13;
        int count = U16(page, h + 3), pointers = h + (leaf ? 8 : 12);
        int content = U16(page, h + 5); if (content == 0) content = 65536;
        if (count > (usable - pointers) / 2 || content < pointers + 2 * count || content > usable || !readOnly && page[h + 7] > 60)
            throw Corrupt("Invalid B-tree page header.");
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        int free = readOnly ? 0 : U16(page, h + 1), last = 0, freeCount = 0;
        while (free != 0)
        {
            if (free < content || free > usable - 4 || free <= last) throw Corrupt("Invalid B-tree freeblock chain.");
            int next = U16(page, free), size = U16(page, free + 2);
            if (size < 4 || size > usable - free || (next != 0 && next < free + size + 4))
                throw Corrupt("Overlapping or truncated B-tree freeblock.");
            freeCount++; last = free; free = next;
        }
        // Preserve complete overlap/fragment validation without a List and
        // backing array for every decoded page. Sorting packed ranges orders
        // first by start; ties still necessarily fail the overlap check.
        int rangeCount = count + freeCount;
        ulong[]? rentedRanges = null;
        Span<ulong> occupied = rangeCount <= 128 ? stackalloc ulong[rangeCount] :
            (rentedRanges = ArrayPool<ulong>.Shared.Rent(rangeCount)).AsSpan(0, rangeCount);
        try
        {
            int rangeIndex = 0;
            for (free = readOnly ? 0 : U16(page, h + 1); free != 0; free = U16(page, free))
                occupied[rangeIndex++] = ((ulong)(uint)free << 32) | (uint)(free + U16(page, free + 2));
            Cell[]? cells = materialize ? new Cell[count] : null;
            long previousRowid = 0;
            for (int i = 0; i < count; i++)
            {
                int offset = U16(page, pointers + i * 2), at = offset;
                if (offset < content || offset >= usable) throw Corrupt("Invalid B-tree cell offset.");
                uint child = 0;
                if (!leaf)
                {
                    if (at > usable - 4) throw Corrupt("Truncated B-tree child pointer.");
                    child = U32(page, at); CheckPage(child); at += 4;
                }
                int payload = 0, local = 0; uint overflow = 0; long rowid = 0;
                if (!table || leaf)
                {
                    ulong size = SqliteVarint.Read(page.Slice(at, usable - at), out int used); at += used;
                    if (size > maximumPayload)
                        throw Corrupt("Invalid B-tree payload length.");
                    payload = (int)size;
                }
                if (table)
                {
                    rowid = unchecked((long)SqliteVarint.Read(page.Slice(at, usable - at), out int used)); at += used;
                }
                if (!table || leaf)
                {
                    local = LocalPayload(payload, table && leaf, usable);
                    if (local > usable - at) throw Corrupt("Truncated local B-tree payload.");
                    at += local;
                    if (local < payload)
                    {
                        if (at > usable - 4) throw Corrupt("Truncated overflow pointer.");
                        overflow = U32(page, at); CheckPage(overflow); at += 4;
                    }
                }
                int cellSize = Math.Max(4, at - offset);
                if (cellSize > usable - offset) throw Corrupt("Truncated B-tree cell.");
                occupied[rangeIndex++] = ((ulong)(uint)offset << 32) | (uint)(offset + cellSize);
                if (cells is not null) cells[i] = new(rowid, payload, local, overflow, child, offset, cellSize);
                if (!readOnly && table && i != 0 && previousRowid >= rowid) throw Corrupt("B-tree rowids are not ordered.");
                previousRowid = rowid;
            }
            occupied.Sort();
            int covered = content, fragments = 0;
            foreach (ulong range in occupied)
            {
                int start = (int)(range >> 32), end = (int)(uint)range;
                if (covered > start) throw Corrupt("B-tree cells or freeblocks overlap.");
                fragments += start - covered; covered = end;
            }
            fragments += usable - covered;
            if (!readOnly && fragments != page[h + 7]) throw Corrupt("B-tree fragment count mismatch.");
            uint right = leaf ? 0 : U32(page, h + 8);
            if (!leaf) CheckPage(right);
            return (flags, cells, right);
        }
        finally { if (rentedRanges is not null) ArrayPool<ulong>.Shared.Return(rentedRanges); }
    }
    private byte[] Payload(Node node, Cell cell, HashSet<uint>? pages = null)
    {
        var result = new byte[cell.PayloadLength];
        int prefix = node.Leaf ? 0 : 4;
        SqliteVarint.Read(node.Bytes.AsSpan(cell.Offset + prefix), out int lengthBytes); prefix += lengthBytes;
        if (node.Table) { SqliteVarint.Read(node.Bytes.AsSpan(cell.Offset + prefix), out int rowidBytes); prefix += rowidBytes; }
        node.Bytes.AsSpan(cell.Offset + prefix, cell.Local).CopyTo(result);
        if (cell.Overflow == 0) return result;
        int copied = cell.Local, usable = UsableSize;
        uint overflow = cell.Overflow;
        var seen = pages ?? new HashSet<uint> { node.Number };
        while (copied < result.Length)
        {
            CheckPage(overflow);
            if (!seen.Add(overflow)) throw Corrupt("Cyclic or multiply referenced overflow page.");
            ReadOnlySpan<byte> page = Pager.BorrowPage(overflow);
            int take = Math.Min(usable - 4, result.Length - copied);
            page.Slice(4, take).CopyTo(result.AsSpan(copied)); copied += take;
            overflow = U32(page, 0);
        }
        if (overflow != 0) throw Corrupt("Overflow chain is longer than its payload.");
        return result;
    }

    public IReadOnlyList<BtreeRow> ReadTable(uint root) => ReadTable(root, null);
    private List<BtreeRow> ReadTable(uint root, Action? progress)
    {
        var rows = new List<BtreeRow>(); var seen = new HashSet<uint>();
        ReadTableTree(root, rows, seen, 0, null, null, progress);
        return rows;
    }
    private void ReadTableTree(uint page, List<BtreeRow>? rows, HashSet<uint> seen, int depth, long? lower, long? upper, Action? progress)
    {
        if (depth > 64 || !seen.Add(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
        Node node = ReadNode(page);
        if (!node.Table) throw Corrupt("Expected a rowid table B-tree.");
        if (node.Cells.Length == 0 && depth != 0) throw Corrupt("Empty non-root B-tree page.");
        foreach (Cell cell in node.Cells)
        {
            if ((lower.HasValue && cell.RowId <= lower.Value) || (upper.HasValue && cell.RowId > upper.Value))
                throw Corrupt("B-tree rowid violates its parent bounds.");
            if (node.Leaf) { progress?.Invoke(); rows?.Add(new(cell.RowId, Payload(node, cell, seen))); }
            else { ReadTableTree(cell.Child, rows, seen, depth + 1, lower, cell.RowId, progress); lower = cell.RowId; }
        }
        if (!node.Leaf) ReadTableTree(node.Right, rows, seen, depth + 1, lower, upper, progress);
    }
    public BtreeRow? SeekTable(uint root, long rowid)
    {
        if (!LocateTableRecord(root, rowid, out Cell cell, out ReadOnlySpan<byte> local, out int usable)) return null;
        return new(rowid, cell.Overflow == 0 ? local.ToArray() : ReadLocatedPayload(cell, local, usable, _tablePosition.Page));
    }
    internal bool ContainsTableRow(uint root, long rowid)
    {
        // OP_NotExists can use the cursor's last comparison without rereading
        // its leaf. Enter the snapshot first: a new WAL image invalidates this
        // proof even when no page has yet been fetched by this connection.
        Pager.BeginRead();
        SelectTablePosition(root, rowid);
        if (_tablePosition.Page != 0 && HasTablePosition(root, rowid))
        {
            if (rowid == _tablePosition.Key) return _tablePosition.Found;
            if (_tablePosition.AtEnd && rowid > _tablePosition.Key) return false;
        }
        return LocateTableRecord(root, rowid, out _, out _, out _);
    }

    [System.Runtime.CompilerServices.SkipLocalsInit] // Only the initialized visited prefix is inspected.
    private bool LocateTableRecord(uint root, long rowid, out Cell selected, out ReadOnlySpan<byte> local, out int usable)
    {
        usable = UsableSize;
        SelectTablePosition(root, rowid);
        uint page = root; long? lower = null, upper = null;
        if (HasTablePosition(root, rowid))
        { page = _tablePosition.Page; lower = _tablePosition.Lower; upper = _tablePosition.Upper; }
        Span<uint> visited = stackalloc uint[64]; int depth = 0;
        selected = default; local = default;
        while (true)
        {
            uint pageCount = CheckPage(page);
            if (depth == visited.Length || visited[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
            visited[depth++] = page;
            ReadOnlySpan<byte> bytes = ReadCursorBytes(page, usable, pageCount);
            int h = page == 1 ? 100 : 0; byte flags = bytes[h];
            if (flags is not (5 or 13)) throw Corrupt("Expected a rowid table B-tree.");
            bool leaf = flags == 13;
            int count = U16(bytes, h + 3), pointers = h + (leaf ? 8 : 12);
            if (count == 0 && page != root) throw Corrupt("Empty non-root B-tree page.");
            int slot; bool equal;
            if (leaf) slot = TableSlot(bytes, root, page, pointers, count, true, usable, rowid, out equal);
            else
            {
                // Retain the parent bounds already discovered by binary search.
                // Re-decoding both separators afterward adds work to every
                // random seek; only an exact interior hit needs its predecessor.
                int low = 0, high = count; equal = false;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    long current = TableKeyAt(bytes, pointers, middle, false, usable);
                    if (current < rowid) { low = middle + 1; lower = current; }
                    else if (current > rowid) { high = middle; upper = current; }
                    else
                    {
                        low = middle; upper = rowid;
                        if (middle > 0) lower = TableKeyAt(bytes, pointers, middle - 1, false, usable);
                        equal = true; break;
                    }
                }
                slot = low;
            }
            if (leaf)
            {
                RememberTablePosition(root, page, lower, upper, rowid, slot, equal, count);
                if (!equal) return false;
                int start = U16(bytes, pointers + slot * 2), at = start;
                int length;
                if (bytes[at] < 128) length = bytes[at++];
                else { length = (int)SqliteVarint.Read(bytes[at..usable], out int used); at += used; }
                // MemPage validation already proved the complete cell bounds.
                // The key comparison is finished: skip its actual varint bytes
                // (including noncanonical and nine-byte encodings), then borrow
                // a local payload without rebuilding/rechecking a Cell value.
                int lastKeyByte = at + 8;
                while (at < lastKeyByte && bytes[at] >= 128) at++;
                at++;
                if (length <= usable - 35) { local = bytes.Slice(at, length); return true; }
                int content = U16(bytes, h + 5); if (content == 0) content = 65536;
                ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
                selected = ParseTableCell(bytes, start, true, content, usable, maximumPayload, out int offset);
                local = bytes.Slice(offset, selected.Local); return true;
            }
            page = slot < count ? U32(bytes, U16(bytes, pointers + slot * 2)) : U32(bytes, h + 8);
        }
    }

    private byte[] ReadLocatedPayload(Cell cell, ReadOnlySpan<byte> local, int usable, uint owner)
    {
        byte[] payload = new byte[cell.PayloadLength]; ReadLocatedPayload(cell,local,usable,owner,payload);return payload;
    }
    private void ReadLocatedPayload(Cell cell, ReadOnlySpan<byte> local, int usable, uint owner,Span<byte> payload)
    {
        local.CopyTo(payload);
        int copied = cell.Local; uint overflow = cell.Overflow; HashSet<uint>? seen = null;
        Span<uint> shortChain=stackalloc uint[8];int visited=0;
        while (copied < payload.Length)
        {
            CheckPage(overflow);
            if (overflow == owner) throw Corrupt("Cyclic overflow chain.");
            if(visited<shortChain.Length)
            {if(shortChain[..visited].Contains(overflow))throw Corrupt("Cyclic overflow chain.");shortChain[visited++]=overflow;}
            else
            {
                if(seen is null){seen=[];foreach(uint page in shortChain)seen.Add(page);}
                if(!seen.Add(overflow))throw Corrupt("Cyclic overflow chain.");
            }
            ReadOnlySpan<byte> bytes = Pager.BorrowPage(overflow);
            int take = Math.Min(usable - 4, payload.Length - copied);
            bytes.Slice(4, take).CopyTo(payload[copied..]); copied += take; overflow = U32(bytes, 0);
        }
        if (overflow != 0) throw Corrupt("Overflow chain is longer than its payload.");
    }
    private ReadOnlySpan<byte> ReadTransferPayload(Cell cell,ReadOnlySpan<byte> local,int usable,uint owner,ref byte[]? scratch)
    {
        if(scratch is null || scratch.Length<cell.PayloadLength)
        {
            byte[] next=ArrayPool<byte>.Shared.Rent(cell.PayloadLength);
            if(scratch is not null)ArrayPool<byte>.Shared.Return(scratch,clearArray:true);
            scratch=next;
        }
        var payload=scratch.AsSpan(0,cell.PayloadLength);
        ReadLocatedPayload(cell,local,usable,owner,payload);return payload;
    }
    private static Cell ParseTableCell(ReadOnlySpan<byte> bytes, int offset, bool leaf, int content, int usable, ulong maximumPayload, out int payloadOffset)
    {
        if (offset < content || offset > usable - 4) throw Corrupt("Invalid B-tree cell offset.");
        int at = offset; ulong payload = 0; uint child = 0;
        if (!leaf) { child = U32(bytes, at); at += 4; }
        else if (bytes[at] < 128) payload = bytes[at++];
        else { payload = SqliteVarint.Read(bytes[at..usable], out int used); at += used; }
        long rowid;
        if (at < usable && bytes[at] < 128) rowid = bytes[at++];
        else { rowid = unchecked((long)SqliteVarint.Read(bytes[at..usable], out int keyBytes)); at += keyBytes; }
        payloadOffset = at;
        if (payload > maximumPayload)
            throw Corrupt("Invalid B-tree payload length.");
        int length = (int)payload, local = leaf ? LocalPayload(length, true, usable) : 0;
        if (local > usable - at) throw Corrupt("Truncated B-tree payload.");
        at += local; uint overflow = 0;
        if (local < length)
        {
            if (at > usable - 4) throw Corrupt("Truncated overflow pointer.");
            overflow = U32(bytes, at); at += 4;
        }
        return new(rowid, length, local, overflow, child, offset, Math.Max(4, at - offset));
    }
    public IReadOnlyList<byte[]> ReadIndex(uint root, KeyField[]? fields = null)
    {
        var records = new List<byte[]>(); ReadIndexTree(root, records, new HashSet<uint>(), 0);
        if (fields is not null)
            for (int i = 1; i < records.Count; i++) if (CompareRecords(records[i - 1], records[i], fields) >= 0)
                throw Corrupt("Index keys are not strictly ordered.");
        return records;
    }
    private void ReadIndexTree(uint page, List<byte[]>? records, HashSet<uint> seen, int depth, Action? progress = null)
    {
        if (depth > 64 || !seen.Add(page)) throw Corrupt("Cyclic or excessively deep index B-tree.");
        Node node = ReadNode(page);
        if (node.Table) throw Corrupt("Expected an index B-tree.");
        if (node.Cells.Length == 0 && depth != 0) throw Corrupt("Empty non-root B-tree page.");
        foreach (Cell cell in node.Cells)
        {
            if (!node.Leaf) ReadIndexTree(cell.Child, records, seen, depth + 1, progress);
            progress?.Invoke();
            records?.Add(Payload(node, cell, seen));
        }
        if (!node.Leaf) ReadIndexTree(node.Right, records, seen, depth + 1, progress);
    }
    private int CompareRecords(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, KeyField[]? fields)
    {
        TextEncoding encoding = Encoding;
        return BtreeRecordComparer.Compare(left, right, fields, encoding);
    }
    /// <summary>Finds the first index key equal to a prefix, including composite/descending keys.</summary>
    public byte[]? SeekIndex(uint root, ReadOnlySpan<SqlValue> prefix, KeyField[]? fields = null)
        => SeekIndexCore(root, prefix, fields, rememberInsertion: false);
    internal byte[]? SeekIndexForInsert(uint root, ReadOnlySpan<SqlValue> prefix, KeyField[] fields)
        => SeekIndexCore(root, prefix, fields, rememberInsertion: true);
    [System.Runtime.CompilerServices.SkipLocalsInit]
    private byte[]? SeekIndexCore(uint root, ReadOnlySpan<SqlValue> prefix, KeyField[]? fields, bool rememberInsertion)
    {
        ReadFormat(out int usable,out uint storedEncoding);
        TextEncoding encoding = storedEncoding == 0 ? TextEncoding.Utf8 : (TextEncoding)storedEncoding;
        SqliteText.Validate(encoding);
        int maximumLocal = (usable - 12) * 64 / 255 - 23;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        if (TrySeekPastIndexEnd(root, prefix, fields, encoding, true, usable, maximumPayload, out uint lastPage, out int lastSlot))
        {
            if (rememberInsertion) RememberIndexInsertion(root, lastPage, lastSlot, prefix, fields!);
            return null;
        }
        bool firstInteger = !prefix.IsEmpty && prefix[0].Type == StorageClass.Integer &&
            (fields is null || fields.Length >= prefix.Length);
        long integerKey = firstInteger ? prefix[0].Integer : 0;
        bool descendingFirst = fields is { Length: > 0 } && fields[0].Descending;
        uint page = root; byte[]? candidate = null; bool rightmost = true;
        Span<uint> visited = stackalloc uint[64]; int depth = 0;
        while (true)
        {
            uint pageCount = CheckPage(page);
            if (depth == visited.Length || visited[..depth].Contains(page))
                throw Corrupt("Cyclic or excessively deep index B-tree.");
            visited[depth++] = page;
            ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable, true, maximumPayload, pageCount);
            int h = page == 1 ? 100 : 0;
            if (bytes[h] is not (2 or 10)) throw Corrupt("Expected an index B-tree.");
            bool leaf = bytes[h] == 10;
            int count = U16(bytes, h + 3), pointers = h + (leaf ? 8 : 12);
            int content = U16(bytes, h + 5); if (content == 0) content = 65536;
            int low = 0, high = count, candidateComparison = 1, candidatePayloadOffset = 0;
            int candidateCell = 0, candidateLength = 0;
            while (low < high)
            {
                int middle = (low + high) / 2;
                int offset = U16(bytes, pointers + middle * 2);
                if (!TryLocalIndexRecord(bytes, offset, leaf, content, usable, maximumLocal, maximumPayload, out int payloadOffset, out int payloadLength))
                {
                    // This borrow ends here. The owned-node path can use the
                    // only cache slot while following an overflow chain.
                    return SeekIndexWithOverflow(root, prefix, fields, encoding);
                }
                int compared;
                if (firstInteger && BtreeRecordComparer.TryCompareFirstInteger(bytes[payloadOffset..usable], integerKey, out compared))
                {
                    if (compared == 0 && prefix.Length != 1)
                        compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(payloadOffset, payloadLength),
                            prefix, fields, encoding, prefixOnly: true, firstIntegerEqual: true);
                    else if (descendingFirst) compared = -compared;
                }
                else compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(payloadOffset, payloadLength), prefix, fields, encoding, prefixOnly: true);
                if (compared < 0) low = middle + 1;
                else { high = middle; candidateComparison = compared; candidateCell = offset; candidatePayloadOffset = payloadOffset; candidateLength = payloadLength; }
            }
            if (low < count && candidateComparison == 0)
                candidate = bytes.Slice(candidatePayloadOffset, candidateLength).ToArray();
            if (leaf)
            {
                if (rightmost) RememberIndexTail(root, page, fields);
                // sqlite3BtreeIndexMoveto only tries the last-page shortcut
                // while its cursor remains there. A search on another leaf
                // retires this hint instead of comparing that tail forever.
                else if (_indexTail.Root == root) _indexTail = default;
                if (rememberInsertion && candidate is null) RememberIndexInsertion(root, page, low, prefix, fields!);
                return candidate;
            }
            rightmost &= low == count;
            page = low < count ? U32(bytes, candidateCell) : U32(bytes, h + 8);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool TryLocalIndexRecord(ReadOnlySpan<byte> bytes, int offset, bool leaf, int content,
        int usable, int maximumLocal, ulong maximumPayload, out int payloadOffset, out int payloadLength)
    {
        // sqlite3BtreeIndexMoveto handles a short local payload without building
        // CellInfo. Callers have already validated the complete page layout.
        int at = offset + (leaf ? 0 : 4), length = bytes[at];
        if (length < 128 && length <= maximumLocal)
        { payloadOffset = at + 1; payloadLength = length; return true; }
        Cell cell = ParseIndexCell(bytes, offset, leaf, content, usable, maximumPayload, out payloadOffset);
        payloadLength = cell.Local; return cell.Overflow == 0;
    }

    private static Cell ParseIndexCell(ReadOnlySpan<byte> bytes, int offset, bool leaf, int content,
        int usable, ulong maximumPayload, out int payloadOffset)
    {
        if (offset < content || offset > usable - 4) throw Corrupt("Invalid B-tree cell offset.");
        int at = offset; uint child = 0;
        if (!leaf) { child = U32(bytes, at); at += 4; }
        // btree.c getVarint32/getVarint avoid the general decoder for the usual
        // one-byte cell header. The fallback retains exact page-end checking.
        ulong payload;
        if (at < usable && bytes[at] < 128) payload = bytes[at++];
        else { payload = SqliteVarint.Read(bytes[at..usable], out int used); at += used; }
        if (payload > maximumPayload) throw Corrupt("Invalid B-tree payload length.");
        payloadOffset = at;
        int length = (int)payload, local = LocalPayload(length, false, usable);
        if (local > usable - at) throw Corrupt("Truncated local B-tree payload.");
        at += local; uint overflow = 0;
        if (local < length)
        {
            if (at > usable - 4) throw Corrupt("Truncated overflow pointer.");
            overflow = U32(bytes, at); at += 4;
        }
        return new(0, length, local, overflow, child, offset, Math.Max(4, at - offset));
    }

    private byte[]? SeekIndexWithOverflow(uint root, ReadOnlySpan<SqlValue> prefix, KeyField[]? fields, TextEncoding encoding)
    {
        uint page = root; var seen = new HashSet<uint>(); Node? candidateNode = null; Cell candidateCell = default;
        while (true)
        {
            if (!seen.Add(page) || seen.Count > 64) throw Corrupt("Cyclic or excessively deep index B-tree.");
            Node node = ReadNode(page);
            if (node.Table) throw Corrupt("Expected an index B-tree.");
            int low = 0, high = node.Cells.Length;
            int candidateComparison = 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                int compare = BtreeRecordComparer.ComparePrefix(IndexPayload(node, node.Cells[middle]), prefix, fields, encoding);
                if (compare < 0) low = middle + 1;
                else { high = middle; candidateComparison = compare; }
            }
            if (low < node.Cells.Length && candidateComparison == 0)
            {
                candidateNode = node; candidateCell = node.Cells[low];
            }
            if (node.Leaf) return candidateNode is null ? null : Payload(candidateNode, candidateCell);
            page = low < node.Cells.Length ? node.Cells[low].Child : node.Right;
        }
    }
    private ReadOnlySpan<byte> IndexPayload(Node node, Cell cell)
    {
        if (cell.Overflow != 0) return Payload(node, cell);
        int at = cell.Offset + (node.Leaf ? 0 : 4);
        SqliteVarint.Read(node.Bytes.AsSpan(at), out int used);
        return node.Bytes.AsSpan(at + used, cell.Local);
    }
    public BtreeCursor OpenTableCursor(uint root) => new(this, root);
}

