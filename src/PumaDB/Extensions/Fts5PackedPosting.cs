using PumaDB.Values;
using PumaDB.Core;

namespace PumaDB.Extensions;

// Immutable query-only postings. Large simple MATCH scans need rowids without
// a tree node, List object and backing array per document. Auxiliary functions
// can request the positions of one row, or expand a complete expression view.
internal sealed class Fts5PackedPosting
{
    private readonly FtsKey _key;
    internal readonly long[] Rowids;
    private readonly int[] _offsets;
    private readonly FtsPosition[]? _positions;
    private readonly byte[]? _encoded;
    private readonly string? _detail;
    private readonly int _columns;
    internal long EstimatedBytes=>256+_key.Term.Length*2L+Rowids.Length*8L+_offsets.Length*4L+(_positions?.Length??0)*8L+(_encoded?.Length??0);
    internal Fts5PackedPosting(FtsKey key,long[] rowids,int[] offsets,FtsPosition[] positions)
    {_key=key;Rowids=rowids;_offsets=offsets;_positions=positions;}
    internal Fts5PackedPosting(FtsKey key,long[] rowids,int[] offsets,byte[] positions,string detail,int columns)
    {_key=key;Rowids=rowids;_offsets=offsets;_encoded=positions;_detail=detail;_columns=columns;}
    internal Fts5PackedPosting(FtsKey key,SortedDictionary<long,List<FtsPosition>> docs)
    {
        _key=key;Rowids=new long[docs.Count];_offsets=new int[docs.Count+1];_positions=new FtsPosition[docs.Values.Sum(p=>p.Count)];
        int row=0,at=0;foreach(var (id,positions) in docs){Rowids[row]=id;_offsets[row++]=at;positions.CopyTo(_positions,at);at+=positions.Count;}_offsets[row]=at;
    }
    internal Fts5Positions RowPositions(int row)
    {
        int start=_offsets[row],length=_offsets[row+1]-start;
        if(_encoded is null)return new(_positions.AsSpan(start,length));
        WorkDiagnostics.Count(WorkCounter.FtsCachedPositionBytes,length);
        return new(_encoded.AsSpan(start,length),_detail!,_columns);
    }
    // First key >= value (or > value for an upper/exclusive bound). Keep SQL's
    // exact integer/real and storage-class comparison for noninteger operands.
    internal int Bound(SqlValue value,bool afterEqual)
    {
        if(value.Type==StorageClass.Integer)
        {int found=Array.BinarySearch(Rowids,value.Integer);return found<0?~found:found+(afterEqual?1:0);}
        int low=0,high=Rowids.Length;
        while(low<high)
        {int mid=low+((high-low)>>1),c=SqlValue.Compare(SqlValue.FromInteger(Rowids[mid]),value);if(c<0 || afterEqual && c==0)low=mid+1;else high=mid;}
        return low;
    }
    internal bool Matches(int row,FtsPhrase phrase)
    {
        foreach(var p in RowPositions(row))if((phrase.Columns is null || phrase.Columns.Contains(p.Column)) && (!phrase.Initial || p.Position==0))return true;
        return false;
    }
    internal IEnumerable<long> MatchingRows(FtsPhrase phrase)
    {for(int i=0;i<Rowids.Length;i++)if(Matches(i,phrase))yield return Rowids[i];}
    internal FtsIndex Expand()
    {
        var result=new FtsIndex();SortedDictionary<long,List<FtsPosition>> docs=[];result.Terms[_key]=docs;
        for(int i=0;i<Rowids.Length;i++){List<FtsPosition> positions=[];foreach(var p in RowPositions(i))positions.Add(p);docs[Rowids[i]]=positions;}return result;
    }
}
