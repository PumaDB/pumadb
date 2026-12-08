using PumaDB.Values;
using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    private struct IndexTailPosition
    {
        internal uint Root, Page;
        internal ulong Image;
        internal KeyField[]? Fields;
    }
    private IndexTailPosition _indexTail;

    private void RememberIndexTail(uint root, uint page, KeyField[]? fields)
        => _indexTail = new() { Root = root, Page = page, Fields = fields, Image = Pager.ImageVersion };

    // sqlite3BtreeIndexMoveto checks the last cell on the rightmost leaf before
    // moving to the root. Only a strictly greater key proves absence here:
    // equality must still find the leftmost duplicate for our prefix API.
    private bool TrySeekPastIndexEnd(uint root, ReadOnlySpan<SqlValue> key, KeyField[]? fields,
        TextEncoding encoding, bool prefixOnly, int usable, ulong maximumPayload, out uint page, out int slot)
    {
        page = 0; slot = 0;
        if (_indexTail.Root != root || _indexTail.Page == 0 || _indexTail.Image != Pager.ImageVersion ||
            !ReferenceEquals(_indexTail.Fields, fields)) return false;
        ReadOnlySpan<byte> bytes = ReadValidatedBytes(_indexTail.Page, usable, true, maximumPayload);
        int h = _indexTail.Page == 1 ? 100 : 0;
        if (bytes[h] != 10) throw Corrupt("Expected an index leaf.");
        int count = U16(bytes, h + 3), content = U16(bytes, h + 5);
        if (content == 0) content = 65536;
        if (count != 0)
        {
            int offset = U16(bytes, h + 8 + (count - 1) * 2);
            if (!TryLocalIndexRecord(bytes, offset, true, content, usable, (usable - 12) * 64 / 255 - 23,
                maximumPayload, out int at, out int length) ||
                BtreeRecordComparer.CompareValidatedValues(bytes.Slice(at, length), key, fields, encoding, prefixOnly) >= 0)
                return false;
        }
        else if (_indexTail.Page != root) return false;
        page = _indexTail.Page; slot = count; return true;
    }

    private sealed class IndexInsertPosition
    {
        internal uint Root, Page;
        internal ulong Image;
        internal int Slot, Count;
        internal KeyField[]? Fields;
        internal SqlValue[] Prefix = [];
    }
    private IndexInsertPosition? _indexInsertPosition;

    // OP_NoConflict leaves its cursor positioned for OP_IdxInsert. Keep only
    // a failed prefix seek, with an image guard and an immutable value snapshot.
    // Every intervening pager mutation (including rollback) invalidates it.
    private void RememberIndexInsertion(uint root, uint page, int slot, ReadOnlySpan<SqlValue> prefix, KeyField[] fields)
    {
        var position = _indexInsertPosition ??= new();
        if (position.Prefix.Length != prefix.Length) position.Prefix = new SqlValue[prefix.Length];
        for (int i = 0; i < prefix.Length; i++) position.Prefix[i] = prefix[i].OwnedCopy();
        position.Root = root; position.Page = page; position.Slot = slot;
        position.Image = Pager.ImageVersion; position.Count = prefix.Length; position.Fields = fields;
    }
    private bool HasIndexInsertion(uint root, ReadOnlySpan<SqlValue> key, KeyField[]? fields)
    {
        if (_indexInsertPosition is not { } p || p.Root != root || p.Image != Pager.ImageVersion ||
            !ReferenceEquals(fields, p.Fields) || key.Length < p.Count) return false;
        for (int i = 0; i < p.Count; i++)
        {
            SqlValue a = p.Prefix[i], b = key[i];
            if (a.Type != b.Type || a.Encoding != b.Encoding) return false;
            bool equal = a.Type switch
            {
                StorageClass.Null => true,
                StorageClass.Integer => a.Integer == b.Integer,
                StorageClass.Real => a.Real == b.Real,
                _ => a.Bytes.SequenceEqual(b.Bytes),
            };
            if (!equal) return false;
        }
        return true;
    }
}
