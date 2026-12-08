using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private struct TablePosition
    {
        internal uint Root, Page;
        internal ulong Image;
        internal long? Lower, Upper;
        internal long Key;
        internal int Slot;
        internal bool Found, AtEnd;
    }
    private TablePosition _tablePosition;
    private TablePosition _otherTablePosition;

    private void SelectTablePosition(uint root, long key)
    {
        if (_tablePosition.Root == root && (_otherTablePosition.Root != root || _otherTablePosition.Image != Pager.ImageVersion ||
            HasTablePosition(root, key) || !HasTablePosition(in _otherTablePosition, root, key))) return;
        // Keep one alternate cursor for common child/parent and trigger/audit
        // pairs, or the old/new leaves of a rowid-changing UPDATE. Both entries
        // retain their snapshot and parent-bound guards; misses traverse again.
        TablePosition previous = _tablePosition;
        _tablePosition = _otherTablePosition.Root == root ? _otherTablePosition : default;
        _otherTablePosition = previous;
    }

    // The local span is consumed before any further pager access. Overflow
    // records retain the owned fallback; neither form escapes through public API.
    internal bool TryBorrowTableRecord(uint root, long rowid, out ReadOnlySpan<byte> record)
    {
        if (!LocateTableRecord(root, rowid, out Cell cell, out ReadOnlySpan<byte> local, out int usable))
        { record = default; return false; }
        record = cell.Overflow == 0 ? local : ReadLocatedPayload(cell, local, usable, _tablePosition.Page);
        return true;
    }

    private bool HasTablePosition(uint root, long key) => HasTablePosition(in _tablePosition, root, key);
    private bool HasTablePosition(in TablePosition position, uint root, long key) => position.Root == root &&
        position.Image == Pager.ImageVersion &&
        (!position.Lower.HasValue || key > position.Lower.Value) &&
        (!position.Upper.HasValue || key <= position.Upper.Value);

    private void RememberTablePosition(uint root, uint page, long? lower, long? upper, long key, int slot, bool found, int count)
    {
        if (_tablePosition.Root == root && _tablePosition.Page != 0 && _tablePosition.Page != page &&
            _tablePosition.Image == Pager.ImageVersion) _otherTablePosition = _tablePosition;
        _tablePosition = new()
        {
            Root = root, Page = page, Image = Pager.ImageVersion, Lower = lower, Upper = upper,
            Key = key, Slot = slot, Found = found, AtEnd = slot >= count - (found ? 1 : 0)
        };
    }

    private void PreserveOtherLocalTablePosition(uint root, uint page, ulong before)
    {
        // A local leaf edit changes neither a different leaf nor its parent
        // bounds. Structural edits, direct writes and rollback get no exemption.
        if (_otherTablePosition.Root == root && _otherTablePosition.Page != 0 && _otherTablePosition.Page != page &&
            _otherTablePosition.Image == before) _otherTablePosition.Image = Pager.ImageVersion;
    }

    // sqlite3BtreeTableMoveto compares integer keys, not complete payloads, at
    // each binary-search step. The caller first validates the resident layout.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long TableKeyAt(ReadOnlySpan<byte> bytes, int pointers, int slot, bool leaf, int usable)
    {
        int at = U16(bytes, pointers + slot * 2);
        if (!leaf) at += 4;
        else if (bytes[at] < 128) at++;
        else { ReadCellVarint(bytes[at..usable], out int used); at += used; }
        return bytes[at] < 128 ? bytes[at] : unchecked((long)ReadCellVarint(bytes[at..usable], out _));
    }

    // btree.c keeps getVarint32's short cases beside the cursor loop. Avoid
    // inlining the whole nine-byte decoder and its truncated-input fallback
    // into every binary-search iteration; large/negative rowids still use it.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong ReadCellVarint(ReadOnlySpan<byte> bytes, out int used)
    {
        if (bytes.Length >= 3)
        {
            uint value = bytes[0];
            if (value < 128) { used = 1; return value; }
            uint next = bytes[1]; value = (value << 7) ^ next;
            if (next < 128) { used = 2; return value ^ 0x4000U; }
            next = bytes[2]; value = (value << 7) ^ next;
            if (next < 128) { used = 3; return value ^ 0x204000U; }
        }
        return ReadLongCellVarint(bytes, out used);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ulong ReadLongCellVarint(ReadOnlySpan<byte> bytes, out int used) => SqliteVarint.Read(bytes, out used);

    private int TableSlot(ReadOnlySpan<byte> bytes, uint root, uint page, int pointers, int count,
        bool leaf, int usable, long key, out bool equal)
    {
        if (leaf && _tablePosition.Root == root && _tablePosition.Page == page && _tablePosition.Image == Pager.ImageVersion)
        {
            if (_tablePosition.Key == key) { equal = _tablePosition.Found; return _tablePosition.Slot; }
            if (_tablePosition.AtEnd && key > _tablePosition.Key) { equal = false; return count; }
            // sqlite3BtreeTableMoveto tries Next for consecutive integer keys.
            // Stay on the proven resident leaf here; crossing a page or a hole
            // retains the ordinary checked traversal and binary search.
            int next = _tablePosition.Slot + 1;
            if (_tablePosition.Found && _tablePosition.Key != long.MaxValue && key == _tablePosition.Key + 1 &&
                next < count && TableKeyAt(bytes, pointers, next, true, usable) == key)
            { equal = true; return next; }
        }
        int low = 0, high = count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            long current = TableKeyAt(bytes, pointers, middle, leaf, usable);
            if (current < key) low = middle + 1;
            else if (current > key) high = middle;
            else { equal = true; return middle; }
        }
        equal = false; return low;
    }
}
