using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    internal TablePayload OpenTablePayload(uint root, long rowid) => new(this, root, rowid);

    // btree.c accessPayload / sqlite3BtreePutData: retain a row bookmark and an
    // overflow-page map, and touch only pages intersecting the requested range.
    // Any other pager mutation invalidates the physical location and map.
    internal sealed class TablePayload
    {
        private readonly BtreeDatabase _tree;
        private readonly uint _root;
        private readonly long _rowid;
        private ulong _image;
        private uint _page;
        private Cell _cell;
        private int _offset, _usable;
        private uint[] _overflow = [];
        internal int Length => _cell.PayloadLength;

        internal TablePayload(BtreeDatabase tree, uint root, long rowid)
        {
            _tree = tree; _root = root; _rowid = rowid;
            Locate();
        }

        private void Locate()
        {
            _tree.Pager.BeginRead();
            _usable = _tree.UsableSize;
            uint page = _root;
            Span<uint> parents = stackalloc uint[64];
            int depth = 0;
            while (true)
            {
                if (depth == parents.Length || parents[..depth].Contains(page)) throw Corrupt("Cyclic or excessively deep B-tree.");
                parents[depth++] = page;
                uint pages = _tree.CheckPage(page);
                // Use the resident page's full mutation proof, including key
                // order and freeblocks. Like sqlite3BtreeTableMoveto, search
                // cell pointers and decode only the selected payload; no page
                // copy or complete Cell[] needs to survive this lookup.
                var reference = _tree.Pager.ReferencePage(page);
                if (!reference.HasBtreeLayout(pages, _usable))
                {
                    _tree.ValidateNode(page, reference.Span, _usable);
                    reference.RememberBtreeLayout(pages, _usable);
                }
                var bytes = reference.Span;
                int h = page == 1 ? 100 : 0;
                if (bytes[h] is not (5 or 13)) throw Corrupt("Expected a rowid table B-tree.");
                bool leaf = bytes[h] == 13;
                int cells = U16(bytes, h + 3), pointers = h + (leaf ? 8 : 12);
                if (cells == 0 && page != _root) throw Corrupt("Empty non-root B-tree page.");
                int slot = _tree.TableSlot(bytes, _root, page, pointers, cells, leaf, _usable, _rowid, out bool equal);
                if (!leaf) { page = slot < cells ? U32(bytes, U16(bytes, pointers + slot * 2)) : U32(bytes, h + 8); continue; }
                if (!equal)
                    throw new EngineException(ResultCode.Error, $"no such rowid: {_rowid}");
                int content = U16(bytes, h + 5); if (content == 0) content = 65536;
                ulong maximumPayload = Math.Min((ulong)DatabaseConstants.MaximumAllocationSize, (ulong)pages * (uint)_usable);
                _page = page;
                _cell = ParseTableCell(bytes, U16(bytes, pointers + slot * 2), true, content, _usable, maximumPayload, out _offset);
                break;
            }
            // Validate the complete chain before a write can change any bytes.
            // Retaining page numbers also avoids walking the prefix on each edit.
            int count = (Length - _cell.Local + _usable - 5) / (_usable - 4);
            _overflow = count == 0 ? [] : new uint[count];
            if (count != 0) LocateOverflow(parents[..depth]);
            _image = _tree.Pager.ImageVersion;
        }

        private void LocateOverflow(ReadOnlySpan<uint> parents)
        {
            var seen = new HashSet<uint>();
            foreach (uint page in parents) seen.Add(page);
            uint next = _cell.Overflow;
            for (int i = 0; i < _overflow.Length; i++)
            {
                _tree.CheckPage(next);
                if (!seen.Add(next)) throw Corrupt("Cyclic or multiply referenced overflow page.");
                _overflow[i] = next;
                next = U32(_tree.Pager.BorrowPage(next), 0);
            }
            if (next != 0) throw Corrupt("Overflow chain is longer than its payload.");
        }

        private void Refresh()
        {
            _tree.Pager.BeginRead();
            if (_image == _tree.Pager.ImageVersion) return;
            int length = Length;
            Locate();
            if (Length != length) throw new EngineException(ResultCode.Abort, "BLOB record size changed.");
        }

        internal void Read(int offset, Span<byte> destination)
        {
            Refresh(); CheckRange(offset, destination.Length);
            while (!destination.IsEmpty)
            {
                (uint page, int at, int available) = Segment(offset);
                int take = Math.Min(available, destination.Length);
                _tree.Pager.BorrowPage(page).Slice(at, take).CopyTo(destination);
                offset += take; destination = destination[take..];
            }
        }

        internal void Write(int offset, ReadOnlySpan<byte> source)
        {
            Refresh(); CheckRange(offset, source.Length);
            _tree.BeginMutation();
            while (!source.IsEmpty)
            {
                (uint page, int at, int available) = Segment(offset);
                int take = Math.Min(available, source.Length);
                _tree.Pager.PatchPage(page, at, source[..take]);
                offset += take; source = source[take..];
            }
            _image = _tree.Pager.ImageVersion;
        }

        private (uint Page, int Offset, int Available) Segment(int offset)
        {
            if (offset < _cell.Local) return (_page, _offset + offset, _cell.Local - offset);
            int overflowOffset = offset - _cell.Local, size = _usable - 4;
            return (_overflow[overflowOffset / size], 4 + overflowOffset % size, size - overflowOffset % size);
        }

        private void CheckRange(int offset, int count)
        {
            if (offset < 0 || count < 0 || offset > Length - count) throw Corrupt("Payload range exceeds the record size.");
        }
    }
}
