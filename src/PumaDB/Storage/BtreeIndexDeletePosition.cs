using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private uint _indexDeleteRoot;
    private PageReference _indexDeletePage;
    private int _indexDeleteSlot;
    private uint _indexDeleteParent;
    private int _indexDeleteParentSlot;
    private ulong _indexDeleteImage;

    private void RememberIndexDeletion(uint root, PageReference page, int slot, int count, uint parent = 0, int parentSlot = 0)
    {
        _indexDeleteRoot = root; _indexDeletePage = page;
        _indexDeleteSlot = Math.Min(slot, count - 1);
        _indexDeleteParent = parent; _indexDeleteParentSlot = parentSlot;
        _indexDeleteImage = Pager.ImageVersion;
    }

    // After deleting a leaf cell, its successor occupies the vacated slot.
    // Retain that resident position like a BtCursor, without retaining a pin.
    // A complete exact-key comparison is required before skipping the root
    // search. The image proof also rejects changes to ancestry or ownership;
    // only proven local edits and changes to a different table advance it.
    private bool TryUseIndexDeletion(uint root, ReadOnlySpan<SqlValue> key, KeyField[] fields,
        int usable, int maximumLocal, ulong maximumPayload, TextEncoding encoding, out uint page, out int slot)
    {
        page = 0; slot = 0;
        if (_indexDeleteRoot != root || _indexDeleteImage != Pager.ImageVersion || _indexDeleteSlot < 0 || key.IsEmpty ||
            !_indexDeletePage.TryGetBtreeSpan(Pager.PageCount, usable, true, out var bytes)) return false;
        uint number = _indexDeletePage.PageNumber;
        int h = number == 1 ? 100 : 0, atSlot = _indexDeleteSlot;
        if (bytes[h] != 10 || atSlot >= U16(bytes, h + 3)) return false;
        int content = U16(bytes, h + 5); if (content == 0) content = 65536;
        if (!TryLocalIndexRecord(bytes, U16(bytes, h + 8 + atSlot * 2), true, content, usable,
            maximumLocal, maximumPayload, out int at, out int length)) return false;
        int compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(at, length), key, fields, encoding, prefixOnly: false);
        // A descending deletion sequence consumes the predecessor instead.
        // The same resident/image proof covers this neighboring slot; neither
        // direction may bypass the root search without a complete key match.
        if (compared > 0 && atSlot > 0)
        {
            atSlot--;
            if (!TryLocalIndexRecord(bytes, U16(bytes, h + 8 + atSlot * 2), true, content, usable,
                maximumLocal, maximumPayload, out at, out length)) return false;
            compared = BtreeRecordComparer.CompareValidatedValues(bytes.Slice(at, length), key, fields, encoding, prefixOnly: false);
        }
        if (compared != 0) return false;
        RememberResidentPage(_indexDeletePage);
        page = number; slot = atSlot; return true;
    }
}
