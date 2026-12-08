using PumaDB.Api;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    private void RemoveExternal5(long id,IReadOnlyList<SqlValue> values)
    {
        // fts5StorageDeleteFromIndex consumes the supplied delete document.
        // Looking up all old postings hides stale-content errors and turns an
        // external-content delete into an unnecessary full-index read.
        var index=WriteIndex5();var totals=Totals();
        HashSet<FtsKey>? secureKeys=Setting5("secure-delete",I(0)).ToInteger()!=0?[]:null;
        for(int column=0;column<Count;column++)
        {
            if(!Config.Indexed[column])continue;
            var text=values[column];string? locale=null;
            if(Config.Locale && Db.DecodeFtsLocale(text,out var decoded,out locale))text=decoded;
            long size=0;
            Tokenizer.Tokenize(text.Cast(Affinity.Text).Bytes,new(FtsTokenizeFlags.Document,locale),(token,start,end,flags)=>
            {
                if((flags&FtsTokenFlags.Colocated)==0 || size==0)size++;
                if(token.IsEmpty)return;
                if(token.Length>32768)token=token[..32768];
                void Delete(FtsKey key){secureKeys?.Add(key);Pending(key,id,[]);index.Set(key,id,[]);_pendingDelete5=true;}
                Delete(new(0,0,FtsIndex.Key(token)));
                for(int p=0;p<Config.Prefix.Length;p++)
                {
                    int length=PrefixBytes(token,Config.Prefix[p]);
                    if(length>0)Delete(new(0,p+1,FtsIndex.Key(token[..length])));
                }
            });
            totals[column+1]-=size;
            if(totals[column+1]<0)throw FtsVarint.Corrupt();
        }
        if(secureKeys is not null)RecordSecureDeletes5(secureKeys,id);
        if(totals[0]<1)throw FtsVarint.Corrupt();
        totals[0]--;
        if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize")+" WHERE id=?1",I(id));
        if(Config.ContentlessUnindexed)Sql.Write("DELETE FROM "+Table("content")+" WHERE id=?1",I(id));
        _dirty=true;FlushIfNeeded();
    }
}
