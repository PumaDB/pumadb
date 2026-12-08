using System.Runtime.InteropServices;
using PumaDB.Core;

namespace PumaDB.Extensions;

// A cursor can stop after its first row without decoding the rest of a term.
// Completed scans may populate the existing bounded cache, so repeated broad
// queries retain their packed-rowid fast path. Partial scans never publish it.
internal sealed class Fts5PostingStream
{
    private Fts5Index.MergeCursor? _merge;
    private readonly Fts5ReadCache _cache;
    private readonly Fts5Lookup _lookup;
    private readonly bool _descending;
    private readonly long _budget;
    private readonly bool _lazyAdmission;
    private List<long>? _rows;
    private List<int>? _offsets;
    private List<byte>? _positions;
    private string _detail="full";
    private int _columns;
    private List<FtsPosition>? _currentPositions;
    private bool _positionsReady;
    private bool _admit=true;
    internal bool Eof=>_merge is null;
    internal long Rowid=>_merge!.Current.Rowid;
    internal Fts5PostingStream(Fts5ReadCache cache,Fts5Index.MergeCursor merge,Fts5Lookup lookup,bool descending,long budget=Fts5ReadCache.Budget,bool lazyAdmission=false)
    {_cache=cache;_merge=merge;_lookup=lookup;_descending=descending;_budget=budget;_lazyAdmission=lazyAdmission;if(merge.Eof)Complete();else{_detail=merge.Current.Detail;_columns=merge.Current.Columns;}}
    internal ReadOnlySpan<FtsPosition> Positions
    {
        get{if(!_positionsReady){_currentPositions??=[];_currentPositions.Clear();_merge!.Current.DecodePositions(_currentPositions);_positionsReady=true;}return CollectionsMarshal.AsSpan(_currentPositions);}
    }
    internal bool Matches(FtsPhrase phrase)
    {
        if(phrase.Columns is null && !phrase.Initial)return true;
        ReadOnlySpan<FtsPosition> positions;
        try{positions=Positions;}
        catch(EngineException error)when(error.Code==ResultCode.CorruptVtab && phrase.Columns is not null && !phrase.Initial && _detail=="full")
        {
            // fts5IndexExtractColset filters encoded columns before decoding
            // their positions. Damage confined to an unselected column need
            // not reject this query. Never admit partially validated bytes to
            // the shared full-term cache; ordinary valid postings keep it.
            AbandonCache();_currentPositions!.Clear();
            return _merge!.Current.HasSelectedColumn(phrase.Columns);
        }
        foreach(var p in positions)if((phrase.Columns is null || phrase.Columns.Contains(p.Column)) && (!phrase.Initial || p.Position==0))return true;return false;
    }
    private void AbandonCache(){_admit=false;_rows=null;_offsets=null;_positions=null;}
    // A rowid restriction can skip positions altogether. The shortened result
    // cannot populate the complete-term cache, including when it reaches EOF.
    internal void Skip(){AbandonCache();Next();}
    internal void Seek(long rowid){AbandonCache();_positionsReady=false;_merge!.Seek(rowid);if(_merge.Eof)Complete();}
    internal void Stop(){AbandonCache();_merge=null;_currentPositions=null;}
    internal void Next()
    {
        if(_lazyAdmission && !_positionsReady)AbandonCache();
        if(_admit)
        {
            var current=_merge!.Current;
            var bytes=current.Positions();
            if(!_positionsReady)Fts5Positions.Validate(bytes,_detail,_columns);
            // Own only the position slice, never its complete backing leaf.
            // Validation is charged now; later phrase/auxiliary decoding is
            // charged to that consumer without another retained graph.
            _rows??=[];_offsets??=[];_positions??=[];_rows.Add(Rowid);_offsets.Add(_positions.Count);
            if(bytes.Length==1)_positions.Add(bytes[0]);
            else if(!bytes.IsEmpty){int start=_positions.Count;CollectionsMarshal.SetCount(_positions,checked(start+bytes.Length));bytes.CopyTo(CollectionsMarshal.AsSpan(_positions)[start..]);}
            WorkDiagnostics.Count(WorkCounter.FtsAdmissionPositionBytes,bytes.Length);
            if(1024+_rows.Capacity*8L+_offsets.Capacity*4L+_positions.Capacity>_budget)AbandonCache();
        }
        _positionsReady=false;_merge!.Next();if(_merge.Eof)Complete();
    }
    private void Complete()
    {
        if(_admit)
        {
            var key=new FtsKey(0,_lookup.Index,_lookup.Term);
            if((_rows?.Count??0)>=512)
            {
                _offsets!.Add(_positions!.Count);long[] rows=_rows!.ToArray();int[] offsets;byte[] positions;
                if(_descending)
                {
                    Array.Reverse(rows);offsets=new int[_offsets.Count];positions=new byte[_positions.Count];int at=0;
                    for(int i=0;i<rows.Length;i++){int old=rows.Length-1-i,n=_offsets[old+1]-_offsets[old];offsets[i]=at;CollectionsMarshal.AsSpan(_positions).Slice(_offsets[old],n).CopyTo(positions.AsSpan(at));at+=n;}
                    offsets[^1]=at;
                }
                else{offsets=_offsets.ToArray();positions=CollectionsMarshal.AsSpan(_positions).ToArray();}
                _cache.StoreStream(_lookup,null,new(key,rows,offsets,positions,_detail,_columns));
            }
            else
            {
                var index=new FtsIndex();
                if(_rows is not null)
                {
                    SortedDictionary<long,List<FtsPosition>> docs=[];index.Terms[key]=docs;_offsets!.Add(_positions!.Count);
                    for(int i=0;i<_rows.Count;i++){List<FtsPosition> positions=[];foreach(var p in new Fts5Positions(CollectionsMarshal.AsSpan(_positions).Slice(_offsets[i],_offsets[i+1]-_offsets[i]),_detail,_columns))positions.Add(p);docs[_rows[i]]=positions;}
                }
                _cache.StoreStream(_lookup,index,null);
            }
        }
        _merge=null;_rows=null;_offsets=null;_positions=null;_currentPositions=null;
    }
}
