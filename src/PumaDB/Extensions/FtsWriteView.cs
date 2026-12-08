using PumaDB.Values;

namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    private ReadOnlySpan<byte> IndexText(SqlValue value)
    {
        var text=value.Cast(Affinity.Text).Bytes;
        // FTS4 pending terms, deferred evaluation and integrity checks open
        // the tokenizer with length -1. Auxiliary text remains counted.
        if(!Config.Five){int nul=text.IndexOf((byte)0);if(nul>=0)text=text[..nul];}
        return text;
    }

    // sqlite3Fts3PendingTermsAdd / sqlite3Fts5StorageInsert retain pending
    // postings, not the historical decoded index. Query/maintenance promotion
    // still has a complete view with the same pending undo overlay.
    private FtsIndex WriteIndex()
    {
        if(Config.Five)return WriteIndex5();
        // The docsize B-tree proves existence for external/contentless inserts
        // too. Only replacement/deletion needs historical terms; Remove promotes
        // those cases before changing them. Legacy tables without docsize retain
        // the complete-view fallback.
        if(Config.Content is not null && !Config.Docsize)return Index();
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && (_dirty || _version==pager.ImageVersion) && (_partial5 || _writeCacheBytes<=Fts5ReadCache.Budget))return _index;
        if(!_dirty)_totals=null;
        _index=new();_partial5=_dirty || Sql.Scalar("SELECT 1 FROM "+Table("segdir")+" LIMIT 1") is not null;_writeCacheBytes=0;
        foreach(var (key,docs) in _pending.Terms)foreach(var (id,positions) in docs)_index.Set(key,id,positions);
        _version=pager.ImageVersion;return _index;
    }

    private void RemoveOwned(long id,bool removeContent)
    {
        var content=Content(id);if(content is null)return;
        HashSet<FtsKey> keys=[];int language=Config.Language is null?0:(int)content[^1].ToInteger();
        long[] sizes=new long[Count];long bytes=0;
        for(int c=0;c<Count;c++)
        {
            if(!Config.Indexed[c])continue;
            var value=content[c].Cast(Affinity.Text);bytes+=value.ByteLength;int col=c,position=-1;
            Tokenizer.Tokenize(IndexText(value),new(Api.FtsTokenizeFlags.Document,Config.Five?Locale(id,c):null,language),(token,_,_,flags)=>
            {
                if((flags&Api.FtsTokenFlags.Colocated)==0 || Config.Five && position<0){position++;sizes[col]++;}
                else if(position<0)throw FtsConfig.Error("colocated token must follow a token");
                if(token.IsEmpty)return;if(Config.Five && token.Length>32768)token=token[..32768];
                keys.Add(new(language,0,FtsIndex.Key(token)));
                for(int p=0;p<Config.Prefix.Length;p++)
                {int n=Config.Five?PrefixBytes(token,Config.Prefix[p]):Config.Prefix[p];if(n>0 && token.Length>=n)keys.Add(new(language,p+1,FtsIndex.Key(token[..n])));}
            });
        }
        RecordSecureDeletes5(keys,id);
        foreach(var key in keys)Pending(key,id,[]);
        _index!.Delete(id);
        var totals=Totals();CheckDeleteTotals5(totals,sizes);if(totals[0]>0)totals[0]--;
        for(int c=0;c<Count;c++)totals[c+1]=Math.Max(0,totals[c+1]-sizes[c]);
        totals[^1]=Math.Max(0,totals[^1]-bytes);
        if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize")+" WHERE "+(Config.Five?"id":"docid")+"=?1",I(id));
        if(removeContent)Sql.Write("DELETE FROM "+ContentTable+" WHERE "+IdColumn+"=?1",I(id));
        _dirty=true;
        if(Config.Five && keys.Count>0)_pendingDelete5=true;
        if(!Config.Five)ClearEmptyContent4();
    }

    private void CheckDeleteTotals5(long[] totals,long[] sizes)
    {
        // fts5StorageDeleteFromIndex rejects damaged totals instead of
        // silently clamping them and publishing a self-inconsistent index.
        if(!Config.Five)return;
        if(totals[0]<1)throw FtsVarint.Corrupt();
        for(int column=0;column<Count;column++)if(totals[column+1]<sizes[column])throw FtsVarint.Corrupt();
    }

    private void ClearEmptyContent4()
    {
        // fts3DeleteByRowid discards obsolete segments when the last owned
        // document is deleted. Confirm the content B-tree before trusting
        // cached statistics; external-content tables do not have this contract.
        if(Config.Content is not null || Totals()[0]!=0 ||
            Sql.Scalar("SELECT 1 FROM "+ContentTable+" LIMIT 1") is not null)return;
        ResetPending();_index=new();_partial5=false;_writeCacheBytes=0;
        _totals=new long[Count+2];
        Sql.Write("DELETE FROM "+Table("segments"));
        Sql.Write("DELETE FROM "+Table("segdir"));
        if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize"));
        Sql.Write("DELETE FROM "+Table("stat"));
    }

}
