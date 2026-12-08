using System.Runtime.CompilerServices;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // Like the cursor-at-last shortcut in sqlite3BtreeInsert, reuse the proven
    // end position for increasing rowids. General insertion handles holes,
    // overflow, replacement, and balancing when this narrow proof fails.
    private bool TryAppendTableLocal(uint root, long rowid, ReadOnlySpan<byte> record)
    {
        if (!_tablePosition.AtEnd || !HasTablePosition(root, rowid) ||
            rowid < _tablePosition.Key || rowid == _tablePosition.Key && _tablePosition.Found) return false;
        int usable = UsableSize;
        if (record.Length > usable - 35) return false;
        uint page = _tablePosition.Page;
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable);
        int h = page == 1 ? 100 : 0;
        if (bytes[h] != 13 || U16(bytes, h + 1) != 0) return false;
        int count = U16(bytes, h + 3), pointer = h + 8 + count * 2;
        int size = Math.Max(4, SqliteVarint.Length((ulong)record.Length) + SqliteVarint.Length(unchecked((ulong)rowid)) + record.Length);
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        int destination = content - size;
        if (destination < pointer + 2) return false;
        ulong before = Pager.ImageVersion;
        Pager.PatchPage(page, new AppendTableCellPatch(h, count, destination, size, rowid, record));
        PreserveOtherLocalTablePosition(root, page, before);
        RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
        _tablePosition.Image = Pager.ImageVersion; _tablePosition.Key = rowid;
        _tablePosition.Slot = count; _tablePosition.Found = true;
        return true;
    }

    // insertCell writes the header and payload directly into the writable page.
    // The no-freeblock append proof keeps the destination below all old cells;
    // existing row payloads remain valid sources even when borrowed locally.
    private readonly ref struct AppendTableCellPatch(int h, int count, int destination, int size,
        long rowid, ReadOnlySpan<byte> record) : IPagePatch
    {
        private readonly ReadOnlySpan<byte> _record = record;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Validate(int pageSize)
        {
            if (h < 0 || count < 0 || h > pageSize - 8 - (count + 1) * 2 ||
                size < 4 || destination < h + 8 + (count + 1) * 2 || destination > pageSize - size)
                throw new ArgumentOutOfRangeException(nameof(destination));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(scoped Span<byte> page)
        {
            Span<byte> cell = page.Slice(destination, size);
            int at = SqliteVarint.Write(cell, (ulong)_record.Length);
            at += SqliteVarint.Write(cell[at..], unchecked((ulong)rowid));
            _record.CopyTo(cell[at..]); cell[(at + _record.Length)..].Clear();
            Put16(page, h + 3, count + 1); Put16(page, h + 5, destination);
            Put16(page, h + 8 + count * 2, destination);
        }
    }
}
