using System.Buffers.Binary;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    internal const string DeferredPositionDiagnostic = "PumaDB.Fts5.DeferredPositionDiagnostic";
    // fts5SegIterSeekInit/LoadTerm/LoadRowid/Next. Own just the current leaf;
    // position bytes are copied only when one document crosses leaf pages.
    internal sealed partial class SegmentCursor
    {
        private readonly ReadSource _source;
        private readonly FtsConfig _config;
        internal readonly Segment Segment;
        internal readonly int Age;
        private readonly byte[]? _target;
        private ReadOnlyMemory<byte> _leaf;
        private readonly List<int> _terms=[];
        private byte[] _term=new byte[64];
        private int _termLength,_termIndex,_at,_footer,_firstRow,_remaining;
        private byte[]? _overflow;
        private bool _copied;
        internal int Page{get;private set;}
        internal int TermPage{get;private set;}
        internal int TermOffset{get;private set;}
        internal bool Eof{get;private set;}
        internal long Rowid{get;private set;}
        internal int PositionBytes{get;private set;}
        internal string Detail=>_config.Detail;
        internal int Columns=>_config.Columns.Length;
        internal bool Delete{get;private set;}
        internal bool Live=>_config.Detail=="none"?PositionBytes!=0:PositionBytes>0;
        internal ReadOnlySpan<byte> Term=>_term.AsSpan(0,_termLength);
        private int Boundary=>_termIndex+1<_terms.Count?_terms[_termIndex+1]:_footer;

        internal SegmentCursor(ReadSource source,FtsConfig config,Segment segment,int age,byte[]? target,bool descending=false,bool useDoclistIndex=true,bool scanTerms=false)
        {
            _source=source;_config=config;Segment=segment;Age=age;_target=target;_descending=descending;
            if(segment.First==0){Eof=true;return;}
            int page=segment.First;bool indexed=false;
            if(target is not null)
            {
                long value=source.Split(segment.Id,target),found=value>>1;if(found<1 || found>segment.Last)throw FtsVarint.Corrupt();page=Math.Max(page,(int)found);
                indexed=useDoclistIndex && found>=segment.First && (value&1)!=0;
            }
            LoadPage(page);
            while(!Eof)
            {
                for(int t=0;t<_terms.Count;t++)
                {
                    LoadTerm(t,false);
                    int compared=target is null?0:Term.SequenceCompareTo(target);
                    if(compared==0 || scanTerms && compared>0)
                    {
                        _termOnPage=t;_hasDoclistIndex=indexed && Page==page && (t==_terms.Count-1 || _terms[t+1]>=_footer);
                        ReadRow(true);
                        // fts5SegIterLoadDlidx validates the root chain before
                        // exposing the first row, even if no seek is needed.
                        if(_hasDoclistIndex)LoadDoclistRoot();
                        if(descending)Reverse();return;
                    }
                    if(compared>0){Eof=true;return;}
                }
                // fts5LeafSeek ends an exact lookup on its selected leaf.
                // The split directory already identifies the only leaf that
                // can contain this term; walking a different term's overflow
                // doclist cannot find it. Prefix directory scans still advance.
                if(target is not null && !scanTerms){Eof=true;return;}
                LoadPage(Page+1);
            }
        }
        // fts5SegIterNext with bNewTerm: a prefix directory walk need not
        // decode every row/position in the preceding term's doclist.
        internal void SkipTerm(bool indexed=false)
        {
            while(!Eof)
            {
                if(_termIndex+1<_terms.Count){LoadTerm(_termIndex+1,false);return;}
                if(indexed)
                {
                    // fts5SegIterNextInit jumps to the next term-bearing
                    // leaf. Scanning the intervening doclist defeats sparse
                    // rowid seeks before a token-data phrase even starts.
                    long? next=_source.NextSplit(Segment.Id,Term);
                    if(next is null){Eof=true;return;}
                    long page=next.Value>>1;
                    if(page<=Page || page>Segment.Last)throw FtsVarint.Corrupt();
                    LoadPage((int)page);
                    if(_terms.Count==0)throw FtsVarint.Corrupt();
                    if(_terms[0]==_footer)
                    {
                        // fts5SegIterNextInit rejects a first-term offset
                        // beyond szLeaf with a bare CORRUPT_VTAB. SetPage
                        // clamps unused offsets, so inspect this rare bound
                        // before LoadTerm supplies its page diagnostic.
                        int footer=_footer;
                        if(FtsVarint.Int(_leaf.Span,ref footer,true)>_footer)throw FtsVarint.Corrupt();
                    }
                    LoadTerm(0,false);return;
                }
                LoadPage(Page+1);
            }
        }
        private void LoadPage(int page)
        {
            Page=page;_at=4;_termIndex=-1;_terms.Clear();
            if(page>Segment.Last){Eof=true;_leaf=default;return;}
            SetPage(page,_source.Read(((long)Segment.Id<<37)+page));
        }
        private void SetPage(int page,ReadOnlyMemory<byte> leaf)
        {
            Page=page;_at=4;_termIndex=-1;_terms.Clear();_leaf=leaf;var bytes=_leaf.Span;
            if(bytes.Length<4 || bytes.Length>65536)throw _source.MissingBlob(((long)Segment.Id<<37)+page);
            _firstRow=BinaryPrimitives.ReadUInt16BigEndian(bytes);_footer=BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
            if(_footer<4 || _footer>bytes.Length)throw _source.MissingBlob(((long)Segment.Id<<37)+page);
            if(_firstRow!=0 && (_firstRow<4 || _firstRow>=_footer))throw _source.BadIndex();
            int at=_footer,offset=0;
            while(at<bytes.Length)
            {
                int delta=FtsVarint.Int(bytes,ref at,true);
                if(delta==0)throw FtsVarint.Corrupt();
                long decoded=(long)offset+delta;if(decoded<4)throw FtsVarint.Corrupt();
                // Native readers use an out-of-leaf next-term offset as the
                // current doclist's end. Do not reject unused later footer
                // damage while seeking a row on another leaf. Loading that
                // term or rewriting this leaf still requires a valid offset.
                offset=(int)Math.Min(decoded,_footer);_terms.Add(offset);if(decoded>=_footer)break;
            }
        }
        private void LoadTerm(int index,bool row)
        {
            _termIndex=index;_at=_terms[index];int end=Boundary;var bytes=_leaf.Span[..end];
            if(_at>=end)throw _source.BadPage(Page,Segment.Id);
            int prefix=index==0?0:FtsVarint.Int(bytes,ref _at,true),suffix=FtsVarint.Int(bytes,ref _at,true);
            if(prefix>_termLength || suffix==0 || suffix>end-_at || _termLength>0 && bytes.Slice(_at,suffix).SequenceCompareTo(Term[prefix..])<=0)throw _source.BadPage(Page,Segment.Id);
            _termLength=prefix+suffix;if(_termLength>_term.Length)Array.Resize(ref _term,Math.Max(_term.Length*2,_termLength));bytes.Slice(_at,suffix).CopyTo(_term.AsSpan(prefix));_at+=suffix;
            // Even a term-only directory walk must have room for the first
            // rowid. fts5SegIterLoadRowid rejects a segment ending here; it
            // must not quietly lose the final term after a truncated bound.
            if(_at==_footer && Page==Segment.Last)throw _source.BadPage(Page,Segment.Id);
            if(_termLength<2 || _term[0]<'0' || _term[0]>'0'+_config.Prefix.Length)throw FtsVarint.Corrupt();
            TermPage=Page;TermOffset=_at;
            if(row){if(_target is not null){Eof=true;return;}ReadRow(true);}
        }
        private void ReadRow(bool first)
        {
            while(_at==_footer){LoadPage(Page+1);if(Eof)throw FtsVarint.Corrupt();}
            int end=Boundary;if(_at>=end)throw FtsVarint.Corrupt();var bytes=_leaf.Span[..end];
            bool literal=first || _at==_firstRow;ulong delta=FtsVarint.Read(bytes,ref _at,true);long id=literal?unchecked((long)delta):unchecked(Rowid+(long)delta);
            if(!first && id<=Rowid)throw FtsVarint.Corrupt();Rowid=id;
            LoadPositions();
        }
        private void LoadPositions()
        {
            _rowHeader=_at;_copied=false;var bytes=_leaf.Span[..Boundary];int end=bytes.Length;
            if(_config.Detail=="none")
            {
                Delete=false;PositionBytes=1;
                if(_at<end && bytes[_at]==0){_at++;Delete=true;PositionBytes=0;if(_at<end && bytes[_at]==0){_at++;PositionBytes=1;}}
                _remaining=0;
            }
            else
            {
                ulong size=FtsVarint.Read(bytes,ref _at,true);if((size>>1)>int.MaxValue)throw FtsVarint.Corrupt();
                PositionBytes=(int)(size>>1);Delete=(size&1)!=0;_remaining=PositionBytes;
            }
        }
        private void ConsumePositions(Span<byte> output)
        {
            int written=0;
            while(_remaining>0)
            {
                if(_at==_footer){LoadPage(Page+1);if(Eof)throw FtsVarint.Corrupt();}
                int length=Math.Min(_remaining,_footer-_at);if(length<=0)throw FtsVarint.Corrupt();
                if(!output.IsEmpty)_leaf.Span.Slice(_at,length).CopyTo(output[written..]);
                written+=length;_at+=length;_remaining-=length;
            }
        }
        internal ReadOnlySpan<byte> Positions()
        {
            if(_config.Detail=="none")return [];
            if(_copied)return _overflow.AsSpan(0,PositionBytes);
            if(PositionBytes<=_footer-_at)return _leaf.Span.Slice(_at,PositionBytes);
            if(_overflow is null || _overflow.Length<PositionBytes)_overflow=new byte[PositionBytes];
            // Reading positions must not advance the row iterator. Native
            // fts5ChunkIterate borrows continuation pages independently, then
            // Next follows each page's first-row/first-term markers.
            try { CopyPositionBytes(_overflow.AsSpan(0,PositionBytes)); }
            catch (PumaDB.Core.EngineException error)
            {
                // Native obtains these position bytes during Filter. Our
                // cache admission may defer the same read until Next; keep
                // its original blob diagnostic across that lazy boundary.
                // Metadata is allocated only on this damaged-input path.
                error.Data[DeferredPositionDiagnostic] = true;
                throw;
            }
            _copied=true;return _overflow.AsSpan(0,PositionBytes);
        }
        internal void Next()
        {
            if(_descending){Previous();return;}
            // fts5SegIterNext has an in-leaf path for short rowid deltas and
            // position headers. Keep it independent of page/term transitions,
            // literal rowids, reduced detail and multi-byte varint decoding.
            int boundary=Boundary;
            if(_config.Detail!="none" && _remaining<=boundary-_at)
            {
                int next=_at+_remaining;var bytes=_leaf.Span;
                if(next!=_firstRow && next+1<boundary && bytes[next]<128 && bytes[next+1]<128)
                {
                    long rowid=unchecked(Rowid+bytes[next]);if(rowid<=Rowid)throw FtsVarint.Corrupt();
                    int size=bytes[next+1];_at=next+2;_rowHeader=next+1;
                    Rowid=rowid;PositionBytes=_remaining=size>>1;Delete=(size&1)!=0;_copied=false;
                    PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsShortLeafAdvances);
                    return;
                }
            }
            NextPageOrLongRow();
        }
        private void NextPageOrLongRow()
        {
            int originalPage=Page;ConsumePositions([]);
            if(Page!=originalPage)_at=Math.Max(_at,_firstRow>0?_firstRow:Boundary);
            while(!Eof)
            {
                if(_at<_footer)
                {
                    if(_at<Boundary){ReadRow(false);return;}
                    if(_target is not null){Eof=true;return;}
                    if(_at!=Boundary)throw FtsVarint.Corrupt();LoadTerm(_termIndex+1,true);return;
                }
                LoadPage(Page+1);
                if(!Eof)_at=_firstRow>0?_firstRow:Boundary;
            }
        }
        internal void DecodePositions(List<FtsPosition> output)
        {
            if(_config.Detail=="none"){if(Live)output.Add(new(0,0));return;}
            var bytes=Positions();int at=0,col=0,pos=0;
            PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsPositionBytes,bytes.Length);
            // fts5PoslistNext64's one-byte position is the common posting.
            // The general decoder keeps all column/overflow validation.
            if(bytes.Length==1 && bytes[0] is >=2 and <128)
            {
                int value=bytes[0]-2;
                if(_config.Detail=="column"){if(value>=_config.Columns.Length)throw FtsVarint.Corrupt();output.Add(new(value,0));}
                else output.Add(new(0,value));
                PumaDB.Core.WorkDiagnostics.Count(PumaDB.Core.WorkCounter.FtsShortPositions);
                return;
            }
            while(at<bytes.Length)
            {
                int n=FtsVarint.Int(bytes,ref at,true);
                if(_config.Detail=="column"){if(n<2 || n-2>int.MaxValue-col)throw FtsVarint.Corrupt();col+=n-2;output.Add(new(col,0));}
                else if(n==1){int c=FtsVarint.Int(bytes,ref at,true);if(c<=col)throw FtsVarint.Corrupt();col=c;pos=0;}
                else{if(n<2 || n-2>int.MaxValue-pos)throw FtsVarint.Corrupt();pos+=n-2;output.Add(new(col,pos));}
                if(col>=_config.Columns.Length)throw FtsVarint.Corrupt();
            }
        }

        internal bool HasSelectedColumn(HashSet<int> columns)
        {
            var bytes=Positions();int at=0,column=0;
            while(at<bytes.Length)
            {
                if(bytes[at]==1)
                {
                    at++;column=FtsVarint.Int(bytes,ref at,true);
                }
                else if(columns.Contains(column))return true;
                else
                {
                    // Recognize column markers only at varint boundaries.
                    while(at<bytes.Length && (bytes[at++]&128)!=0){}
                }
            }
            return false;
        }
    }

    // Native multi-iterator ordering: term, signed rowid, newest segment.
    // Duplicate older entries are advanced together; tombstones suppress only
    // their own origin segment, while term deletion markers suppress older keys.
    internal sealed class MergeCursor
    {
        private readonly Reader _reader;
        private readonly bool _includeDeletes;
        internal readonly SegmentCursor[] Segments;
        private readonly PriorityQueue<SegmentCursor,SegmentCursor>? _heap;
        private readonly Order _order;
        private SegmentCursor? _current;
        internal SegmentCursor Current=>_current!;
        internal bool Eof=>_current is null;
        private sealed class Order(bool oneTerm,bool descending):IComparer<SegmentCursor>
        {
            public int Compare(SegmentCursor? a,SegmentCursor? b)
            {int n=oneTerm?0:a!.Term.SequenceCompareTo(b!.Term);if(n==0)n=descending?b!.Rowid.CompareTo(a!.Rowid):a!.Rowid.CompareTo(b!.Rowid);return n!=0?n:b!.Age.CompareTo(a!.Age);}
        }
        internal MergeCursor(ShadowStore sql,Func<string,string> table,FtsConfig config,Reader reader,IReadOnlyList<Segment> segments,byte[]? term,bool includeDeletes,bool descending=false,bool useDoclistIndex=true)
        {
            _reader=reader;_includeDeletes=includeDeletes;_order=new(term is not null,descending);
            Segments=new SegmentCursor[segments.Count];
            for(int i=0;i<Segments.Length;i++)Segments[i]=new SegmentCursor(reader.Source,config,segments[i],i,term,descending,useDoclistIndex);
            if(Segments.Length==1){var single=Segments[0];SkipRemoved(single);if(!single.Eof)_current=single;}
            else
            {
                _heap=new(Segments.Length,_order);foreach(var segment in Segments)Enqueue(segment);
                if(_heap.Count>0)_current=_heap.Dequeue();
            }
            SkipDeleted();
        }
        private void SkipRemoved(SegmentCursor segment){while(!segment.Eof && _reader.Removed(segment.Segment,segment.Rowid))segment.Next();}
        private void Enqueue(SegmentCursor segment)
        {
            SkipRemoved(segment);
            if(!segment.Eof)_heap!.Enqueue(segment,segment);
        }
        private void Advance()
        {
            var first=_current!;long rowid=first.Rowid;
            // Delay advancing the winner so its reusable term buffer remains
            // available while comparing older duplicates.
            if(_heap is not null)
                while(_heap.TryPeek(out var other,out _) && other.Rowid==rowid && other.Term.SequenceEqual(first.Term))
                {_heap.Dequeue();other.Next();Enqueue(other);}
            first.Next();SkipRemoved(first);
            // fts5MultiIterNext keeps its winning iterator until it crosses the
            // next input. The other inputs are unchanged: avoid heap removal,
            // reinsertion and key movement for each row in that run.
            if(first.Eof)_current=_heap is not null && _heap.Count>0?_heap.Dequeue():null;
            else if(_heap is not null && _heap.TryPeek(out var next,out _) && _order.Compare(first,next)>0)
                _current=_heap.DequeueEnqueue(first,first);
        }
        private void SkipDeleted(){while(!Eof && !_includeDeletes && !Current.Live)Advance();}
        internal void Next(){Advance();SkipDeleted();}
        internal void Seek(long rowid)
        {
            _current=null;_heap?.Clear();
            foreach(var segment in Segments)
            {
                segment.Seek(rowid);SkipRemoved(segment);
                if(_heap is not null){if(!segment.Eof)_heap.Enqueue(segment,segment);}
                else if(!segment.Eof)_current=segment;
            }
            if(_heap is not null && _heap.Count>0)_current=_heap.Dequeue();SkipDeleted();
        }
    }
}
