using System.Runtime.InteropServices;
using System.Text;

namespace PumaDB.Extensions;

internal sealed partial class FtsQuery
{
    // fts5ExprNodeNext/Next_OR/Next_AND and fts5ExprPhraseIsMatch: retain one
    // candidate per child, align rowids before reading position lists. All
    // cursors have the same direction; neither LIMIT nor OFFSET builds a
    // dictionary of the complete result. Large prefix expansions retain the
    // existing evaluator until a bounded external merge is available.
    internal StreamCursor? TryStream(Fts5ReadCache cache,bool descending,bool streamPrefix,Action tick)
    {
        if(!_config.Five || _root is null)return null;
        Dictionary<FtsPhrase,List<Fts5Lookup>[]> terms=[];int count=0;
        Fts5Lookup lastPrefix=default;bool lastTokenData=false;List<Fts5Lookup>? lastExpansion=null;
        foreach(var phrase in Phrases)
        {
            var tokens=new List<Fts5Lookup>[phrase.Terms.Count];terms.Add(phrase,tokens);
            for(int t=0;t<tokens.Length;t++)
            {
                tokens[t]=[];bool hasPacked=false;
                foreach(string alternative in phrase.Terms[t])
                {
                    string term=alternative;
                    if(phrase.TokenData && term.IndexOf('\0') is int zero && zero>=0)term=term[..zero];
                    bool prefix=phrase.PrefixTerms.Contains(t);int ix=prefix?Array.IndexOf(phrase.PrefixIndexes,Encoding.UTF8.GetString(FtsIndex.Bytes(term)).EnumerateRunes().Count())+1:0;
                    bool tokenData=phrase.TokenData && !prefix && ix==0;
                    var lookup=new Fts5Lookup(ix,term,ix==0 && (prefix || tokenData));
                    // An unordered aggregate over a narrow prefix is cheaper
                    // as one directory range read. Ordered/limited consumers
                    // benefit from independently advancing its term streams.
                    if(lookup.Prefix && !streamPrefix && !tokenData)return null;
                    // Small decoded entries retain their existing warm path.
                    // A packed exact term can feed this same expression cursor.
                    if(!cache.CanStreamExpression(lookup,out bool cached))return null;
                    hasPacked|=cached;
                    if(!lookup.Prefix)
                    {
                        if(!tokens[t].Contains(lookup)){tokens[t].Add(lookup);if(++count>64)return null;}
                        continue;
                    }
                    // Repeated prefix phrases may share immutable expansion
                    // names, but every phrase still owns its advancing cursors.
                    int limit=Math.Min(16,64-count);
                    var expanded=lastExpansion is not null && lookup==lastPrefix && tokenData==lastTokenData
                        ?lastExpansion:cache.Expand(lookup,limit,tokenData);
                    if(expanded is null || expanded.Count>limit)return null;
                    lastPrefix=lookup;lastTokenData=tokenData;lastExpansion=expanded;
                    foreach(var item in expanded)if(!tokens[t].Contains(item))
                    {if(!cache.CanStreamExpression(item,out cached))return null;hasPacked|=cached;tokens[t].Add(item);if(++count>64)return null;}
                }
                // Multi-alternative warm terms keep the existing evaluator;
                // do not add another mixed-source merger for this optimization.
                if(hasPacked && tokens[t].Count!=1)return null;
            }
        }
        long budget=Fts5ReadCache.Budget/Math.Max(1,count);
        TermStream Term(List<Fts5Lookup> names)
        {
            var packed=names.Count==1?cache.BorrowPacked(names[0]):null;
            return new(packed is null?names.Select(l=>cache.OpenExpression(l,descending,budget)).ToArray():[],descending,packed);
        }
        StreamCursor Build(Node node)=>node switch
        {
            PhraseNode p=>new PhraseStream(p.Phrase,terms[p.Phrase].Select(Term).ToArray(),descending,tick),
            Binary b=>new BinaryStream(b.Operator,Build(b.Left),Build(b.Right),descending,tick),
            Near n=>new NearStream(n.Phrases.Select(Build).ToArray(),n.Distance,descending,tick),
            _=>throw Error()
        };
        return Build(_root);
    }
    internal abstract class StreamCursor(bool descending,Action tick)
    {
        protected readonly bool Descending=descending;
        protected readonly Action Tick=tick;
        internal abstract bool Eof{get;}
        internal abstract long Rowid{get;}
        internal abstract List<FtsHit> Hits{get;}
        internal abstract void Next();
        internal abstract void Seek(long rowid);
        internal abstract void Stop();
        protected bool Before(long a,long b)=>Descending?a>b:a<b;
    }
    private sealed class TermStream(Fts5PostingStream[] sources,bool descending,Fts5PackedPosting? packed=null)
    {
        private readonly List<FtsPosition> _positions=[];
        private Fts5PackedPosting? _packed=packed;
        private int _packedAt=descending?(packed?.Rowids.Length??0)-1:0;
        private bool _positionsReady;
        internal bool Eof{get;private set;}=true;
        internal long Rowid{get;private set;}
        internal void First()=>Select();
        private void Select()
        {
            if(_packed is not null){Eof=(uint)_packedAt>=(uint)_packed.Rowids.Length;if(!Eof)Rowid=_packed.Rowids[_packedAt];return;}
            if(sources.Length==1){var source=sources[0];Eof=source.Eof;if(!Eof)Rowid=source.Rowid;return;}
            Eof=true;
            foreach(var s in sources)if(!s.Eof && (Eof || (descending?s.Rowid>Rowid:s.Rowid<Rowid))){Rowid=s.Rowid;Eof=false;}
        }
        internal ReadOnlySpan<FtsPosition> Positions
        {
            get
            {
                if(_packed is not null)
                {
                    if(!_positionsReady){_positions.Clear();foreach(var p in _packed.RowPositions(_packedAt))_positions.Add(p);_positionsReady=true;}
                    return CollectionsMarshal.AsSpan(_positions);
                }
                if(sources.Length==1)return sources[0].Positions;
                _positions.Clear();foreach(var s in sources)if(!s.Eof && s.Rowid==Rowid)_positions.AddRange(s.Positions);
                _positions.Sort(static(a,b)=>a.Column!=b.Column?a.Column.CompareTo(b.Column):a.Position.CompareTo(b.Position));
                int n=0;foreach(var p in CollectionsMarshal.AsSpan(_positions))if(n==0 || _positions[n-1]!=p)_positions[n++]=p;
                if(n<_positions.Count)_positions.RemoveRange(n,_positions.Count-n);return CollectionsMarshal.AsSpan(_positions);
            }
        }
        internal void Next()
        {
            if(_packed is not null){_packedAt+=descending?-1:1;_positionsReady=false;Select();return;}
            if(sources.Length==1)sources[0].Next();
            else{long old=Rowid;foreach(var s in sources)if(!s.Eof && s.Rowid==old)s.Next();}
            Select();
        }
        internal void Seek(long id)
        {
            if(_packed is not null)
            {
                if(!Eof && (descending?Rowid>id:Rowid<id))
                {_packedAt=_packed.Bound(PumaDB.Values.SqlValue.FromInteger(id),descending)-(descending?1:0);_positionsReady=false;Select();}
                return;
            }
            if(sources.Length==1){if(!Eof && (descending?Rowid>id:Rowid<id))sources[0].Seek(id);}
            else foreach(var s in sources)if(!s.Eof && (descending?s.Rowid>id:s.Rowid<id))s.Seek(id);
            Select();
        }
        internal void Stop(){foreach(var s in sources)s.Stop();_packed=null;_positions.Clear();Eof=true;}
    }
    private sealed class PhraseStream:StreamCursor
    {
        private readonly FtsPhrase _phrase;
        private readonly TermStream[] _terms;
        private readonly List<FtsHit> _hits=[];
        private bool _eof,_ready;
        internal PhraseStream(FtsPhrase phrase,TermStream[] terms,bool descending,Action tick):base(descending,tick)
        {_phrase=phrase;_terms=terms;foreach(var t in terms)t.First();Locate();}
        internal override bool Eof=>_eof;
        internal override long Rowid=>_terms[0].Rowid;
        internal override List<FtsHit> Hits{get{if(!_ready)Match();return _hits;}}
        private bool Match()
        {
            _hits.Clear();_ready=true;
            foreach(var p in _terms[0].Positions)
                if((_phrase.Columns is null || _phrase.Columns.Contains(p.Column)) && (!_phrase.Initial || p.Position==0))_hits.Add(new(_phrase.Number,p.Column,p.Position,_terms.Length));
            for(int token=1;token<_terms.Length && _hits.Count>0;token++)
            {
                var positions=_terms[token].Positions;int at=0,write=0;
                foreach(var h in CollectionsMarshal.AsSpan(_hits))
                {
                    long target=(long)h.Start+token;
                    while(at<positions.Length && (positions[at].Column<h.Column || positions[at].Column==h.Column && positions[at].Position<target))at++;
                    if(at<positions.Length && positions[at].Column==h.Column && positions[at].Position==target)_hits[write++]=h;
                }
                if(write<_hits.Count)_hits.RemoveRange(write,_hits.Count-write);
            }
            return _hits.Count>0;
        }
        private void Locate()
        {
            _ready=false;
            while(true)
            {
                if(_terms.Length==0){_eof=true;return;}
                // fts5ExprNodeNext_STRING walks its phrase iterators directly.
                // Fold EOF and maximum-rowid selection into the same pass;
                // this runs for every row of a complete phrase scan.
                long id=_terms[0].Rowid;
                foreach(var t in _terms){if(t.Eof){_eof=true;return;}if(Before(id,t.Rowid))id=t.Rowid;}
                bool aligned=true;foreach(var t in _terms)if(Before(t.Rowid,id)){t.Seek(id);if(t.Eof){_eof=true;return;}if(t.Rowid!=id)aligned=false;}
                if(!aligned){Tick();continue;}
                if(_terms.Length==1 && _phrase.Columns is null && !_phrase.Initial || Match())return;
                _terms[0].Next();_ready=false;Tick();
            }
        }
        internal override void Next(){_terms[0].Next();Locate();}
        internal override void Seek(long rowid){if(_eof || !Before(Rowid,rowid))return;foreach(var t in _terms)t.Seek(rowid);Locate();}
        internal override void Stop(){foreach(var t in _terms)t.Stop();_eof=true;}
    }
    private sealed class BinaryStream:StreamCursor
    {
        private readonly string _op;
        private readonly StreamCursor _left,_right;
        private readonly List<FtsHit> _hits=[];
        private bool _eof,_ready;
        private long _id;
        internal BinaryStream(string op,StreamCursor left,StreamCursor right,bool descending,Action tick):base(descending,tick)
        {_op=op;_left=left;_right=right;Locate();}
        internal override bool Eof=>_eof;
        internal override long Rowid=>_id;
        internal override List<FtsHit> Hits
        {
            get
            {
                if(!_ready){_hits.Clear();if(!_left.Eof && _left.Rowid==_id)_hits.AddRange(_left.Hits);if(_op!="NOT" && !_right.Eof && _right.Rowid==_id)_hits.AddRange(_right.Hits);_ready=true;}
                return _hits;
            }
        }
        private void Locate()
        {
            _ready=false;
            if(_op=="OR")
            {
                _eof=_left.Eof && _right.Eof;if(!_eof)_id=_right.Eof || !_left.Eof && Before(_left.Rowid,_right.Rowid)?_left.Rowid:_right.Rowid;return;
            }
            while(!_left.Eof)
            {
                if(!_right.Eof && Before(_right.Rowid,_left.Rowid))_right.Seek(_left.Rowid);
                if(_op=="NOT")
                {if(_right.Eof || _left.Rowid!=_right.Rowid){_id=_left.Rowid;return;}_left.Next();}
                else
                {if(_right.Eof)break;if(_left.Rowid==_right.Rowid){_id=_left.Rowid;return;}_left.Seek(_right.Rowid);}
                Tick();
            }
            _eof=true;
        }
        internal override void Next()
        {
            if(!_left.Eof && _left.Rowid==_id)_left.Next();
            // fts5ExprNodeNext_AND advances one child, then seeks the others
            // to its next candidate. Eagerly stepping both can read a page
            // that the rare child immediately skips, even after its EOF.
            if(_op=="OR" && !_right.Eof && _right.Rowid==_id)_right.Next();
            Locate();
        }
        internal override void Seek(long rowid){if(_eof || !Before(_id,rowid))return;_left.Seek(rowid);_right.Seek(rowid);Locate();}
        internal override void Stop(){_left.Stop();_right.Stop();_eof=true;}
    }
    private sealed class NearStream:StreamCursor
    {
        private readonly StreamCursor[] _parts;
        private readonly int _distance;
        private readonly int[] _positions;
        private readonly List<FtsHit>[] _lists;
        private readonly int[] _accepted;
        private readonly List<FtsHit> _hits=[];
        private bool _eof;
        internal NearStream(StreamCursor[] parts,int distance,bool descending,Action tick):base(descending,tick)
        {_parts=parts;_distance=distance;_positions=new int[parts.Length];_lists=new List<FtsHit>[parts.Length];_accepted=new int[parts.Length];Locate();}
        internal override bool Eof=>_eof;
        internal override long Rowid=>_parts[0].Rowid;
        internal override List<FtsHit> Hits=>_hits;
        private long Position(int p,int ahead=0)
        {
            int at=_positions[p]+ahead;var list=_lists[p];
            if(at>=list.Count)return long.MaxValue;
            var hit=list[at];return ((long)hit.Column<<32)+(uint)hit.Start;
        }
        private bool Match()
        {
            Array.Clear(_positions);Array.Clear(_accepted);_hits.Clear();
            for(int p=0;p<_parts.Length;p++){_lists[p]=_parts[p].Hits;if(_lists[p].Count==0)return false;}
            bool eof=false;
            while(!eof)
            {
                long max=Position(0);bool match;
                do
                {
                    match=true;
                    for(int p=0;p<_parts.Length;p++)
                    {
                        long min=max-_lists[p][0].Length-_distance;
                        long position=Position(p);
                        if(position<min || position>max)
                        {
                            match=false;while(position<min)
                            {if(++_positions[p]>=_lists[p].Count){eof=true;break;}position=Position(p);}
                            if(eof)break;if(position>max)max=position;
                        }
                    }
                }while(!match && !eof);
                if(eof)break;
                // fts5ExprNearIsMatch appends only a changed position to each
                // phrase's output. Positions advance monotonically and each
                // child owns a distinct phrase number: no hit hash is needed.
                for(int p=0;p<_parts.Length;p++)if(_accepted[p]!=_positions[p]+1)
                {_accepted[p]=_positions[p]+1;_hits.Add(_lists[p][_positions[p]]);}
                int advance=0;long next=Position(0,1);
                for(int p=1;p<_parts.Length;p++){long position=Position(p,1);if(position<next){next=position;advance=p;}}
                if(++_positions[advance]>=_lists[advance].Count)eof=true;
            }
            return _hits.Count>0;
        }
        private void Locate()
        {
            while(true)
            {
                if(_parts.Length==0 || _parts[0].Eof){_eof=true;return;}
                long id=_parts[0].Rowid;
                for(int i=1;i<_parts.Length;i++){var p=_parts[i];if(p.Eof){_eof=true;return;}if(Before(id,p.Rowid))id=p.Rowid;}
                bool aligned=true;foreach(var p in _parts)if(Before(p.Rowid,id)){p.Seek(id);if(p.Eof){_eof=true;return;}if(p.Rowid!=id)aligned=false;}
                if(aligned){if(Match())return;_parts[0].Next();}Tick();
            }
        }
        internal override void Next(){_parts[0].Next();Locate();}
        internal override void Seek(long rowid){if(_eof || !Before(Rowid,rowid))return;foreach(var p in _parts)p.Seek(rowid);Locate();}
        internal override void Stop(){foreach(var p in _parts)p.Stop();_eof=true;}
    }
}
