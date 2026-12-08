using System.Text;

namespace PumaDB.Extensions;

internal readonly record struct Fts4Lookup(int Language,Fts5Lookup Lookup);

internal sealed partial class FtsTable
{
    private readonly Dictionary<Fts4Lookup,(FtsIndex Index,long Bytes,long OverflowPages)> _reads4=[];
    private readonly Queue<Fts4Lookup> _order4=[];
    private long _readBytes4;
    private FtsKey _simpleKey4;
    private long[]? _simpleRows4;
    private long _simpleRowBytes4;
    private ulong _readVersion4=ulong.MaxValue,_readRevision4;
    private FtsIndex ReadQueryIndex4(FtsQuery query)
    {
        if(_noIncrDoclist4)return Index();
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        // Committed full-index ownership must not bypass deferred planning:
        // matchinfo exposes its potential phrase counts even on a warm query.
        if(_index is not null && !_partial5 && _dirty)return _index;
        if(_readVersion4!=pager.ImageVersion || _readRevision4!=_revision){ClearReadCache4();if(!_dirty)_totals=null;_readVersion4=pager.ImageVersion;_readRevision4=_revision;}
        FtsIndex? result=null;var lookups=query.Lookups4();
        IReadOnlyList<PumaDB.Values.SqlValue[]>? directory=null;
        if(!_dirty && Config.Content is null && lookups.Count>1)
        {
            if(TryReadDeferred4(query,lookups,ref directory,out var deferred))return deferred;
        }
        foreach(var lookup in lookups)
        {
            var cached=ReadLookup4(lookup,directory);
            if(!_dirty && lookups.Count==1)return cached;
            result??=new();
            foreach(var (key,docs) in cached.Terms)result.Terms.TryAdd(key,_dirty?new(docs):docs);
            if(_dirty)foreach(var (key,pending) in _pending.Terms)
            {
                if(key.Language!=lookup.Language || !lookup.Lookup.Includes(key))continue;
                if(!result.Terms.TryGetValue(key,out var docs))result.Terms[key]=docs=[];
                foreach(var (id,positions) in pending){if(positions.Count==0)docs.Remove(id);else docs[id]=positions;}
            }
        }
        return result??new();
    }
    private FtsIndex ReadLookup4(Fts4Lookup lookup,IReadOnlyList<PumaDB.Values.SqlValue[]>? directory=null,long overflowPages=-1)
    {
        if(_reads4.TryGetValue(lookup,out var cached))return cached.Index;
        var index=Fts4Index.Load(Sql,Table,Config.Prefix.Length+1,Config.Descending,lookup:lookup,directory:directory);
        long bytes=264+lookup.Lookup.Term.Length*2L;
        foreach(var (key,docs) in index.Terms){bytes+=224+key.Term.Length*2L;foreach(var positions in docs.Values)bytes+=272+positions.Capacity*8L;}
        if(bytes<=Fts5ReadCache.Budget)
        {
            if(_simpleRows4 is not null && (_reads4.Count>=127 || _readBytes4+bytes>Fts5ReadCache.Budget))ClearSimpleRows4();
            while(_reads4.Count>=128 || _readBytes4+bytes>Fts5ReadCache.Budget)EvictRead4();
            _reads4.Add(lookup,(index,bytes,overflowPages));_order4.Enqueue(lookup);_readBytes4+=bytes;
        }
        return index;
    }
    // Keep one immutable ascending rowid vector within the existing shared
    // 128-entry/8-MiB lookup budget. Repeated simple cursors borrow it instead
    // of copying the SortedDictionary keys on every Filter. The key includes
    // language/prefix index; snapshot and pending mutations invalidate it.
    private long[] SimpleRows4(FtsKey key,SortedDictionary<long,List<FtsPosition>>? docs)
    {
        if(_simpleRows4 is not null && _simpleKey4==key)return _simpleRows4;
        long[] rows=docs is null?[]:docs.Keys.ToArray();
        long bytes=128+key.Term.Length*2L+rows.Length*8L;
        if(bytes>Fts5ReadCache.Budget)return rows;
        ClearSimpleRows4();
        while(_reads4.Count>=128 || _readBytes4+bytes>Fts5ReadCache.Budget)EvictRead4();
        _simpleKey4=key;_simpleRows4=rows;_simpleRowBytes4=bytes;_readBytes4+=bytes;
        return rows;
    }
    private void EvictRead4(){var old=_order4.Dequeue();_readBytes4-=_reads4[old].Bytes;_reads4.Remove(old);}
    private void ClearSimpleRows4(){_simpleRows4=null;_simpleKey4=default;_readBytes4-=_simpleRowBytes4;_simpleRowBytes4=0;}
    private void ClearReadCache4(){_reads4.Clear();_order4.Clear();_simpleRows4=null;_simpleKey4=default;_simpleRowBytes4=0;_readBytes4=0;}
}

internal sealed partial class FtsQuery
{
    internal HashSet<Fts4Lookup> Lookups4()
    {
        HashSet<Fts4Lookup> result=[];
        foreach(var phrase in Phrases)for(int t=0;t<phrase.Terms.Count;t++)foreach(string term in phrase.Terms[t])
        {
            bool prefix=phrase.PrefixTerms.Contains(t);int index=prefix?Array.IndexOf(_config.Prefix,term.Length)+1:0;
            result.Add(new(_context.LanguageId,new(index,term,prefix && index==0)));
        }
        // FTS4's public phrase list excludes the right operand of NOT. The
        // expression still needs those postings to exclude its matching rows.
        void Visit(Node? node)
        {
            if(node is PhraseNode p && !Phrases.Contains(p.Phrase))
                for(int t=0;t<p.Phrase.Terms.Count;t++)foreach(string term in p.Phrase.Terms[t]){bool prefix=p.Phrase.PrefixTerms.Contains(t);int index=prefix?Array.IndexOf(_config.Prefix,term.Length)+1:0;result.Add(new(_context.LanguageId,new(index,term,prefix && index==0)));}
            else if(node is Binary b){Visit(b.Left);Visit(b.Right);}else if(node is Near n)foreach(var p2 in n.Phrases)Visit(p2);
        }
        Visit(_root);return result;
    }
}
