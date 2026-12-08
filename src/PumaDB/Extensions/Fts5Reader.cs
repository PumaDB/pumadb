using System.Buffers;
using System.Buffers.Binary;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal readonly record struct Fts5Lookup(int Index,string Term,bool Prefix)
{
    internal bool Includes(FtsKey key)=>key.Index==Index && (Prefix?key.Term.StartsWith(Term,StringComparison.Ordinal):key.Term==Term);
}

internal static partial class Fts5Index
{
    // fts5IdxSelectStmt/fts5SegIterSeekInit/fts5LeafSeek: find the split key
    // preceding a term, clamp to pgnoFirst after a partial merge, and read only
    // the requested term/range and its continuation pages. Doclists are still
    // materialized for the managed expression evaluator, not the whole index.
    internal sealed class Reader
    {
        private readonly ShadowStore _sql;
        private readonly Func<string,string> _table;
        private readonly FtsConfig _config;
        private readonly Structure _structure;
        private Segment[]? _orderedSegments;
        private Segment[] OrderedSegments => _orderedSegments ??= _structure.Segments.OrderByDescending(s=>s.Level).ToArray();
        private readonly bool _useDoclistIndex;
        internal readonly ReadSource Source;
        private readonly Dictionary<(int,int),byte[]> _tombstones=[];
        internal Reader(ShadowStore sql,Func<string,string> table,FtsConfig config,bool useDoclistIndex=true,bool cachePages=false,Structure? structure=null)
        {_sql=sql;_table=table;_config=config;_structure=structure??ReadStructure(sql,table);_useDoclistIndex=useDoclistIndex;Source=new(sql,table,cachePages);}
        internal bool Removed(Segment segment,long id)
        {
            if(segment.Tombstones==0)return false;
            CheckTombstoneBudget(segment);
            ulong rowid=unchecked((ulong)id);int selected=(int)(rowid%(uint)segment.Tombstones);
            var key=(segment.Id,selected);
            if(!_tombstones.TryGetValue(key,out var page))
            {
                // Keep a small bounded working set of native hash pages. A rare
                // term must not decode all deleted rowids in a large segment.
                page=ReadTombstonePage(_sql,_table,segment.Id,selected);
                if(_tombstones.Count>=16)_tombstones.Clear();if(page.Length<=65536)_tombstones.Add(key,page);
            }
            if(rowid==0)return page[1]!=0;
            if(page[0]==4 && rowid>uint.MaxValue)return false;
            int slots=(page.Length-8)/page[0];if(slots==0)return false;
            int slot=(int)(rowid/(uint)segment.Tombstones%(uint)slots);
            for(int n=0;n<slots;n++,slot=(slot+1)%slots){ulong found=ReadKey(page,slot);if(found==rowid)return true;if(found==0)return false;}
            return false;
        }
        internal MergeCursor Open(Fts5Lookup lookup,bool descending)=>new(_sql,_table,_config,this,OrderedSegments,[(byte)('0'+lookup.Index),..FtsIndex.Bytes(lookup.Term)],false,descending,_useDoclistIndex);
        internal List<Fts5Lookup>? Expand(Fts5Lookup lookup,int limit,bool tokenData=false)
        {
            if(!lookup.Prefix)return [lookup];
            byte[] target=[(byte)('0'+lookup.Index),..FtsIndex.Bytes(lookup.Term)];HashSet<string> terms=new(StringComparer.Ordinal);
            foreach(var segment in _structure.Segments)
            {
                var cursor=new SegmentCursor(Source,_config,segment,0,target,scanTerms:true);
                while(!cursor.Eof && cursor.Term.StartsWith(target))
                {
                    // fts5IsTokendataPrefix accepts the exact token and its
                    // NUL-delimited payloads, not a longer ordinary word.
                    if(tokenData && cursor.Term.Length>target.Length && cursor.Term[target.Length]!=0)break;
                    terms.Add(FtsIndex.Key(cursor.Term[1..]));if(terms.Count>limit)return null;
                    cursor.SkipTerm(tokenData);
                }
            }
            return terms.Order(StringComparer.Ordinal).Select(t=>new Fts5Lookup(lookup.Index,t,false)).ToList();
        }
        internal FtsIndex Read(Fts5Lookup lookup,long? rowid=null)
        {
            var result=new FtsIndex();byte[] target=[(byte)('0'+lookup.Index),..FtsIndex.Bytes(lookup.Term)];
            foreach(var segment in OrderedSegments)
            {
                if(segment.First==0)continue;
                long start=Source.Split(segment.Id,target)>>1;
                if(start<1 || start>segment.Last)throw FtsVarint.Corrupt();start=Math.Max(start,segment.First);
                byte[] term=new byte[64];int termLength=0;FtsKey key=default;var doclist=new ArrayBufferWriter<byte>();HashSet<int> literals=[];
                bool selected=false,finished=false;
                void Finish()
                {
                    if(!selected)return;
                    if(doclist.WrittenCount==0)throw FtsVarint.Corrupt();
                    if(!result.Terms.TryGetValue(key,out var docs))result.Terms[key]=docs=[];
                    var bytes=doclist.WrittenSpan;int at=0;long id=0;bool first=true;
                    while(at<bytes.Length)
                    {
                        bool literal=first || literals.Contains(at);ulong value=FtsVarint.Read(bytes,ref at,true);long next=literal?unchecked((long)value):unchecked(id+(long)value);
                        if(!first && next<=id)throw FtsVarint.Corrupt();id=next;first=false;
                        if(rowid is long maximum && id>maximum)break;
                        bool wanted=rowid is null || rowid==id;List<FtsPosition>? positions=wanted?new(1):null;
                        if(_config.Detail=="none")
                        {
                            bool deleted=false;if(at<bytes.Length && bytes[at]==0 && !literals.Contains(at)){at++;deleted=true;if(at<bytes.Length && bytes[at]==0 && !literals.Contains(at)){at++;deleted=false;}}
                            if(!deleted)positions?.Add(new(0,0));
                        }
                        else
                        {
                            ulong size=FtsVarint.Read(bytes,ref at,true)>>1;if(size>(ulong)(bytes.Length-at))throw FtsVarint.Corrupt();int end=at+(int)size,col=0,pos=0;
                            if(!wanted){at=end;continue;}
                            while(at<end)
                            {
                                int n=FtsVarint.Int(bytes[..end],ref at,true);
                                if(_config.Detail=="column"){if(n<2 || n-2>int.MaxValue-col)throw FtsVarint.Corrupt();col+=n-2;positions!.Add(new(col,0));}
                                else if(n==1){int c=FtsVarint.Int(bytes[..end],ref at,true);if(c<=col)throw FtsVarint.Corrupt();col=c;pos=0;}
                                else{if(n<2 || n-2>int.MaxValue-pos)throw FtsVarint.Corrupt();pos+=n-2;positions!.Add(new(col,pos));}
                                if(col>=_config.Columns.Length)throw FtsVarint.Corrupt();
                            }
                        }
                        if(wanted && !Removed(segment,id)){if(positions!.Count==0)docs.Remove(id);else docs[id]=positions;}
                    }
                    doclist.Clear();literals.Clear();
                }
                void Append(ReadOnlySpan<byte> bytes,int from,int to,int firstRow)
                {if(!selected || to<=from)return;if(firstRow>=from && firstRow<to)literals.Add(doclist.WrittenCount+firstRow-from);FtsVarint.Put(doclist,bytes[from..to]);}
                for(long page=start;page<=segment.Last && !finished;page++)
                {
                    var bytes=Source.Read(((long)segment.Id<<37)+page).Span;
                    if(bytes.Length<4 || bytes.Length>65536)throw Source.MissingBlob(((long)segment.Id<<37)+page);
                    int firstRow=BinaryPrimitives.ReadUInt16BigEndian(bytes),footer=BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
                    // fts5LeafRead reports the actual blob for an invalid
                    // leaf extent, including prefix/materialized reads.
                    if(footer<4 || footer>bytes.Length)throw Source.MissingBlob(((long)segment.Id<<37)+page);
                    if(firstRow!=0 && (firstRow<4 || firstRow>=footer))throw FtsVarint.Corrupt();
                    List<int> offsets=[];int at=footer,offset=0;
                    while(at<bytes.Length){int delta=FtsVarint.Int(bytes,ref at,true);if(delta==0 || delta>footer-offset)throw FtsVarint.Corrupt();offset+=delta;if(offset<4 || offset>=footer)throw FtsVarint.Corrupt();offsets.Add(offset);}
                    Append(bytes,4,offsets.Count==0?footer:offsets[0],firstRow);
                    for(int t=0;t<offsets.Count;t++)
                    {
                        Finish();selected=false;at=offsets[t];int end=t+1<offsets.Count?offsets[t+1]:footer;
                        int prefix=t==0?0:FtsVarint.Int(bytes[..end],ref at,true),suffix=FtsVarint.Int(bytes[..end],ref at,true);
                        if(prefix>termLength || suffix==0 || suffix>end-at || termLength>0 && bytes.Slice(at,suffix).SequenceCompareTo(term.AsSpan(prefix,termLength-prefix))<=0)throw FtsVarint.Corrupt();
                        termLength=prefix+suffix;if(termLength>term.Length)Array.Resize(ref term,Math.Max(term.Length*2,termLength));bytes.Slice(at,suffix).CopyTo(term.AsSpan(prefix));at+=suffix;
                        if(termLength<2 || term[0]<'0' || term[0]>'0'+_config.Prefix.Length)throw FtsVarint.Corrupt();
                        var current=term.AsSpan(0,termLength);int comparison=current.SequenceCompareTo(target);selected=lookup.Prefix?current.StartsWith(target):comparison==0;
                        if(selected)key=new(0,term[0]-'0',FtsIndex.Key(current[1..]));
                        if(!selected && comparison>0){finished=true;break;}Append(bytes,at,end,0);
                    }
                }
                Finish();
            }
            return result;
        }
    }
}

