using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    // btreeOverwriteContent: a positioned local record of unchanged length
    // needs only a payload patch, not cell reconstruction or a page workspace.
    private bool TryOverwriteTableLocal(uint root, long rowid, ReadOnlySpan<byte> record)
    {
        if (!HasTablePosition(root, rowid)) return false;
        int usable = UsableSize;
        uint page = _tablePosition.Page;
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(page, usable);
        int h = page == 1 ? 100 : 0;
        if (bytes[h] != 13) throw Corrupt("Expected a table leaf.");
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)Pager.PageCount * (uint)usable);
        Cell cell = ParseTableCell(bytes, U16(bytes, h + 8 + _tablePosition.Slot * 2), true,
            content, usable, maximumPayload, out int payload);
        if (cell.RowId != rowid) throw Corrupt("Table position does not match its key.");
        if (cell.Overflow != 0 || cell.PayloadLength != record.Length) return false;
        if (bytes.Slice(payload, record.Length).SequenceEqual(record)) return true;
        ulong before = Pager.ImageVersion;
        Pager.PatchPage(page, payload, record);
        PreserveOtherLocalTablePosition(root, page, before);
        RememberResidentPage(Pager.RememberBtreeLayout(page, usable));
        _tablePosition.Image = Pager.ImageVersion;
        return true;
    }
}
