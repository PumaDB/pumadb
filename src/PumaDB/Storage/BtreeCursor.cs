using PumaDB.Core;
using System.Runtime.CompilerServices;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    /// <summary>The greatest rowid, without materializing record payloads.</summary>
    public long? LastRowId(uint root)
    {
        uint page = root; Span<uint> visited = stackalloc uint[64]; int depth = 0, usable = UsableSize;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        while (true)
        {
            CheckPage(page);
            if (depth == visited.Length || visited[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
            visited[depth++] = page;
            var bytes = Pager.BorrowPage(page); int h = page == 1 ? 100 : 0;
            byte flags = bytes[h]; if (flags is not (5 or 13)) throw Corrupt("Expected a rowid table B-tree.");
            int count = U16(bytes, h + 3), pointers = h + (flags == 13 ? 8 : 12);
            int content = U16(bytes, h + 5); if (content == 0) content = 65536;
            if (count > (usable - pointers) / 2 || content < pointers + count * 2 || content > usable)
                throw Corrupt("Invalid B-tree page header.");
            if (flags == 13) return count == 0 ? null : ParseTableCell(bytes, U16(bytes, pointers + (count - 1) * 2), true, content, usable, maximumPayload, out _).RowId;
            page = U32(bytes, h + 8);
        }
    }
}

/// <summary>
/// Owned-record cursor with a reusable traversal path. Pager image versions restore
/// its rowid bookmark after writes, rollback, savepoints and changed read snapshots.
/// </summary>
public sealed class BtreeCursor
{
    private readonly BtreeDatabase.TableReadCursor _traversal;
    private long _bookmark;
    private bool _started;
    internal BtreeCursor(BtreeDatabase database, uint root) => _traversal = database.CreateReadCursor(root);
    public BtreeRow? Current { get; private set; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Set(bool found)
    { Current = found ? _traversal.CurrentOwned() : null; _started = true; if (found) _bookmark = Current!.Value.RowId; return found; }
    public bool Seek(long rowid) { _bookmark = rowid; return Set(_traversal.SeekPosition(rowid)); }
    public bool First() => Seek(long.MinValue);
    public bool Last() => Set(_traversal.LastPosition());
    public bool MoveNext()
    {
        if (!_started) return First();
        if (_bookmark == long.MaxValue) { Current = null; return false; }
        return Set(Current.HasValue && _traversal.IsCurrent ? _traversal.NextPosition() : _traversal.SeekPosition(_bookmark + 1));
    }
    public bool MovePrevious()
    {
        if (!_started) return Last();
        if (_bookmark == long.MinValue) { Current = null; return false; }
        if (Current.HasValue && _traversal.IsCurrent) return Set(_traversal.PreviousPosition());
        bool found = _traversal.SeekPosition(_bookmark);
        if (!found) return Set(_traversal.LastPosition());
        return Set(_traversal.PreviousPosition());
    }
    public bool Restore()
    {
        if (!_started) return false;
        BtreeRow? row = _traversal.SeekPosition(_bookmark) ? _traversal.CurrentOwned() : null;
        Current = row.HasValue && row.Value.RowId == _bookmark ? row : null;
        return Current.HasValue;
    }
}