// This bounds retained encoded or decoded postings, not the result of one active
// query or an already-materialized write/compaction index. Evicted entries can
// remain borrowed by active cursors; none of their collections are mutated.
internal sealed class Fts5ReadCache(ShadowStore sql,Func<string,string> table,FtsConfig config,bool useDoclistIndex=true)
{
    internal const long Budget=8*1024*1024;
    private readonly Fts5Index.Reader _reader=new(sql,table,config,useDoclistIndex,true);
    private readonly Dictionary<(Fts5Lookup,long?),LinkedListNode<Entry>> _entries=[];
    private readonly LinkedList<Entry> _lru=[];
    private sealed record Entry((Fts5Lookup,long?) Lookup,FtsIndex? Index,Fts5PackedPosting? Packed,long Bytes);
    internal long EstimatedBytes{get;private set;}
    internal int Count=>_entries.Count;
    internal bool Contains(Fts5Lookup lookup)=>_entries.ContainsKey((lookup,null));
    internal bool CanStreamExpression(Fts5Lookup lookup,out bool packed)
    {
        bool found=_entries.TryGetValue((lookup,null),out var node);
        packed=found && !lookup.Prefix && node!.Value.Packed is not null;
        return !found || packed;
    }
    internal Fts5PackedPosting? BorrowPacked(Fts5Lookup lookup)
    {
        if(!_entries.TryGetValue((lookup,null),out var node) || node.Value.Packed is null)return null;
        _lru.Remove(node);_lru.AddLast(node);return node.Value.Packed;
    }
    internal List<Fts5Lookup>? Expand(Fts5Lookup lookup,int limit,bool tokenData=false)=>_reader.Expand(lookup,limit,tokenData);
    internal Fts5PostingStream OpenExpression(Fts5Lookup lookup,bool descending,long budget)=>new(this,_reader.Open(lookup,descending),lookup,descending,budget,true);
    internal Fts5PostingStream? TryStream(Fts5Lookup lookup,bool descending)=>_entries.ContainsKey((lookup,null))?null:new(this,_reader.Open(lookup,descending),lookup,descending);
    internal void StoreStream(Fts5Lookup lookup,FtsIndex? index,Fts5PackedPosting? packed)
    {
        long bytes=256+lookup.Term.Length*2L;
        if(packed is not null)bytes+=packed.EstimatedBytes;
        else foreach(var (key,docs) in index!.Terms){bytes+=160+key.Term.Length*2L;foreach(var positions in docs.Values)bytes+=144+positions.Capacity*8L;}
        Admit(new((lookup,null),index,packed,bytes));
    }
    internal FtsIndex Get(Fts5Lookup lookup,long? rowid=null)
    {
        var entry=Find(lookup,rowid,false);return entry.Index??entry.Packed!.Expand();
    }
    internal FtsIndex? GetForCursor(Fts5Lookup lookup,out Fts5PackedPosting? packed)
    {
        var entry=Find(lookup,null,true);packed=entry.Packed;return entry.Index;
    }
    private Entry Find(Fts5Lookup lookup,long? rowid,bool pack)
    {
        var cacheKey=(lookup,rowid);
        if(_entries.TryGetValue(cacheKey,out var node)){_lru.Remove(node);_lru.AddLast(node);return node.Value;}
        FtsIndex? index=_reader.Read(lookup,rowid);Fts5PackedPosting? packed=null;long bytes=256+lookup.Term.Length*2L;
        if(pack && index.Terms.Count==1 && index.Terms.First().Value.Count>=512)
        {var term=index.Terms.First();packed=new(term.Key,term.Value);bytes+=packed.EstimatedBytes;index=null;}
        else foreach(var (key,docs) in index.Terms){bytes+=160+key.Term.Length*2L;foreach(var positions in docs.Values)bytes+=144+positions.Capacity*8L;}
        var entry=new Entry(cacheKey,index,packed,bytes);
        Admit(entry);return entry;
    }
    private void Admit(Entry entry)
    {
        if(entry.Bytes<=Budget)
        {
            if(_entries.Remove(entry.Lookup,out var old)){_lru.Remove(old);EstimatedBytes-=old.Value.Bytes;}
            while(EstimatedBytes+entry.Bytes>Budget || _entries.Count>=128){var first=_lru.First!;_lru.RemoveFirst();_entries.Remove(first.Value.Lookup);EstimatedBytes-=first.Value.Bytes;}
            _entries.Add(entry.Lookup,_lru.AddLast(entry));EstimatedBytes+=entry.Bytes;
        }
    }
}
