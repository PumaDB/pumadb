using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private void RelocatePage(uint source, uint destination)
    {
        if (source == destination) return;
        RelocatePage(source, destination, ReadPointerMap(source));
    }
    private void RelocatePage(uint source, uint destination, (byte Type, uint Parent) map)
    {
        if (map.Type is < 1 or > 5 || map.Type == 2) throw Corrupt("Cannot relocate an unowned or free page.");
        byte[] bytes = CopyPage(source);
        if (map.Type == 4)
        {
            byte[] parent = CopyPage(map.Parent);
            if (U32(parent, 0) != source) throw Corrupt("Overflow pointer-map parent mismatch.");
            Put32(parent, 0, destination); Pager.WritePage(map.Parent, parent);
        }
        else if (map.Type is 3 or 5)
        {
            Node parent = ReadNode(map.Parent); bool found = false;
            foreach (Cell cell in parent.Cells)
            {
                if (map.Type == 5 && cell.Child == source)
                { Put32(parent.Bytes, cell.Offset, destination); found = true; break; }
                if (map.Type == 3 && cell.Overflow == source)
                {
                    int at = cell.Offset + (parent.Leaf ? 0 : 4);
                    SqliteVarint.Read(parent.Bytes.AsSpan(at), out int used); at += used;
                    if (parent.Table) { SqliteVarint.Read(parent.Bytes.AsSpan(at), out used); at += used; }
                    Put32(parent.Bytes, at + cell.Local, destination); found = true; break;
                }
            }
            if (!found && map.Type == 5 && parent.Right == source)
            { Put32(parent.Bytes, (parent.Number == 1 ? 100 : 0) + 8, destination); found = true; }
            if (!found) throw Corrupt("B-tree pointer-map parent mismatch.");
            Pager.WritePage(map.Parent, parent.Bytes);
        }
        Pager.WritePage(destination, bytes); PutPointerMap(destination, map.Type, map.Parent);
        if (map.Type is 1 or 5)
        {
            Node moved = ReadNode(destination);
            foreach (Cell cell in moved.Cells)
            {
                if (!moved.Leaf) PutPointerMap(cell.Child, 5, destination);
                if (cell.Overflow != 0) PutPointerMap(cell.Overflow, 3, destination);
            }
            if (!moved.Leaf) PutPointerMap(moved.Right, 5, destination);
        }
        else
        {
            uint next = U32(bytes, 0); if (next != 0) PutPointerMap(next, 4, destination);
        }
    }
    private SortedSet<uint> ReadFreelist()
    {
        byte[] header = CopyPage(1); uint next = U32(header, 32), count = U32(header, 36);
        var pages = new SortedSet<uint>();
        while (next != 0)
        {
            CheckPage(next);
            if (next == 1 || IsPointerMap(next) || !pages.Add(next)) throw Corrupt("Invalid or cyclic freelist.");
            byte[] trunk = CopyPage(next); uint leaves = U32(trunk, 4);
            if (leaves > UsableSize / 4 - 2) throw Corrupt("Oversized freelist trunk.");
            for (int i = 0; i < leaves; i++)
            {
                uint leaf = U32(trunk, 8 + i * 4); CheckPage(leaf);
                if (leaf == 1 || IsPointerMap(leaf) || !pages.Add(leaf)) throw Corrupt("Duplicate or invalid freelist page.");
            }
            next = U32(trunk, 0);
        }
        if (pages.Count != count) throw Corrupt("Freelist page count mismatch.");
        return pages;
    }
    private void WriteFreelist(IEnumerable<uint> freePages)
    {
        uint[] pages = freePages.Order().ToArray(); int capacity = UsableSize / 4 - 8;
        for (int i = 0; i < pages.Length;)
        {
            uint trunk = pages[i++]; int take = Math.Min(capacity, pages.Length - i), following = i + take;
            byte[] data = new byte[Pager.PageSize]; Put32(data, 0, following < pages.Length ? pages[following] : 0); Put32(data, 4, (uint)take);
            for (int j = 0; j < take; j++) Put32(data, 8 + j * 4, pages[i + j]);
            Pager.WritePage(trunk, data); i = following;
        }
        foreach (uint page in pages) PutPointerMap(page, 2, 0);
        byte[] header = CopyPage(1); Put32(header, 32, pages.Length == 0 ? 0 : pages[0]); Put32(header, 36, (uint)pages.Length); Pager.WritePage(1, header);
    }
    private void RemoveVacuumFreePage(uint page)
    {
        // allocateBtreePage(BTALLOC_EXACT) changes only the owning trunk and,
        // when promoting a leaf to replace a trunk, its preceding link. The
        // complete freelist was validated before this partial vacuum began.
        byte[] header = CopyPage(1);
        uint count = U32(header, 36), trunkNumber = U32(header, 32), previous = 0;
        for (uint visited = 0; trunkNumber != 0 && visited < count; visited++)
        {
            byte[] trunk = CopyPage(trunkNumber);
            uint leaves = U32(trunk, 4), next = U32(trunk, 0);
            if (leaves > UsableSize / 4 - 2) throw Corrupt("Oversized freelist trunk.");
            if (trunkNumber == page)
            {
                uint replacement = next;
                if (leaves != 0)
                {
                    replacement = U32(trunk, 8);
                    // Preserve the other leaves and the next-trunk link. No
                    // pointer-map changes are needed: this page remains free.
                    trunk.AsSpan(12, checked((int)(leaves - 1) * 4)).CopyTo(trunk.AsSpan(8));
                    Put32(trunk, 4, leaves - 1);
                    Pager.WritePage(replacement, trunk);
                }
                if (previous == 0) Put32(header, 32, replacement);
                else
                {
                    byte[] parent = CopyPage(previous);
                    Put32(parent, 0, replacement); Pager.WritePage(previous, parent);
                }
                Put32(header, 36, count - 1); Pager.WritePage(1, header);
                return;
            }
            for (int index = 0; index < leaves; index++)
            {
                if (U32(trunk, 8 + index * 4) != page) continue;
                Put32(trunk, 8 + index * 4, U32(trunk, checked(4 + (int)leaves * 4)));
                Put32(trunk, 4, leaves - 1); Pager.WritePage(trunkNumber, trunk);
                Put32(header, 36, count - 1); Pager.WritePage(1, header);
                return;
            }
            previous = trunkNumber; trunkNumber = next;
        }
        throw Corrupt("Vacuum page is missing from the freelist.");
    }
    /// <summary>
    /// Relocate auto-vacuum pages and truncate freed tail pages. Full non-auto-vacuum
    /// compaction rebuilds all schema-owned trees and preserves logical rowids.
    /// </summary>
    public int Vacuum(bool incremental = false, int maximumPages = int.MaxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumPages);
        if (!AutoVacuum)
        {
            if (incremental || maximumPages == 0) return 0;
            uint before = Pager.PageCount; RebuildDatabase(); return checked((int)(before - Math.Min(before, Pager.PageCount)));
        }
        // autoVacuumCommit rejects an impossible final reserved page even
        // when no free pages (or no callback-authorized work) remain.
        if (!incremental && (IsPointerMap(Pager.PageCount) || IsPending(Pager.PageCount)))
            throw Corrupt("Auto-vacuum image ends at a reserved page.");
        if (maximumPages == 0) return 0;
        BeginMutation(); SortedSet<uint> free = ReadFreelist(); uint tail = Pager.PageCount, roots = GetMeta(4); int removed = 0;
        bool partial = incremental && maximumPages < free.Count;
        while (free.Count > 0 && tail > roots && removed < maximumPages)
        {
            if (IsPointerMap(tail) || IsPending(tail)) { tail--; continue; }
            var map = ReadPointerMap(tail);
            // incrVacuumStep may move a child or overflow page, never a
            // schema root. Root relocation belongs to CREATE/DROP only.
            if (map.Type == 1) throw Corrupt("Vacuum tail is marked as a B-tree root.");
            bool tailIsFree = free.Remove(tail);
            if (tailIsFree != (map.Type == 2)) throw Corrupt("Vacuum tail pointer-map disagrees with the freelist.");
            if (!tailIsFree)
            {
                uint destination = free.Min;
                if (destination >= tail) throw Corrupt("Freelist extends past vacuum's image.");
                free.Remove(destination);
                if (partial) RemoveVacuumFreePage(destination);
                RelocatePage(tail, destination, map);
            }
            else if (partial) RemoveVacuumFreePage(tail);
            tail--; removed++;
        }
        while (tail > roots && (IsPointerMap(tail) || IsPending(tail))) tail--;
        if (tail != Pager.PageCount)
        {
            if (!partial) WriteFreelist(free);
            Pager.TruncateImage(tail);
        }
        return removed;
    }
    /// <summary>Changes FULL/INCREMENTAL in-place; adding/removing pointer maps on a populated file requires a rebuild.</summary>
    public void ConfigureAutoVacuum(bool enabled, bool incremental = false)
    {
        if (AutoVacuum == enabled)
        {
            // Meta 4 is the greatest root page, not just a boolean. Preserve it
            // when switching the reclamation policy of an existing pointer-map image.
            if (enabled && IncrementalVacuum != incremental) SetMeta(7, incremental ? 1u : 0u);
            return;
        }
        if (ReadTable(1).Count != 0 || Pager.PageCount > 1)
            throw new EngineException(ResultCode.Error, "Set auto-vacuum before creating schema objects, or rebuild with VACUUM.");
        SetMeta(4, enabled ? 1u : 0u); SetMeta(7, enabled && incremental ? 1u : 0u);
    }
    /// <summary>
    /// Repack every schema-owned tree. A specified auto-vacuum mode adds or removes
    /// pointer maps; null preserves the current file's mode. The caller owns commit/undo.
    /// </summary>
    public void Rebuild(bool? autoVacuum = null, bool incremental = false) => RebuildDatabase(autoVacuum, incremental);

    internal void Rebuild(bool? autoVacuum,bool incremental,IReadOnlyDictionary<long,string>? schemaSql,Action? progress,
        IReadOnlyDictionary<uint,KeyField[]>? changedCollations=null,uint omittedRoot=0,byte requestedReserve=0)
        => RebuildDatabase(autoVacuum,incremental,schemaSql,progress,changedCollations,omittedRoot,requestedReserve);

    // vacuum.c rebuilds logical B-trees when the destination page geometry
    // differs. Copy encoded records without SQL evaluation, preserving rowids,
    // generated values, index order, encoding and extension shadow tables.
    internal void CopyTo(BtreeDatabase destination,bool? autoVacuum=null,bool incremental=false,IReadOnlyDictionary<long,string>? schemaSql=null,Action? progress=null,
        IReadOnlyDictionary<uint,KeyField[]>? changedCollations=null,uint omittedRoot=0,byte requestedReserve=0)
    {
        if(ReferenceEquals(Pager,destination.Pager))throw new ArgumentException("A different destination pager is required.");
        byte reserve=Math.Max(Header[20],requestedReserve);
        ValidateVacuumReserve(destination.Pager.PageSize,reserve);
        var schema=ReadTable(1).ToList();var encoding=Encoding;
        OmitVacuumRoot(schema,omittedRoot);
        var roots=new SortedDictionary<uint,bool>();
        foreach(var row in schema)
        {
            progress?.Invoke();
            var fields=RecordCodec.Decode(row.Record,encoding);
            if(fields.Length<4 || fields[3].Type!=StorageClass.Integer || fields[3].Integer is <0 or >uint.MaxValue)throw Corrupt("Invalid sqlite_schema record.");
            uint root=checked((uint)fields[3].Integer);if(root==0)continue;
            if(!roots.TryAdd(root,ReadNode(root).Table))throw Corrupt("Multiple schema entries own a B-tree root.");
        }
        bool vacuum=autoVacuum??AutoVacuum,inc=autoVacuum.HasValue?incremental:IncrementalVacuum;
        byte[] header=WalFormat.EmptyDatabase(destination.Pager.PageSize);
        header[20]=reserve;Put16(header,105,destination.Pager.PageSize-reserve);
        Header.Slice(32,68).CopyTo(header.AsSpan(32));Put32(header,32,0);Put32(header,36,0);
        Put32(header,52,vacuum?1u:0u);Put32(header,64,vacuum && inc?1u:0u);
        destination.BeginMutation();destination.Pager.WritePage(1,header);destination.Pager.TruncateImage(1);
        var replacements=new Dictionary<uint,uint>(roots.Count);
        foreach(var (old,table) in roots)
        {
            uint root=table?destination.CreateTable():destination.CreateIndex();replacements.Add(old,root);
            if(table)destination.CopyTableFrom(root,this,old,progress);
            else if(changedCollations is not null && changedCollations.TryGetValue(old,out var fields))
            {
                var keys=new List<byte[]>();ReadIndexTree(old,keys,new HashSet<uint>(),0,progress);
                SortVacuumKeys(keys,fields,progress);
                destination.BuildIndex(root,keys,progress);
            }
            else destination.CopyIndexFrom(root,this,old,progress);
        }
        for(int i=0;i<schema.Count;i++)
        {
            var fields=RecordCodec.Decode(schema[i].Record,encoding);uint old=checked((uint)fields[3].Integer);
            if(old==0)continue;fields[3]=SqlValue.FromInteger(replacements[old]);
            if(schemaSql is not null && schemaSql.TryGetValue(schema[i].RowId,out string? sql))
            { if(fields.Length==4)Array.Resize(ref fields,5); fields[4]=SqlValue.FromText(sql); }
            schema[i]=new(schema[i].RowId,RecordCodec.Encode(fields,encoding));
        }
        destination.ReplaceTable(1,schema,progress);
    }

    private void RebuildDatabase(bool? autoVacuum = null, bool incremental = false,IReadOnlyDictionary<long,string>? schemaSql=null,Action? progress=null,
        IReadOnlyDictionary<uint,KeyField[]>? changedCollations=null,uint omittedRoot=0,byte requestedReserve=0)
    {
        // Read and validate every source tree before modifying the image. The
        // pager's statement/savepoint undo makes this rewrite transactional.
        bool targetAutoVacuum = autoVacuum ?? AutoVacuum;
        bool targetIncremental = autoVacuum.HasValue ? incremental : IncrementalVacuum;
        byte reserve=Math.Max(Header[20],requestedReserve);
        ValidateVacuumReserve(Pager.PageSize,reserve);
        var schema = ReadTable(1,progress); var trees = new List<(uint OldRoot, bool Table, List<BtreeRow>? Rows, List<byte[]>? Keys)>();
        var roots = new HashSet<uint>();
        OmitVacuumRoot(schema,omittedRoot);
        foreach (BtreeRow row in schema)
        {
            SqlValue[] fields = RecordCodec.Decode(row.Record, Encoding);
            if (fields.Length < 4 || fields[3].Type != StorageClass.Integer || fields[3].Integer is < 0 or > uint.MaxValue) throw Corrupt("Invalid sqlite_schema record.");
            uint root = checked((uint)fields[3].Integer); if (root == 0) continue;
            if (!roots.Add(root)) throw Corrupt("Multiple schema entries own a B-tree root.");
            Node node = ReadNode(root);
            List<byte[]>? keys=null;
            if(!node.Table)
            {
                keys=new();ReadIndexTree(root,keys,new HashSet<uint>(),0,progress);
                if(changedCollations is not null && changedCollations.TryGetValue(root,out var keyFields))
                    SortVacuumKeys(keys,keyFields,progress);
            }
            trees.Add((root, node.Table, node.Table ? ReadTable(root,progress) : null, keys));
        }
        BeginMutation(); byte[] header = CopyPage(1); Put32(header, 32, 0); Put32(header, 36, 0);
        header[20]=reserve;
        Put32(header, 52, targetAutoVacuum ? 1u : 0u); Put32(header, 64, targetAutoVacuum && targetIncremental ? 1u : 0u);
        Pager.WritePage(1, header); Pager.TruncateImage(1); WriteNode(1, 13, [], 0);
        var replacements = new Dictionary<uint, uint>();
        foreach (var tree in trees.OrderBy(t => t.OldRoot))
        {
            uint root = tree.Table ? CreateTable() : CreateIndex(); replacements.Add(tree.OldRoot, root);
            if (tree.Table) ReplaceTable(root, tree.Rows!,progress);
            else ReplaceIndexInExistingOrder(root, tree.Keys!,progress);
        }
        for (int i = 0; i < schema.Count; i++)
        {
            SqlValue[] fields = RecordCodec.Decode(schema[i].Record, Encoding); uint old = checked((uint)fields[3].Integer);
            if (old == 0) continue; fields[3] = SqlValue.FromInteger(replacements[old]);
            if(schemaSql is not null && schemaSql.TryGetValue(schema[i].RowId,out string? sql))
            { if(fields.Length==4)Array.Resize(ref fields,5); fields[4]=SqlValue.FromText(sql); }
            schema[i] = new(schema[i].RowId, RecordCodec.Encode(fields, Encoding));
        }
        ReplaceTable(1, schema,progress); SchemaCookie = unchecked(SchemaCookie + 1);
    }
    private static void ValidateVacuumReserve(int pageSize,byte reserve)
    {
        // A valid SQLite page must leave at least 480 usable bytes. Changing
        // the page size of the existing WAL database is a separate operation.
        if(pageSize-reserve<480)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
    }
    private void ReplaceIndexInExistingOrder(uint root, List<byte[]> rows, Action? progress)
    {
        // Determine the key order from the stored sequence. SQL collations and
        // descending metadata belong to schema; compacting must not reorder it.
        BuildIndex(root, rows,progress);
    }
    private void OmitVacuumRoot(List<BtreeRow> schema,uint root)
    {
        if(root==0)return;
        // vacuum.c creates sqlite_sequence only as a side effect of creating
        // a retained AUTOINCREMENT table. Its obsolete tree is not copied.
        schema.RemoveAll(row=>
        {
            var fields=RecordCodec.Decode(row.Record,Encoding);
            return fields.Length>=4 && fields[3].Type==StorageClass.Integer && fields[3].Integer==root;
        });
    }
    private void SortVacuumKeys(List<byte[]> keys,KeyField[] fields,Action? progress)
    {
        // vacuum.c reinserts records using the current collation callbacks.
        // Built-in orders remain stable and retain the streaming copy path.
        keys.Sort((left,right)=>{progress?.Invoke();return CompareRecords(left,right,fields);});
    }
    /// <summary>Structural integrity, page ownership, freelist and pointer-map verification.</summary>
    public IReadOnlyList<string> IntegrityCheck(IEnumerable<uint>? roots = null)
        =>IntegrityCheck(roots,false);
    internal IReadOnlyList<string> IntegrityCheck(IEnumerable<uint>? roots,bool partial)
    {
        var errors = new List<string>();
        try
        {
            var owned = new HashSet<uint>(); var rootList = new List<uint>();
            if(!partial)rootList.Add(1);
            if (roots is null)
            {
                foreach (BtreeRow row in ReadTable(1))
                {
                    SqlValue[] fields = RecordCodec.Decode(row.Record, Encoding);
                    if (fields.Length < 4 || fields[3].Type != StorageClass.Integer || fields[3].Integer is < 0 or > uint.MaxValue) throw Corrupt("Invalid sqlite_schema record.");
                    if (fields[3].Integer > 0) rootList.Add(checked((uint)fields[3].Integer));
                }
            }
            else rootList.AddRange(roots.Where(r => partial || r != 1));
            foreach (uint root in rootList)
            {
                Node node = ReadNode(root);
                // Validate shape and parent rowid bounds without retaining
                // every payload. CheckOwnership below checks overflow chains.
                if (node.Table) ReadTableTree(root, null, [], 0, null, null, null);
                else ReadIndexTree(root, null, [], 0);
                CheckOwnership(root, 1, 0, owned, 0);
            }
            // A table-qualified PRAGMA checks only its named B-trees. The
            // freelist and unused-page accounting require the complete root
            // population and must remain part of full-database checks only.
            if(!partial)foreach (uint free in ReadFreelist())
            {
                if (!owned.Add(free)) throw Corrupt("Page is owned by both a tree and the freelist.");
                CheckPointerMap(free, 2, 0);
            }
            if(!partial)for (uint page = 1; page <= Pager.PageCount; page++)
                if (!owned.Contains(page) && !IsPointerMap(page) && !IsPending(page)) errors.Add($"Page {page} is never used.");
        }
        catch (EngineException exception) when (exception.PrimaryCode is ResultCode.Corrupt or ResultCode.NotADatabase)
        { errors.Add(exception.Message); }
        return errors;
    }
    private void CheckPointerMap(uint page, byte type, uint parent)
    {
        if (!AutoVacuum || page == 1) return;
        if (ReadPointerMap(page) != (type, parent)) throw Corrupt($"Pointer-map mismatch for page {page}.");
    }
    private int CheckOwnership(uint page, byte type, uint parent, HashSet<uint> owned, int depth)
    {
        if (depth > 64 || !owned.Add(page)) throw Corrupt("Cyclic or multiply owned B-tree page.");
        CheckPointerMap(page, type, parent); Node node = ReadNode(page); int? childHeight = null;
        foreach (Cell cell in node.Cells)
        {
            if (!node.Leaf)
            {
                int height = CheckOwnership(cell.Child, 5, page, owned, depth + 1);
                if (childHeight.HasValue && childHeight.Value != height) throw Corrupt("B-tree child page depths differ.");
                childHeight = height;
            }
            int remaining = cell.PayloadLength - cell.Local; uint overflow = cell.Overflow, previous = page; byte kind = 3;
            while (remaining > 0)
            {
                CheckPage(overflow); if (!owned.Add(overflow)) throw Corrupt("Multiply owned overflow page.");
                CheckPointerMap(overflow, kind, previous); previous = overflow;
                byte[] bytes = CopyPage(overflow); overflow = U32(bytes, 0); kind = 4; remaining -= Math.Min(remaining, UsableSize - 4);
            }
            if (overflow != 0) throw Corrupt("Overflow chain is too long.");
        }
        if (node.Leaf) return 1;
        int rightHeight = CheckOwnership(node.Right, 5, page, owned, depth + 1);
        if (childHeight.HasValue && childHeight.Value != rightHeight) throw Corrupt("B-tree child page depths differ.");
        return rightHeight + 1;
    }
}
