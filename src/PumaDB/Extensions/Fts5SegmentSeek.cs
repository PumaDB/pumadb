using System.Buffers.Binary;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    internal sealed partial class SegmentCursor
    {
        private readonly bool _descending;
        private bool _hasDoclistIndex;
        private int _termOnPage,_rowHeader,_reverseAt;
        private List<int>? _reverseOffsets;
        private int[]? _sharedReverseOffsets;
        private List<ReadOnlyMemory<byte>>? _doclistRoot;

        private void LoadDoclistRoot()
        {
            if(_doclistRoot is not null)return;
            _doclistRoot=[];
            for(int height=0;;height++)
            {
                if(height>=32)throw FtsVarint.Corrupt();
                var node=ReadDoclistNode(height,TermPage,root:true);_doclistRoot.Add(node);
                if((node.Span[0]&1)==0)break;
            }
        }

        // fts5DlidxIterInit/NextFrom: a doclist index is a small B-tree of
        // first-rowid/page pairs. Keep the first node at each height and descend
        // only the selected branch. Zero deltas represent rowid-less pages.
        private int IndexedPage(long? rowid)
        {
            if(!_hasDoclistIndex)return TermPage;
            PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsDoclistIndexProbes);
            LoadDoclistRoot();
            int page=TermPage;
            for(int height=_doclistRoot!.Count-1;height>=0;height--)
            {
                var bytes=(page==TermPage?_doclistRoot[height]:ReadDoclistNode(height,page)).Span;
                if(bytes.Length<3 || bytes[0]>1)throw FtsVarint.Corrupt();
                int at=1,first=FtsVarint.Int(bytes,ref at,true),candidate=first;
                long id=unchecked((long)FtsVarint.Read(bytes,ref at,true));
                if(first<TermPage || first>Segment.Last)throw FtsVarint.Corrupt();
                if(rowid is long bound && id>bound)return TermPage;
                while(at<bytes.Length)
                {
                    ulong delta=FtsVarint.Read(bytes,ref at,true);
                    if(++candidate>Segment.Last)throw FtsVarint.Corrupt();
                    if(delta==0)continue;
                    long next=unchecked(id+(long)delta);if(next<=id)throw FtsVarint.Corrupt();
                    if(rowid is long maximum && next>maximum)break;
                    id=next;first=candidate;
                }
                page=first;
            }
            return page;
        }
        private ReadOnlyMemory<byte> ReadDoclistNode(int height,int page,bool root=false)
        {
            var bytes=_source.Read(((long)Segment.Id<<37)+(1L<<36)+((long)height<<31)+page);
            // Unlike leaf pages, doclist nodes have no 16-bit offsets. Native
            // appends rowless-page markers until the next rowid, so an oversized
            // position list can make this node larger than pgsz (or 64 KiB).
            // Initial forward iteration needs the parent-chain flag only.
            // Native validates/uses page-rowid pairs when seeking; damage in
            // an unused pair must not reject the resident first posting.
            if(bytes.Length==0 || !root && (bytes.Length<3 || bytes.Span[0]>1))throw FtsVarint.Corrupt();return bytes;
        }
        internal void Seek(long rowid)
        {
            if(Eof || (_descending?Rowid<=rowid:Rowid>=rowid))return;
            // fts5SegIterNextFrom tries the resident leaf before using the
            // doclist index. Phrase alignment commonly needs the very next
            // posting: rewalking the sparse index for every row is quadratic
            // in the number of doclist pages. Consume at most one local row;
            // overflow positions and term/page boundaries keep indexed seek.
            if(!_descending && _remaining<=Boundary-_at && _at+_remaining<Boundary)
            {
                Next();
                if(Eof || Rowid>=rowid)
                {PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsSameLeafAdvances);return;}
            }
            int page=IndexedPage(rowid);
            if(_descending)
            {
                if(_hasDoclistIndex && page<Page){LoadPage(page);StartReversePage(true);}
            }
            else if(page>Page)
            {
                // Secure erasure leaves sparse rowid bounds and empty leaves
                // in place. fts5SegIterGotoPage skips those leaves until the
                // next literal rowid, rather than treating the bound as exact.
                do{LoadPage(page++);}while(!Eof && _firstRow==0);
                if(Eof)return;_at=_firstRow;ReadRow(true);
            }
            while(!Eof && (_descending?Rowid>rowid:Rowid<rowid))Next();
        }
        // fts5SegIterReverse and ReverseInitPage: locate the final leaf, then
        // retain position-header offsets for this leaf only. No full posting
        // map or positions are needed before returning a descending LIMIT row.
        private void Reverse()
        {
            int page=IndexedPage(null);
            if(page>TermPage)LoadPage(page);
            else if(Boundary==_footer)
            {
                int last=Page;var leaf=_leaf;
                for(int next=Page+1;next<=Segment.Last;next++)
                {
                    LoadPage(next);
                    if(_firstRow>0){last=Page;leaf=_leaf;}
                    if(_terms.Count>0)break;
                }
                SetPage(last,leaf);
            }
            StartReversePage(true);
        }
        private void StartReversePage(bool cache=false)
        {
            _sharedReverseOffsets=null;
            if(Page==TermPage){_termIndex=_termOnPage;_at=TermOffset;}
            else{_termIndex=-1;_at=_firstRow;}
            if(_at<4 || Page!=TermPage && _at>=Boundary)throw FtsVarint.Corrupt();
            if(_at>=Boundary){Eof=true;return;}
            long key=((long)Segment.Id<<37)+Page;int start=_at,end=Boundary;
            if(cache && _source.Reverse(key,start,end) is {} saved)
            {
                _sharedReverseOffsets=saved.Offsets;_reverseAt=saved.Offsets.Length-1;
                Rowid=saved.LastRowid;_at=saved.Offsets[_reverseAt];LoadPositions();return;
            }
            _reverseOffsets??=[];_reverseOffsets.Clear();
            ReadRow(true);
            while(true)
            {
                _reverseOffsets.Add(_rowHeader);
                int left=Boundary-_at;
                if(_remaining>=left)break;
                _at+=_remaining;_remaining=0;
                if(_at==Boundary)break;
                ReadRow(false);
            }
            _reverseAt=_reverseOffsets.Count-1;
            if(cache)_sharedReverseOffsets=_source.RememberReverse(key,start,end,Rowid,_reverseOffsets)?.Offsets;
        }
        private void Previous()
        {
            if(_reverseAt>0)
            {
                --_reverseAt;_at=_sharedReverseOffsets is null?_reverseOffsets![_reverseAt]:_sharedReverseOffsets[_reverseAt];LoadPositions();
                int next=_at+_remaining;ulong delta=FtsVarint.Read(_leaf.Span[..Boundary],ref next,true);
                long previous=unchecked(Rowid-(long)delta);if(previous>=Rowid)throw FtsVarint.Corrupt();Rowid=previous;return;
            }
            while(Page>TermPage)
            {
                LoadPage(Page-1);
                if(Page==TermPage || _firstRow>0){StartReversePage();return;}
            }
            Eof=true;
        }
        private void CopyPositionBytes(Span<byte> output)
        {
            int written=0,page=Page,at=_at,end=_footer;var leaf=_leaf;
            while(written<output.Length)
            {
                int count=Math.Min(output.Length-written,end-at);
                if(count>0){leaf.Span.Slice(at,count).CopyTo(output[written..]);written+=count;at+=count;}
                if(written==output.Length)return;
                // fts5ChunkIterate follows the declared position length even
                // beyond the segment's last rowid page. Validate the actual
                // continuation blob, including empty continuation pages.
                if(page==int.MaxValue)throw FtsVarint.Corrupt();
                page++;
                leaf=_source.Read(((long)Segment.Id<<37)+page);
                if(leaf.Length<4 || leaf.Length>65536)throw _source.MissingBlob(((long)Segment.Id<<37)+page);
                int footer=BinaryPrimitives.ReadUInt16BigEndian(leaf.Span[2..]);
                if(footer<4 || footer>leaf.Length)throw _source.MissingBlob(((long)Segment.Id<<37)+page);
                end=footer;
                at=4;
            }
        }
    }
}
