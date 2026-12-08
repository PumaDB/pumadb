using PumaDB.Core;
using System.Runtime.CompilerServices;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    internal TableReadCursor CreateReadCursor(uint root) => new(this, root);

    // Native BtCursor retains a page and cell position, not an owned array of
    // every decoded cell. Revalidate an unpinned managed reference on reuse so
    // other statements can evict/recycle pages even with a one-page cache.
    internal sealed class TableReadCursor(BtreeDatabase tree, uint root)
    {
        private readonly List<(uint Page, int Child)> _parents = [];
        private uint _page;
        private PageReference _reference;
        private int _position, _count, _content, _pointers, _usable;
        private ulong _image, _maximumPayload;
        internal bool IsCurrent { get { tree.Pager.BeginRead(); return _page != 0 && _image == tree.Pager.ImageVersion; } }

        private PageReference Read(uint page)
        {
            if (_parents.Count >= 64) throw Corrupt("Cyclic or excessively deep B-tree.");
            foreach (var parent in _parents)
                if (parent.Page == page) throw Corrupt("Cyclic or excessively deep B-tree.");
            tree.CheckPage(page);
            var reference = tree.ReadCursorPage(page, _usable);
            // moveToChild rejects an empty descendant. An empty leaf is legal
            // only at the root; otherwise a damaged child would hide rows.
            if (U16(reference.Span, (page == 1 ? 100 : 0) + 3) == 0 && page != root)
                throw Corrupt("Empty non-root B-tree page.");
            return reference;
        }

        private void Start()
        {
            tree.Pager.BeginRead(); _parents.Clear(); _usable = tree.UsableSize;
            _maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)tree.Pager.PageCount * (uint)_usable);
            _image = tree.Pager.ImageVersion;
        }

        internal bool SeekPosition(long key)
        {
            WorkDiagnostics.Count(WorkCounter.CursorSeeks);
            Start(); uint page = root;
            while (true)
            {
                PageReference reference = Read(page); ReadOnlySpan<byte> bytes = reference.Span;
                int h = page == 1 ? 100 : 0; bool leaf = IsLeaf(bytes[h]);
                int count = U16(bytes, h + 3), pointers = h + (leaf ? 8 : 12);
                int slot = tree.TableSlot(bytes, root, page, pointers, count, leaf, _usable, key, out _);
                if (leaf)
                {
                    SetLeaf(page, reference, slot);
                    return slot < count || MoveLeaf(true);
                }
                uint child = slot < count ? U32(bytes, U16(bytes, pointers + slot * 2)) : U32(bytes, h + 8);
                _parents.Add((page, slot)); page = child;
            }
        }

        internal long CurrentRowid()
        {
            if(!_reference.TryGetSpan(out ReadOnlySpan<byte> bytes))bytes=RefreshLeaf();
            return RowidAt(bytes,_position);
        }
        private long RowidAt(ReadOnlySpan<byte> bytes,int position)
        {
            int at=U16(bytes,_pointers+position*2);
            ReadCellVarint(bytes[at.._usable],out int used);at+=used;
            return unchecked((long)ReadCellVarint(bytes[at.._usable],out _));
        }
        // A bounded set of required probes can share a validated leaf. Avoid
        // scanning sparse gaps; a different leaf/image keeps the rooted seek.
        internal bool SeekForward(long key)
        {
            if(IsCurrent && _position<_count)
            {
                if(!_reference.TryGetSpan(out ReadOnlySpan<byte> bytes))bytes=RefreshLeaf();
                if(RowidAt(bytes,_position)<=key && RowidAt(bytes,_count-1)>=key)
                {
                    int low=_position,high=_count;
                    while(low<high){int middle=(low+high)/2;if(RowidAt(bytes,middle)<key)low=middle+1;else high=middle;}
                    _position=low;WorkDiagnostics.Count(WorkCounter.SetLeafReuses);return true;
                }
            }
            return SeekPosition(key);
        }

        internal long EstimateRows()
        {
            long estimate=_count;
            foreach(var parent in _parents)
            {
                var reference=tree.ReadCursorPage(parent.Page,_usable);int count=U16(reference.Span,(parent.Page==1?100:0)+3)+1;
                if(estimate>long.MaxValue/count)return long.MaxValue;estimate*=count;
            }
            return estimate;
        }

        internal bool LastPosition() { Start(); Descend(root, false); return _count != 0; }
        internal bool NextPosition() => ++_position < _count || MoveLeaf(true);
        internal bool NextAfter(long bookmark)=>_image==tree.Pager.ImageVersion?NextPosition():
            bookmark!=long.MaxValue && (ContinueUnchangedLeaf(bookmark,1) || SeekPosition(bookmark+1));
        internal bool PreviousBefore(long bookmark)=>_image==tree.Pager.ImageVersion?PreviousPosition():
            bookmark!=long.MinValue && (ContinueUnchangedLeaf(bookmark,-1) || (SeekPosition(bookmark)?PreviousPosition():LastPosition()));
        internal bool PreviousPosition() => --_position >= 0 || MoveLeaf(false);

        private bool ContinueUnchangedLeaf(long bookmark,int direction)
        {
            // A write to another B-tree changes the pager image but need not
            // move this cursor. Its unpinned page/version proves a local step
            // only; a boundary still seeks again to rebuild the parent path.
            int next=_position+direction;
            if((uint)next>=(uint)_count || !_reference.TryGetSpan(out var bytes) || RowidAt(bytes,_position)!=bookmark)return false;
            _position=next;WorkDiagnostics.Count(WorkCounter.SetLeafReuses);return true;
        }

        internal ReadOnlySpan<byte> CurrentRecord(out long rowid) => ReadCurrent(out rowid, out _);
        // OP_Column can answer TYPEOF/LENGTH from the local serial header.
        // Return only bytes resident in the leaf; callers must fall back to
        // CurrentRecord when an actual field crosses into overflow pages.
        internal ReadOnlySpan<byte> CurrentRecordPrefix(out long rowid,out int payloadLength)
        {
            if(!_reference.TryGetSpan(out ReadOnlySpan<byte> bytes))bytes=RefreshLeaf();
            int start=U16(bytes,_pointers+_position*2),at=start;
            payloadLength=(int)ReadCellVarint(bytes[at.._usable],out int count);at+=count;
            rowid=unchecked((long)ReadCellVarint(bytes[at.._usable],out count));at+=count;
            if(payloadLength<=_usable-35)return bytes.Slice(at,payloadLength);
            Cell cell=ParseTableCell(bytes,start,true,_content,_usable,_maximumPayload,out int offset);
            return bytes.Slice(offset,cell.Local);
        }
        internal ReadOnlySpan<byte> CurrentTransferCell(ref byte[]? scratch,out long rowid, out int recordOffset, out int recordLength)
        {
            if (!_reference.TryGetSpan(out ReadOnlySpan<byte> bytes)) bytes = RefreshLeaf();
            int start = U16(bytes, _pointers + _position * 2), at = start;
            recordLength = (int)ReadCellVarint(bytes[at.._usable], out int used); at += used;
            rowid = unchecked((long)ReadCellVarint(bytes[at.._usable], out used)); at += used;
            // Only local cells have reusable physical bytes. Overflow page
            // numbers belong to the source tree and must never be transferred.
            if (recordLength > _usable - 35)
            {
                recordOffset = 0;
                Cell cell = ParseTableCell(bytes,start,true,_content,_usable,_maximumPayload,out int offset);
                return tree.ReadTransferPayload(cell,bytes.Slice(offset,cell.Local),_usable,_page,ref scratch);
            }
            recordOffset = at - start;
            return bytes.Slice(start, Math.Max(4, recordOffset + recordLength));
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal BtreeRow CurrentOwned()
        {
            ReadOnlySpan<byte> record = ReadCurrent(out long rowid, out byte[]? overflow);
            return new(rowid, overflow ?? record.ToArray());
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private ReadOnlySpan<byte> ReadCurrent(out long rowid, out byte[]? overflow)
        {
            overflow = null;
            if (!_reference.TryGetSpan(out ReadOnlySpan<byte> bytes))
                bytes = RefreshLeaf();
            int start = U16(bytes, _pointers + _position * 2), at = start;
            int payload;
            if (bytes[at] < 128) payload = bytes[at++];
            else { payload = (int)ReadCellVarint(bytes[at.._usable], out int used); at += used; }
            if (bytes[at] < 128) rowid = bytes[at++];
            else { rowid = unchecked((long)ReadCellVarint(bytes[at.._usable], out int used)); at += used; }
            // Layout validation already proved the cell's complete bounds. The
            // ordinary local record needs no overflow metadata or Cell value.
            if (payload <= _usable - 35) return bytes.Slice(at, payload);
            return overflow = ReadOverflow(bytes, start);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private ReadOnlySpan<byte> RefreshLeaf()
        { SetLeaf(_page, Read(_page), _position); return _reference.Span; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private byte[] ReadOverflow(ReadOnlySpan<byte> bytes, int start)
        {
            Cell cell = ParseTableCell(bytes, start, true, _content, _usable, _maximumPayload, out int offset);
            ReadOnlySpan<byte> local = bytes.Slice(offset, cell.Local);
            return cell.Overflow == 0 ? local.ToArray() : tree.ReadLocatedPayload(cell, local, _usable, _page);
        }

        private void SetLeaf(uint page, PageReference reference, int position)
        {
            ReadOnlySpan<byte> bytes = reference.Span; int h = page == 1 ? 100 : 0;
            if (bytes[h] != 13) throw Corrupt("Expected a rowid table leaf.");
            _page = page; _reference = reference; _position = position;
            _count = U16(bytes, h + 3); _pointers = h + 8;
            _content = U16(bytes, h + 5); if (_content == 0) _content = 65536;
        }

        private void Descend(uint page, bool first)
        {
            while (true)
            {
                PageReference reference = Read(page); ReadOnlySpan<byte> bytes = reference.Span;
                int h = page == 1 ? 100 : 0, count = U16(bytes, h + 3);
                if (IsLeaf(bytes[h])) { SetLeaf(page, reference, first ? 0 : count - 1); return; }
                int slot = first ? 0 : count;
                uint child = slot < count ? U32(bytes, U16(bytes, h + 12 + slot * 2)) : U32(bytes, h + 8);
                _parents.Add((page, slot)); page = child;
            }
        }

        private bool MoveLeaf(bool forward)
        {
            while (_parents.Count != 0)
            {
                var parent = _parents[^1]; _parents.RemoveAt(_parents.Count - 1);
                PageReference reference = Read(parent.Page); ReadOnlySpan<byte> bytes = reference.Span;
                int h = parent.Page == 1 ? 100 : 0;
                if (IsLeaf(bytes[h])) throw Corrupt("Expected a rowid table interior page.");
                int count = U16(bytes, h + 3), child = parent.Child + (forward ? 1 : -1);
                if (child < 0 || child > count) continue;
                uint next = child < count ? U32(bytes, U16(bytes, h + 12 + child * 2)) : U32(bytes, h + 8);
                _parents.Add((parent.Page, child)); Descend(next, forward);
                if (_count != 0) return true;
            }
            return false;
        }

        private static bool IsLeaf(byte type) => type switch { 13 => true, 5 => false, _ => throw Corrupt("Expected a rowid table B-tree.") };
    }
}
