using System.Diagnostics.CodeAnalysis;

namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    private Fts5ReadCache? _reads5;
    private ulong _readVersion5,_readRevision5;
    private ulong _structureVersion5=ulong.MaxValue,_settingsVersion5=ulong.MaxValue;
    private void ValidateStructure5()
    {
        // Full content/rowid scans still validate corrupt structure records,
        // but a successful flush has already validated this exact snapshot.
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_structureVersion5!=pager.ImageVersion)EnsureReadCache5(pager.ImageVersion);
    }
    internal FtsIndex QueryIndex(FtsQuery query,bool instanceTokens=false)=>ReadQueryIndex(query,instanceTokens,false,out _)!;
    internal FtsIndex? CursorIndex(FtsQuery query,out Fts5PackedPosting? packed)=>ReadQueryIndex(query,false,true,out packed);
    [MemberNotNull(nameof(_reads5))]
    private void EnsureReadCache5(ulong version)
    {
        if(_reads5 is not null && _readVersion5==version && _readRevision5==_revision)return;
        if(!_dirty)
        {
            if(_version!=version){_totals=null;_origin5=null;}
            if(_settingsVersion5!=version)_settings=null;
        }
        // Secure-delete may leave stale doclist page bounds. As in native
        // fts5SegIterReverse, use leaf traversal for that older index state.
        bool useDoclistIndex=Setting5("version",I(4)).ToInteger()==4;
        try{_reads5=new(Sql,Table,Config,useDoclistIndex);}
        catch(PumaDB.Core.EngineException error)when(((int)error.Code&255)==(int)PumaDB.Core.ResultCode.Corrupt)
        {throw new PumaDB.Core.EngineException(error.Code,"fts5: corrupt structure record for table \""+Name+"\"");}
        _readVersion5=version;_readRevision5=_revision;_structureVersion5=version;
    }
    private Fts5PostingStream? TryStream5(FtsQuery query,bool descending)
    {
        if(!Config.Five || _dirty || !query.TrySimpleKey(0,out _,out var key))return null;
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && !_partial5 && _version==pager.ImageVersion)return null;
        EnsureReadCache5(pager.ImageVersion);return _reads5!.TryStream(new(key.Index,key.Term,false),descending);
    }
    private FtsQuery.StreamCursor? TryExpressionStream5(FtsQuery query,bool descending,bool streamPrefix)
    {
        if(!Config.Five || _dirty || query.TrySimpleKey(0,out _,out _))return null;
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && !_partial5 && _version==pager.ImageVersion)return null;
        EnsureReadCache5(pager.ImageVersion);
        if(query.ExactPhrase is {} phrase && !_reads5.CanStreamExpression(new(0,phrase.Terms[0][0],false),out _))return null;
        return query.TryStream(_reads5,descending,streamPrefix,Db.Tick);
    }
    private FtsIndex? ReadQueryIndex(FtsQuery query,bool instanceTokens,bool pack,out Fts5PackedPosting? packed)
    {
        packed=null;
        if(!Config.Five)return ReadQueryIndex4(query);
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && !_partial5 && (_dirty || _version==pager.ImageVersion))return _index;
        EnsureReadCache5(pager.ImageVersion);
        if(pack && !_dirty && query.TrySimpleKey(0,out _,out var simpleKey))return _reads5.GetForCursor(new(simpleKey.Index,simpleKey.Term,false),out packed);
        var result=new FtsIndex();
        // Like the native phrase iterators' rowid intersection, a unique first
        // term restricts every following token to that document. Keep these
        // restricted postings separate from unrestricted cached terms: bm25,
        // QueryPhrase and subsequent broad searches must retain their semantics.
        if(!_dirty && !instanceTokens && query.ExactPhrase is { } phrase)
        {
            string first=phrase.Terms[0][0];var initial=_reads5.Get(new(0,first,false));
            if(!initial.Terms.TryGetValue(new(0,0,first),out var docs) || docs.Count==0)return initial;
            if(docs.Count==1)
            {
                result.Terms.Add(new(0,0,first),docs);long id=docs.First().Key;
                for(int t=1;t<phrase.Terms.Count;t++)foreach(var (key,posting) in _reads5.Get(new(0,phrase.Terms[t][0],false),id).Terms)result.Terms.TryAdd(key,posting);
                return result;
            }
        }
        var lookups=query.Lookups(instanceTokens);
        foreach(var lookup in lookups)
        {
            var selected=_reads5.Get(lookup);
            if(!_dirty && lookups.Count==1)return selected;
            foreach(var (key,docs) in selected.Terms)result.Terms.TryAdd(key,_dirty?new(docs):docs);
        }
        if(_dirty)
        {
            // Cached disk postings are immutable. Apply unflushed replacements
            // and contentless tombstones only to this cursor's private view.
            foreach(var docs in result.Terms.Values)foreach(var deletion in _deletes5)docs.Remove(deletion.Rowid);
            foreach(var (key,pending) in _pending.Terms)
            {
                if(!lookups.Any(l=>l.Includes(key)))continue;
                if(!result.Terms.TryGetValue(key,out var docs))result.Terms[key]=docs=[];
                foreach(var (id,positions) in pending){if(positions.Count==0)docs.Remove(id);else docs[id]=positions;}
            }
        }
        return result;
    }
}
