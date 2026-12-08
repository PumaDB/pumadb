using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;
namespace PumaDB.Extensions;

internal sealed partial class FtsTable
{
    // fts3ChecksumIndex/fts5StorageIntegrity compare independently tokenized
    // content with every live posting. Here the comparison is exact, including
    // prefix indexes, rather than relying on an XOR checksum.
    private void CheckIntegrity(bool external)
    {
        FlushPending();_totals=null;if(Config.Five){_settings=null;_=Setting5("version",I(4));}
        FtsIndex ReadIndex()
        {
            var index=Config.Five?Fts5Index.Load(Sql,Table,Config,true,secureFormat:Setting5("version",I(4)).ToInteger()==5):Fts4Index.Load(Sql,Table,Config.Prefix.Length+1,Config.Descending,true);
            foreach(var (key,docs) in index.Terms)foreach(var positions in docs.Values)
            {
                if(key.Index>Config.Prefix.Length)throw FtsVarint.Corrupt();
                FtsPosition previous=new(-1,-1);
                foreach(var p in positions){if((uint)p.Column>=(uint)Count || p.Position<0 || p.Column<previous.Column || p.Column==previous.Column && (p.Position<previous.Position || p.Position==previous.Position && !Config.Five))throw FtsVarint.Corrupt();previous=p;}
            }
            return index;
        }
        if(Config.Docsize)foreach(var row in Sql.Read("SELECT "+(Config.Five?"sz":"size")+" FROM "+Table("docsize")))
        {int at=0;for(int c=0;c<Count;c++){ulong n=FtsVarint.Read(row[0].Bytes,ref at,Config.Five);if(n>int.MaxValue)throw FtsVarint.Corrupt();}if(at!=row[0].ByteLength)throw FtsVarint.Corrupt();}
        if(Config.Content=="" || Config.Five && Config.Content is not null && !external){_=ReadIndex();return;}
        // Keep exact comparisons without retaining a second decoded database.
        // Validate the disk view once, then compare and release one document
        // at a time. A corrupt index diagnostic is deferred until content and
        // metadata checks, preserving fts5StorageIntegrity's error precedence.
        FtsIndex? disk=null;EngineException? indexError=null;bool mismatch=false;
        try{disk=ReadIndex();}
        catch(EngineException error)when(error.Code==ResultCode.CorruptVtab){indexError=error;}
        long[] totals=new long[Count+2];
        foreach(var row in ReadContent("SELECT "+IdColumn+","+string.Join(',',Enumerable.Range(0,Count).Select(ReadColumn))+(Config.Language is null?"":","+(Config.Content is null?"langid":ShadowStore.Quote(Config.Language)))+" FROM "+ContentTable))
        {
            var expected=new FtsIndex();
            Db.Tick();long id=row[0].ToInteger();int language=Config.Language is null?0:(int)row[^1].ToInteger();long[] sizes=new long[Count];totals[0]++;
            for(int column=0;column<Count;column++)
            {
                if(!Config.Indexed[column])continue;int col=column,position=-1;var text=row[col+1];string? locale=null;
                if(Config.Five && Db.DecodeFtsLocale(text,out var decoded,out locale))text=decoded;else if(Config.Five)locale=Locale(id,col);
                totals[^1]+=text.Cast(Affinity.Text).ByteLength;
                Tokenizer.Tokenize(IndexText(text),new(PumaDB.Api.FtsTokenizeFlags.Document,locale,language),(token,start,end,flags)=>
                {
                    if((flags&PumaDB.Api.FtsTokenFlags.Colocated)==0 || position<0){position++;sizes[col]++;}if(token.IsEmpty)return;
                    if(Config.Five && token.Length>32768)token=token[..32768];var pos=new FtsPosition(Config.Five && Config.Detail=="none"?0:col,Config.Five && Config.Detail!="full"?0:position);
                    bool duplicates=Config.Five && Config.Detail=="full";
                    expected.Add(new(language,0,FtsIndex.Key(token)),id,pos,duplicates);
                    for(int p=0;p<Config.Prefix.Length;p++){int n=Config.Five?PrefixBytes(token,Config.Prefix[p]):Config.Prefix[p];if(n>0 && n<=token.Length)expected.Add(new(language,p+1,FtsIndex.Key(token[..n])),id,pos,duplicates);}
                });
                totals[col+1]+=sizes[col];
            }
            if(Config.Docsize && (!sizes.SequenceEqual(Sizes(id)) || Sql.One("SELECT 1 FROM "+Table("docsize")+" WHERE "+(Config.Five?"id":"docid")+"=?1",I(id)) is null))throw FtsVarint.Corrupt();
            if(disk is not null)
            {
                if((disk.Documents.GetValueOrDefault(id)?.Count??0)!=(expected.Documents.GetValueOrDefault(id)?.Count??0))mismatch=true;
                foreach(var (key,docs) in expected.Terms)
                    if(!disk.Terms.TryGetValue(key,out var actual) || !actual.TryGetValue(id,out var positions) ||
                        !positions.SequenceEqual(docs[id]))mismatch=true;
                disk.Delete(id);
            }
        }
        // fts5StorageIntegrity checks totals/docsize before comparing the
        // posting checksum, retaining its distinct metadata corruption error.
        if(Config.Five && !Totals().Take(Count+1).SequenceEqual(totals.Take(Count+1)))throw FtsVarint.Corrupt();
        if(Config.Docsize && Sql.One("SELECT count(*) FROM "+Table("docsize"))![0].ToInteger()!=totals[0])throw FtsVarint.Corrupt();
        if(indexError is not null)throw indexError;
        EngineException ContentMismatch()=>Config.Five?new(ResultCode.CorruptVtab,"fts5: checksum mismatch for table \""+Name+"\""):FtsVarint.Corrupt();
        // Both streams are already ordered, including colocated tokens.
        // Any remaining posting belongs to a document absent from content.
        if(mismatch || disk!.Terms.Any(t=>t.Value.Count>0))throw ContentMismatch();
    }
}
