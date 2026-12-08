using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // Keep encoded index registers through the sorted transfer loop. A guarded
    // rightmost page plus a strict encoded-key comparison proves the insertion
    // slot without decoding every source field into SQL values.
    internal bool TryAppendTransferredIndexRecord(uint root, ReadOnlySpan<byte> record, KeyField[] fields)
    {
        BeginMutation();
        if (_indexTail.Root != root || _indexTail.Page == 0 || _indexTail.Image != Pager.ImageVersion ||
            !ReferenceEquals(_indexTail.Fields, fields)) return false;
        int usable = UsableSize, maximumLocal = (usable - 12) * 64 / 255 - 23;
        if (record.Length > maximumLocal) return false;
        if (Array.Exists(fields, field => (int)field.Collation >= 3)) return false;
        // Reading the format header can recycle an unpinned leaf with a
        // one-page cache. Resolve encoding before borrowing destination bytes.
        TextEncoding encoding = Encoding;
        uint page = _indexTail.Page;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        var bytes = ReadValidatedBytes(page, usable, true, maximumPayload);
        int h = page == 1 ? 100 : 0, count = U16(bytes, h + 3), content = U16(bytes, h + 5);
        if (bytes[h] != 10 || U16(bytes, h + 1) != 0) return false;
        if (content == 0) content = 65536;
        int size = Math.Max(4, SqliteVarint.Length((ulong)record.Length) + record.Length), destination = content - size;
        if (destination < h + 8 + (count + 1) * 2) return false;
        if (count != 0)
        {
            if (!TryLocalIndexRecord(bytes, U16(bytes, h + 8 + (count - 1) * 2), true, content, usable,
                maximumLocal, maximumPayload, out int at, out int length) ||
                BtreeRecordComparer.CompareValidatedRecords(bytes.Slice(at, length), record, fields, encoding) >= 0) return false;
        }
        else if (page != root) return false;
        ulong before = Pager.ImageVersion;
        Pager.PatchPage(page, new PositionedIndexCellPatch(h, count, count, destination, size, record));
        RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
        if (_recentPage.IsCurrent) _recentPage.RememberIndexRecords();
        if (_tablePosition.Image == before) _tablePosition.Image = Pager.ImageVersion;
        if (_otherTablePosition.Image == before) _otherTablePosition.Image = Pager.ImageVersion;
        if (_indexDeleteImage == before) _indexDeleteImage = Pager.ImageVersion;
        _indexTail.Image = Pager.ImageVersion;
        return true;
    }

    // insert.c/OP_RowCell/BTREE_PREFORMAT: caller owns a copy of a validated
    // local source cell with the same rowid. The append proof is independent of
    // source page geometry. Splits, holes, overflow and replacement use the
    // ordinary insertion path; no source overflow pointer enters this method.
    internal void UpsertTransferredTableCell(uint root, long rowid, ReadOnlySpan<byte> cell,
        int recordOffset, int recordLength)
    {
        BeginMutation(); SelectTablePosition(root, rowid);
        bool preserveOther = _otherTablePosition.Page != 0 && _otherTablePosition.Root != root && _otherTablePosition.Image == Pager.ImageVersion;
        bool preserveIndex = _indexTail.Page != 0 && _indexTail.Root != root && _indexTail.Image == Pager.ImageVersion;
        bool preserveDeletion = _indexDeleteRoot != root && _indexDeleteImage == Pager.ImageVersion;
        if (!TryAppendTransferredCell(root, rowid, cell, recordLength))
            UpsertTableCore(root, rowid, cell.Slice(recordOffset, recordLength));
        if (preserveOther) _otherTablePosition.Image = Pager.ImageVersion;
        if (preserveIndex) _indexTail.Image = Pager.ImageVersion;
        if (preserveDeletion) _indexDeleteImage = Pager.ImageVersion;
    }

    private bool TryAppendTransferredCell(uint root, long rowid, ReadOnlySpan<byte> cell, int recordLength)
    {
        if (!_tablePosition.AtEnd || !HasTablePosition(root, rowid) || rowid < _tablePosition.Key ||
            rowid == _tablePosition.Key && _tablePosition.Found) return false;
        int usable = UsableSize;
        if (recordLength > usable - 35) return false;
        uint page = _tablePosition.Page; ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable);
        int h = page == 1 ? 100 : 0;
        if (bytes[h] != 13 || U16(bytes, h + 1) != 0) return false;
        int count = U16(bytes, h + 3), content = U16(bytes, h + 5);
        if (content == 0) content = 65536;
        int destination = content - cell.Length;
        if (destination < h + 8 + (count + 1) * 2) return false;
        Span<byte> header = stackalloc byte[4], pointer = stackalloc byte[2];
        Put16(header, 0, count + 1); Put16(header, 2, destination); Put16(pointer, 0, destination);
        ulong before = Pager.ImageVersion;
        Pager.PatchPage(page, h + 3, header, h + 8 + count * 2, pointer, destination, cell);
        PreserveOtherLocalTablePosition(root, page, before);
        RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
        _tablePosition.Image = Pager.ImageVersion; _tablePosition.Key = rowid;
        _tablePosition.Slot = count; _tablePosition.Found = true;
        return true;
    }
}
