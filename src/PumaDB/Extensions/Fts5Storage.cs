using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed partial class FtsTable
{
    private Dictionary<string,SqlValue>? _settings;
    private long? _origin5;
    private List<Fts5Index.Deletion> _deletes5=[];
    private long _pendingRows5;
    private bool _partial5;
    private long Origin5=>_origin5??=Fts5Index.NextOrigin(Sql,Table);
    private FtsIndex WriteIndex5()
    {
        // New external/contentless rows do not require an existence probe.
        // Operations that need the old content promote through Remove.
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && (_dirty || _version==pager.ImageVersion) && (_partial5 || _writeCacheBytes<=Fts5ReadCache.Budget))return _index;
        // Writes need changed-row tokens/docsize origins and pending terms, not
        // every historical posting. fts5StorageDelete retokenizes owned content.
        // Queries/compaction promote this partial view through Index().
        if(!_dirty){_totals=null;_settings=null;_origin5=null;}
        _=Setting5("version",I(4));_index=new();_partial5=true;_writeCacheBytes=0;
        foreach(var (key,docs) in _pending.Terms)foreach(var (id,positions) in docs)_index.Set(key,id,positions);
        _version=pager.ImageVersion;return _index;
    }
    private void RemoveContentless5(long id,bool removeContent)
    {
        var index=WriteIndex5();var row=Sql.One("SELECT sz,origin FROM "+Table("docsize")+" WHERE id=?1",I(id));if(row is null)return;
        long origin=row[1].ToInteger();if(origin<=0)throw FtsVarint.Corrupt();
        var totals=Totals();int at=0;for(int c=0;c<Count;c++)totals[c+1]=Math.Max(0,totals[c+1]-(long)FtsVarint.Read(row[0].Bytes,ref at,true));if(at!=row[0].ByteLength)throw FtsVarint.Corrupt();if(totals[0]>0)totals[0]--;
        // Pending rows have not acquired a segment yet. Cancelling their term
        // entries avoids a forced flush and is covered by the pending undo log.
        if(origin<Origin5){_deletes5.Add(new(origin,id));_pendingBytes+=16;}else if(_pendingRows5>0)_pendingRows5--;
        if(index.Documents.TryGetValue(id,out var keys))foreach(var key in keys)Pending(key,id,[]);index.Delete(id);
        Sql.Write("DELETE FROM "+Table("docsize")+" WHERE id=?1",I(id));
        if(OwnContent && removeContent)Sql.Write("DELETE FROM "+ContentTable+" WHERE "+IdColumn+"=?1",I(id));_dirty=true;
    }
    private SqlValue Setting5(string name,SqlValue fallback)
    {
        if(_settings is null){_settings=Sql.Read("SELECT k,v FROM "+Table("config")).ToDictionary(r=>r[0].GetText(),r=>r[1],StringComparer.OrdinalIgnoreCase);long version=_settings.GetValueOrDefault("version").ToInteger();if(version is not (4 or 5)){_settings=null;throw FtsConfig.Error("invalid fts5 file format (found "+version+", expected 4 or 5) - run 'rebuild'");}_settingsVersion5=Db.Schemas[Schema].Pager.ImageVersion;}
        return _settings.GetValueOrDefault(name,fallback);
    }
    private void Create5()
    {
        // sqlite3Fts5CreateTable's spelling and order are observable through
        // sqlite_schema as well as through native file interoperability.
        Db.Execute(CreateShadow("data","id INTEGER PRIMARY KEY, block BLOB)")+";"+CreateShadow("idx","segid, term, pgno, PRIMARY KEY(segid, term)) WITHOUT ROWID"));
        if(OwnContent)Db.Execute(CreateShadow("content","id INTEGER PRIMARY KEY"+string.Concat(Enumerable.Range(0,Count).Where(c=>!Config.ContentlessUnindexed || !Config.Indexed[c]).Select(c=>", c"+c))+(Config.Locale?string.Concat(Enumerable.Range(0,Count).Where(c=>Config.Indexed[c]).Select(c=>", l"+c)):"")+")"));
        if(Config.Docsize)Db.Execute(CreateShadow("docsize","id INTEGER PRIMARY KEY, sz BLOB"+(Config.ContentlessDelete?", origin INTEGER":"")+")"));
        Db.Execute(CreateShadow("config","k PRIMARY KEY, v) WITHOUT ROWID"));
        Sql.Write("INSERT INTO "+Table("config")+" VALUES('version',4)");Fts5Index.Initialize(Sql,Table,Config.ContentlessDelete);
    }
    private static int PrefixBytes(ReadOnlySpan<byte> bytes,int characters)
    {int n=0,at=0;while(at<bytes.Length){byte b=bytes[at++];if((b&0xc0)!=0x80 && ++n>characters)return at-1;}return n>=characters?at:0;}
    private long Update5(VirtualTableUpdate update)
    {
        // Maintenance/configuration commands operate on segments, not the
        // ordinary-content write index. Do not eagerly load all postings.
        if(!update.Delete && update.Values![Count].Type!=StorageClass.Null)
        {
            var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
            if(!_dirty && _version!=pager.ImageVersion){_index=null;_partial5=false;_totals=null;_settings=null;_origin5=null;}
            Command5(update.Values[Count].GetText(),update.Values,update.NewRowId);MarkVersion();return 0;
        }
        if(!update.Delete && Config.Content=="" && update.OldRowId is long contentId && update.NewRowId==contentId &&
            Enumerable.Range(0,Count).All(c=>!Config.Indexed[c] || update.Unchanged?[c]==true))
        {
            // fts5ContentlessUpdate permits changes confined to unindexed
            // content. Neither postings, token counts nor origins change.
            if(Config.ContentlessUnindexed)
            {
                var columns=Enumerable.Range(0,Count).Where(c=>!Config.Indexed[c] && update.Unchanged?[c]!=true).ToArray();
                if(columns.Length!=0)
                {
                    var contentValues=columns.Select(c=>update.Values![c]).Append(I(contentId)).ToArray();
                    Sql.Write("UPDATE "+Table("content")+" SET "+string.Join(',',columns.Select((c,i)=>"c"+c+"=?"+(i+1)))+" WHERE id=?"+contentValues.Length,contentValues);
                }
            }
            MarkVersion();return contentId;
        }
        WriteIndex5();
        if(update.Delete){if(Config.Content=="" && !Config.ContentlessDelete)throw FtsConfig.Error("cannot DELETE from contentless fts5 table: "+Name);Remove(update.OldRowId!.Value);FlushIfNeeded();MarkVersion();return 0;}
        var values=update.Values!;
        if(update.OldRowId is not null && Config.Content=="" && !Config.ContentlessDelete)throw FtsConfig.Error("cannot UPDATE contentless fts5 table: "+Name);
        if(update.OldRowId is not null && Config.Content=="" && ( Enumerable.Range(0,Count).Any(c=>Config.Indexed[c] && update.Unchanged?[c]==true)))throw FtsConfig.Error("cannot UPDATE a subset of columns on fts5 contentless-delete table: "+Name);
        // fts5UpdateMethod probes conflicts for inserts and rowid changes.
        // A same-rowid update will read the old document during Remove.
        // Native external/contentless indexes accept repeated rowids. Only an
        // owned content row or contentless-delete tombstone has a uniqueness
        // contract. Avoid a needless docsize lookup for external inserts too.
        long id=update.NewRowId??NewRowid5();bool exists=(Config.Content is null || Config.ContentlessDelete) && update.NewRowId is not null && update.OldRowId!=id && (OwnContent?Sql.One("SELECT id FROM "+Table("content")+" WHERE id=?1",I(id)) is not null:Config.Docsize?Sql.One("SELECT id FROM "+Table("docsize")+" WHERE id=?1",I(id)) is not null:_index!.Documents.ContainsKey(id));
        if(exists && update.OldRowId!=id){if(update.Conflict!=ConflictAction.Replace)throw new EngineException(ResultCode.Constraint,"constraint failed");Remove(id);}
        var normalized=values.Take(Count).ToArray();string?[] locales=new string?[Count];
        for(int c=0;c<Count;c++)
        {
            if(Db.DecodeFtsLocale(values[c],out var text,out var locale)){if(!Config.Locale)throw new EngineException(ResultCode.Mismatch,"fts5_locale() requires locale=1");normalized[c]=text;locales[c]=locale;}
            else if(update.OldRowId is long previous && update.Unchanged?[c]==true)locales[c]=Locale(previous,c);
        }
        if(update.OldRowId is long old)Remove(old);
        if(OwnContent)
        {
            int count=1;for(int c=0;c<Count;c++){if(!Config.ContentlessUnindexed || !Config.Indexed[c])count++;if(Config.Locale && Config.Indexed[c])count++;}
            var row=new SqlValue[count];row[0]=I(id);int at=1;
            for(int c=0;c<Count;c++)if(!Config.ContentlessUnindexed || !Config.Indexed[c])row[at++]=normalized[c];
            if(Config.Locale)for(int c=0;c<Count;c++)if(Config.Indexed[c])row[at++]=locales[c] is { } l?SqlValue.FromText(l):SqlValue.Null;
            Sql.Write(ShadowSql(ShadowOperation.InsertContent),row);
        }
        Add(id,normalized,0,locales);FlushIfNeeded();MarkVersion();return id;
    }
    private long NewRowid5()
    {
        if(!OwnContent && !Config.Docsize)throw new EngineException(ResultCode.Mismatch,"datatype mismatch");
        // fts5StorageNewRowid reserves an external/contentless id with a real
        // docsize INSERT. Add later replaces that row, so both writes count.
        // Use the normal rowid allocator and statement undo for this reservation.
        if(!OwnContent)return Sql.Write("INSERT OR REPLACE INTO "+Table("docsize")+
            (Config.ContentlessDelete?" VALUES(NULL,NULL,NULL)":" VALUES(NULL,NULL)"));
        return Sql.NewRowId(Table("content"),"id");
    }
    private bool _pendingDelete5;
    private List<(FtsKey Key,long Rowid)>? _secureDeletes5;
    private void RecordSecureDeletes5(IEnumerable<FtsKey> keys,long rowid)
    {
        if(!Config.Five || Config.ContentlessDelete || Setting5("secure-delete",I(0)).ToInteger()==0)return;
        _secureDeletes5??=[];
        foreach(var key in keys){_secureDeletes5.Add((key,rowid));_pendingBytes+=32;}
    }
    private void ResetFormat5()
    {
        if(Setting5("version",I(4)).ToInteger()==4)return;
        Sql.Write("INSERT OR REPLACE INTO "+Table("config")+" VALUES('version',4)");_settings!["version"]=I(4);
    }

    private void Sync5()
    {
        if(!_dirty)return;
        _vocabularyRevision5++;
        // sqlite3Fts5StorageSync also preserves the rowid during savepoint flushes.
        long rowid=Db.LastInsertRowId;
        try
        {
            long crisis=Setting5("crisismerge",I(16)).ToInteger();if(crisis<=1)crisis=16;crisis=Math.Min(crisis,1999);long auto=Setting5("automerge",I(4)).ToInteger();if(auto==1)auto=4;
            int pageSize=(int)Setting5("pgsz",I(4050)).ToInteger();
            var pending=_pending;
            if(_secureDeletes5 is {Count:>0} secureDeletes)
            {
                // fts5FlushSecureDelete changes the format only when a delete
                // reaches storage. Savepoint rollback restores pending state.
                if(Setting5("version",I(4)).ToInteger()<5)
                {Sql.Write("INSERT OR REPLACE INTO "+Table("config")+" VALUES('version',5)");_settings!["version"]=I(5);}
                Fts5Index.SecureDelete(Sql,Table,Config,secureDeletes);
                // Keep the undo-owned pending view unchanged. Erased entries
                // require no new tombstone; replacements retain their positions.
                pending=new();
                foreach(var (key,docs) in _pending.Terms)
                    foreach(var (id,positions) in docs)if(positions.Count>0)pending.Set(key,id,positions);
            }
            bool empty=Fts5Index.Flush(Sql,Table,Config,pending,_deletes5,_pendingRows5,(int)auto,(int)Math.Min(crisis,int.MaxValue),pageSize,Setting5("deletemerge",I(10)).ToInteger(),_partial5?null:_index,_pendingDelete5 && _secureDeletes5 is null);
            if(_partial5 && auto>0 && empty && _writeCacheBytes<=Fts5ReadCache.Budget)_partial5=false;
            Sql.Write("INSERT OR REPLACE INTO "+Table("data")+" VALUES(1,?1)",SqlValue.FromBlob(FtsVarint.Numbers(Totals().Take(Count+1),true)));ResetPending();_dirty=false;MarkVersion();_structureVersion5=_version;_settingsVersion5=_version;
        }
        finally { Db.LastInsertRowId=rowid; }
    }
    private void Command5(string command,IReadOnlyList<SqlValue> values,long? rowid)
    {
        command=command.ToLowerInvariant();if(command=="flush"){Sync();return;}
        if(command=="delete")
        {
            if(Config.ContentlessDelete)throw FtsConfig.Error("'delete' may not be used with a contentless_delete=1 table");if(Config.Content is null)throw FtsConfig.Error("'delete' may only be used with a contentless or external content fts5 table");if(rowid is null)return;RemoveExternal5(rowid.Value,values);return;
        }
        if(command=="delete-all")
        {
            _vocabularyRevision5++;
            if(Config.Content is null)throw FtsConfig.Error("'delete-all' may only be used with a contentless or external content fts5 table");ResetPending();_index=new();_partial5=false;_totals=new long[Count+2];if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize"));if(Config.ContentlessUnindexed)Sql.Write("DELETE FROM "+Table("content"));Fts5Index.Reset(Sql,Table,Config.ContentlessDelete);ResetFormat5();_dirty=true;return;
        }
        if(command=="rebuild")
        {
            _vocabularyRevision5++;
            if(Config.Content=="")throw FtsConfig.Error("'rebuild' may not be used with a contentless fts5 table");_index=new();_partial5=false;ResetPending();_totals=new long[Count+2];if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize"));
            // Rebuilding removes secure-delete fragments and restores the
            // base file format, just as fts5StorageRebuild does.
            ResetFormat5();Fts5Index.Reset(Sql,Table,Config.ContentlessDelete);
            foreach(var row in ReadContent("SELECT "+IdColumn+","+string.Join(',',Enumerable.Range(0,Count).Select(ReadColumn))+" FROM "+ContentTable))
            {
                var content=row[1..];string?[] locales=new string?[Count];for(int c=0;c<Count;c++)if(Db.DecodeFtsLocale(content[c],out var text,out string? locale)){content[c]=text;locales[c]=locale;}else locales[c]=Locale(row[0].ToInteger(),c);
                Add(row[0].ToInteger(),content,0,locales);
            }
            Fts5Index.Save(Sql,Table,_index,Config,true);ResetPending();_dirty=true;return;
        }
        if(command=="integrity-check"){CheckIntegrity(values[Count+1].ToInteger()!=0);return;}
        if(command is "optimize" or "merge"){Sync();_vocabularyRevision5++;Fts5Index.Merge(Sql,Table,Config,values[Count+1].ToInteger(),(int)Setting5("usermerge",I(4)).ToInteger(),(int)Setting5("pgsz",I(4050)).ToInteger(),Setting5("deletemerge",I(10)).ToInteger(),command=="optimize");return;}
        var value=values[Count+1];long n=value.ToInteger();bool integer=value.WithNumericType().Type==StorageClass.Integer;
        bool valid=command=="rank" || integer && (command switch{"pgsz"=>n is >=32 and <=65536,"hashsize"=>n>0,"automerge"=>n is >=0 and <=64,"crisismerge"=>n>=0,"usermerge"=>n is >=2 and <=16,"deletemerge"=>true,"secure-delete" or "insttoken"=>n>=0,_=>false});
        if(!valid)throw FtsConfig.Error("SQL logic error");if(command=="rank")_=ParseRank(value.GetText(),true);Sync();Sql.Write("INSERT OR REPLACE INTO "+Table("config")+" VALUES(?1,?2)",SqlValue.FromText(command),value);Fts5Index.ConfigChanged(Sql,Table,Db,Schema,Name);_settings=null;
    }
    internal double Bm25(Cursor cursor,IReadOnlyList<SqlValue> weights)
    {
        if(cursor.Query is null)return 0;
        if(cursor.InverseFrequency is null)
        {
            var totals=Totals();if(totals[0]<=0)throw FtsVarint.Corrupt();cursor.AverageLength=totals.Skip(1).Take(Count).Sum()/(double)totals[0];cursor.InverseFrequency=new double[cursor.Query.Phrases.Count];
            foreach(var phrase in cursor.Query.Phrases){int matches=cursor.PhraseDocumentCount(phrase);double idf=Math.Log((totals[0]-matches+.5)/(matches+.5));cursor.InverseFrequency[phrase.Number]=idf<=0?1e-6:idf;}
        }
        double average=cursor.AverageLength,length=TotalSize(cursor.RowId),score=0;
        var hits=cursor.Hits;
        // fts5Bm25Function accumulates all phrase frequencies in one pass.
        // Reuse cursor-local scratch; weights may differ between calls on the
        // same row, so never cache the weighted result.
        var frequencies=cursor.PhraseFrequency??=new double[cursor.Query.Phrases.Count];Array.Clear(frequencies);
        for(int i=0;i<hits.Count;i++){var hit=hits[i];frequencies[hit.Phrase]+=hit.Column<weights.Count?weights[hit.Column].ToReal():1;}
        foreach(var phrase in cursor.Query.Phrases)
        {
            double idf=cursor.InverseFrequency[phrase.Number];
            double frequency=frequencies[phrase.Number];
            // The native scalar loop fuses both multiply/add pairs. Keeping
            // that rounding and division order also preserves near-tie ranks.
            // Weights may be negative; do not discard their contribution.
            double denominator=Math.FusedMultiplyAdd(1.2,.25+.75*length/average,frequency);
            score=Math.FusedMultiplyAdd(idf,(frequency*2.2)/denominator,score);
        }
        return -score;
    }
    private long TotalSize(long id)
    {
        // xColumnSize(-1): ranking needs a sum, not a long[] and a scalar
        // result row. Keep the retokenizing/no-docsize path unchanged.
        if(Config.Docsize && Sql.Scalar(ShadowSql(ShadowOperation.TotalSize),I(id)) is {} value)
        {
            int at=0;long total=0;for(int i=0;i<Count;i++)total=checked(total+(long)FtsVarint.Read(value.Bytes,ref at,true));
            if(at!=value.ByteLength)throw FtsVarint.Corrupt();return total;
        }
        return Sizes(id).Sum();
    }
    internal IReadOnlyList<FtsHit> DetailedHits(Cursor cursor)
    {
        if(cursor.Query is null || Config.Content=="")return [];
        var index=new FtsIndex();long id=cursor.RowId;
        for(int col=0;col<Count;col++)
        {
            if(!Config.Indexed[col])continue;int column=col,position=-1;
            Tokenizer.Tokenize(cursor.Values[col].Cast(Affinity.Text).Bytes,new(FtsTokenizeFlags.Document,Locale(id,col)),(token,start,end,flags)=>
            {
                if((flags&FtsTokenFlags.Colocated)==0 || position<0)position++;if(token.Length>32768)token=token[..32768];if(token.IsEmpty)return;
                var p=new FtsPosition(column,position);index.Add(new(0,0,FtsIndex.Key(token)),id,p);
                // fts5ExprPopulatePoslists also matches prefix phrases while
                // retokenizing reduced-detail content. The managed evaluator
                // uses configured prefix keys, so provide those in this view.
                for(int prefix=0;prefix<Config.Prefix.Length;prefix++){int n=PrefixBytes(token,Config.Prefix[prefix]);if(n>0)index.Add(new(0,prefix+1,FtsIndex.Key(token[..n])),id,p);}
            });
        }
        return cursor.Query.Evaluate(index).GetValueOrDefault(id)??[];
    }
}
