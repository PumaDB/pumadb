using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    internal IndexReadCursor CreateIndexReadCursor(uint root, KeyField[] fields) => new(this, root, fields);

    // btree.c's index cursor visits interior keys as well as leaves. Keep only
    // the ancestor path; the payload borrow expires at the next cursor call.
    internal sealed class IndexReadCursor(BtreeDatabase tree, uint root, KeyField[] fields)
    {
        private readonly List<(uint Page, int Child)> _parents = [];
        private PageReference _reference;
        private uint _page;
        private int _slot, _count, _pointers, _content, _usable, _maximumLocal;
        private bool _leaf;
        private ulong _maximumPayload;
        private ulong _image;
        internal bool IsCurrent=>_image==tree.Pager.ImageVersion;
        private TextEncoding _encoding;

        private void Load(uint page, int slot)
        {
            if (_parents.Count >= 64) throw Corrupt("Excessively deep index B-tree.");
            foreach(var parent in _parents) if(parent.Page==page) throw Corrupt("Cyclic index B-tree.");
            tree.CheckPage(page);
            _reference = tree.ReadCursorPage(page, _usable);
            // A page-layout proof bounds cells, but does not prove the serial
            // types inside their records. Cache that separate proof before
            // using the validated comparator. It expires with content changes.
            ValidateIndexRecords(_reference, page, _usable, _maximumPayload);
            ReadOnlySpan<byte> bytes = _reference.Span;
            int h = page == 1 ? 100 : 0;
            if (bytes[h] is not (2 or 10)) throw Corrupt("Expected an index B-tree.");
            _page = page; _slot = slot; _leaf = bytes[h] == 10;
            _count = U16(bytes, h + 3); _pointers = h + (_leaf ? 8 : 12);
            if (_count == 0 && page != root) throw Corrupt("Empty non-root B-tree page.");
            _content = U16(bytes, h + 5); if (_content == 0) _content = 65536;
        }

        private ReadOnlySpan<byte> Bytes()
        {
            if (!_reference.TryGetSpan(out ReadOnlySpan<byte> bytes))
            { Load(_page, _slot); bytes = _reference.Span; }
            return bytes;
        }

        internal bool Seek(ReadOnlySpan<SqlValue> prefix, bool afterPrefix=false)
        {
            WorkDiagnostics.Count(WorkCounter.CursorSeeks);
            tree.Pager.BeginRead(); _image=tree.Pager.ImageVersion; _parents.Clear(); _usable = tree.UsableSize; _encoding = tree.Encoding;
            _maximumLocal = (_usable - 12) * 64 / 255 - 23;
            _maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)tree.Pager.PageCount * (uint)_usable);
            Load(root, 0);
            while (true)
            {
                int low = 0, high = _count;
                while (low < high)
                {
                    int middle = (low + high) / 2;
                    _slot = middle;
                    int compared = BtreeRecordComparer.CompareValidatedValues(CurrentRecord(), prefix, fields, _encoding, prefixOnly: true);
                    if (compared < 0 || afterPrefix && compared==0) low = middle + 1; else high = middle;
                }
                _slot = low;
                if (_leaf) return low < _count || Ascend();
                DescendChild(low);
            }
        }

        // btree.c/sqlite3BtreeMovetoUnpacked followed by OP_SeekLE/SeekLT.
        // Use the upper/lower bound of the entire equal prefix, including
        // interior keys. No scan from the beginning of the equal-key group.
        internal bool SeekReverse(ReadOnlySpan<SqlValue> prefix,bool beforePrefix=false)
        {
            WorkDiagnostics.Count(WorkCounter.CursorSeeks);
            tree.Pager.BeginRead();_image=tree.Pager.ImageVersion;_parents.Clear();_usable=tree.UsableSize;_encoding=tree.Encoding;
            _maximumLocal=(_usable-12)*64/255-23;
            _maximumPayload=Math.Min((ulong)DatabaseConstants.MaximumAllocationSize,(ulong)tree.Pager.PageCount*(uint)_usable);
            Load(root,0);
            while(true)
            {
                int low=0,high=_count;
                while(low<high)
                {
                    int middle=(low+high)/2;_slot=middle;
                    int compared=BtreeRecordComparer.CompareValidatedValues(CurrentRecord(),prefix,fields,_encoding,prefixOnly:true);
                    if(compared<0 || !beforePrefix && compared==0)low=middle+1;else high=middle;
                }
                _slot=low-1;
                if(_leaf)return _slot>=0 || AscendReverse();
                DescendChild(low);
            }
        }

        private void DescendChild(int child)
        {
            ReadOnlySpan<byte> bytes = Bytes();
            uint page = child < _count ? U32(bytes, U16(bytes, _pointers + child * 2)) : U32(bytes, (_page == 1 ? 100 : 0) + 8);
            _parents.Add((_page, child)); Load(page, 0);
        }

        private bool Ascend()
        {
            while (_parents.Count != 0)
            {
                var parent = _parents[^1]; _parents.RemoveAt(_parents.Count - 1);
                Load(parent.Page, parent.Child);
                if (_slot < _count) return true;
            }
            return false;
        }

        private bool AscendReverse()
        {
            while(_parents.Count!=0)
            {
                var parent=_parents[^1];_parents.RemoveAt(_parents.Count-1);
                Load(parent.Page,parent.Child-1);if(_slot>=0)return true;
            }
            return false;
        }

        internal bool Next()
        {
            if (_leaf) return ++_slot < _count || Ascend();
            DescendChild(_slot + 1);
            while (!_leaf) DescendChild(0);
            return _count != 0 || Ascend();
        }

        internal bool Previous()
        {
            if(_leaf)return --_slot>=0 || AscendReverse();
            DescendChild(_slot);
            while(!_leaf)DescendChild(_count);
            _slot=_count-1;return _slot>=0 || AscendReverse();
        }

        internal long EstimateRows()
        {
            long estimate=_count;
            foreach(var parent in _parents)
            {
                var page=tree.ReadCursorPage(parent.Page,_usable);int count=U16(page.Span,(parent.Page==1?100:0)+3)+1;
                if(estimate>long.MaxValue/count)return long.MaxValue;estimate*=count;
            }
            return estimate;
        }

        internal int ComparePrefix(ReadOnlySpan<SqlValue> prefix) =>
            BtreeRecordComparer.CompareValidatedValues(CurrentRecord(), prefix, fields, _encoding, prefixOnly: true);

        internal ReadOnlySpan<byte> CurrentRecord()
        {
            ReadOnlySpan<byte> bytes = Bytes();
            int offset = U16(bytes, _pointers + _slot * 2);
            if (TryLocalIndexRecord(bytes, offset, _leaf, _content, _usable, _maximumLocal, _maximumPayload, out int at, out int length))
                return bytes.Slice(at, length);
            Cell cell = ParseIndexCell(bytes, offset, _leaf, _content, _usable, _maximumPayload, out at);
            ReadOnlySpan<byte> record = tree.ReadLocatedPayload(cell, bytes.Slice(at, cell.Local), _usable, _page);
            BtreeRecordComparer.ValidateRecord(record);
            return record;
        }
        internal ReadOnlySpan<byte> CurrentTransferRecord(ref byte[]? scratch)
        {
            ReadOnlySpan<byte> bytes=Bytes();int offset=U16(bytes,_pointers+_slot*2);
            if(TryLocalIndexRecord(bytes,offset,_leaf,_content,_usable,_maximumLocal,_maximumPayload,out int at,out int length))
                return bytes.Slice(at,length);
            Cell cell=ParseIndexCell(bytes,offset,_leaf,_content,_usable,_maximumPayload,out at);
            return tree.ReadTransferPayload(cell,bytes.Slice(at,cell.Local),_usable,_page,ref scratch);
        }
    }
}
