using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal sealed class FtsModule(bool five):VirtualTableModule
{
    public override bool IsShadowName(string suffix)=>five?suffix.ToLowerInvariant() is "content" or "docsize" or "data" or "idx" or "config":suffix.ToLowerInvariant() is "content" or "segments" or "segdir" or "docsize" or "stat";
    public override VirtualTable Connect(VirtualTableContext context,IReadOnlyList<string> arguments)=>new FtsTable(context,arguments,five,false);
    public override VirtualTable Create(VirtualTableContext context,IReadOnlyList<string> arguments)=>new FtsTable(context,arguments,five,true);
}
internal sealed partial class FtsTable:VirtualTable
{
    internal readonly Database Db;
    internal readonly FtsConfig Config;
    private FtsTokenizer? _tokenizer;
    internal FtsTokenizer Tokenizer=>_tokenizer??=Db.OpenTokenizer(Config.Tokenizer,Config.TokenizerArguments,Config.Five);
    internal readonly ShadowStore Sql;
    private ShadowStore? _externalSql;
    private bool _readingContent;
    private ShadowStore ContentStore=>Config.Content is not null and not ""?
        _externalSql??=new(Db,new(Persistent:true,FromDdl:!Config.Five)):Sql;
    private void BeginContentRead()
    {
        if(_readingContent)throw FtsConfig.Error(Config.Five?"recursively defined fts5 content table":"SQL logic error");
        _readingContent=true;
    }
    private List<SqlValue[]> ReadContent(string sql,params ReadOnlySpan<SqlValue> values)
    {
        if(Config.Content is null)return Sql.Read(sql,values);
        BeginContentRead();try{return ContentStore.Read(sql,values);}finally{_readingContent=false;}
    }
    private SqlValue[]? ReadContentRow(string sql,params ReadOnlySpan<SqlValue> values)
    {
        if(Config.Content is null)return Sql.One(sql,values);
        BeginContentRead();try{return ContentStore.One(sql,values);}finally{_readingContent=false;}
    }
    private SqlValue? ReadContentScalar(string sql,params ReadOnlySpan<SqlValue> values)
    {
        if(Config.Content is null)return Sql.Scalar(sql,values);
        BeginContentRead();try{return ContentStore.Scalar(sql,values);}finally{_readingContent=false;}
    }
    internal readonly string Schema;
    internal string Name;
    private FtsIndex? _index;
    private FtsIndex _pending=new();
    private ulong _version=ulong.MaxValue;
    private ulong _revision;
    private ulong _vocabularyRevision5;
    internal ulong VocabularyRevision5=>_vocabularyRevision5;
    private long[]? _totals;
    private bool _dirty;
    private long _pendingBytes;
    private int _nodeSize4=2048;
    private int _maxPending4=1024*1024;
    private long _leafAdd4;
    private bool _noIncrDoclist4;
    internal bool TestLegacyImage4{get;init;}
    // A complete write view is useful for small fresh tables and compaction,
    // but is never allowed to grow with the entire database indefinitely.
    private long _writeCacheBytes;
    private readonly Dictionary<int,PendingSavepoint> _savepoints=[];
    private readonly List<PendingUndo> _pendingUndo=[];
    private readonly record struct PendingUndo(FtsKey Key,long Id,List<FtsPosition>? Before,int Previous=-1);
    private string? _transactionName;
    private string? _sqlName,_contentSql,_pointSql;
    private readonly Dictionary<string,string> _tableNames=new(StringComparer.Ordinal);
    internal int Count=>Config.Columns.Length;
    private void CheckSqlName(){if(_sqlName==Name)return;_sqlName=Name;_tableNames.Clear();_contentSql=null;_pointSql=null;_shadowSqlText=null;}
    internal string Table(string suffix)
    {CheckSqlName();if(!_tableNames.TryGetValue(suffix,out var name))_tableNames.Add(suffix,name=ShadowStore.Name(Schema,Name+"_"+suffix));return name;}
    private bool OwnContent=>Config.Content is null || Config.ContentlessUnindexed;
    private string ContentTable=>OwnContent?Table("content"):ShadowStore.Name(Schema,Config.Content!);
    private string IdColumn=>Config.Content is null?(Config.Five?"id":"docid"):ShadowStore.Quote(Config.ContentRowId);
    private string StoredColumn(int column)=>OwnContent?Config.ContentlessUnindexed && Config.Indexed[column]?"NULL":ShadowStore.Quote("c"+column+(Config.Five?"":Config.Columns[column])):ShadowStore.Quote(Config.Columns[column]);
    private string ReadColumn(int column)=>Config.Uncompress is null?StoredColumn(column):ShadowStore.Quote(Config.Uncompress)+"("+StoredColumn(column)+")";
    private static SqlValue I(long value)=>SqlValue.FromInteger(value);
    internal FtsTable(VirtualTableContext context,IReadOnlyList<string> arguments,bool five,bool create)
    {
        Db=context.Database;Schema=context.Schema;Name=context.Name;Config=new(five,arguments);Sql=new(Db,new(Persistent:true,NoVirtualTables:true,FromDdl:!five),corruptPreparation:five);
        if(create || !five)_tokenizer=Db.OpenTokenizer(Config.Tokenizer,Config.TokenizerArguments,five);
        try
        {
            if(Config.InferColumns && Config.Content!.Equals(Name,StringComparison.OrdinalIgnoreCase))
                throw new EngineException(ResultCode.Locked,"vtable constructor called recursively: "+Name);
            if(Config.InferColumns){using var statement=Db.Prepare("SELECT * FROM "+ShadowStore.Name(Schema,Config.Content!)).Statement??throw FtsConfig.Error(Db.LastError?.Message??"SQL logic error");Config.Columns=Enumerable.Range(0,statement.ColumnCount).Select(statement.GetColumnName).Where(c=>!c.Equals(Config.Language,StringComparison.OrdinalIgnoreCase)).ToArray();foreach(string name in Config.Unindexed)if(!Config.Columns.Contains(name,StringComparer.OrdinalIgnoreCase))throw FtsConfig.Error("no such column: "+name);Config.Indexed=Config.Columns.Select(c=>!Config.Unindexed.Contains(c,StringComparer.OrdinalIgnoreCase)).ToArray();}
            if(Config.Five)
            {
                if(Name.Equals("rank",StringComparison.OrdinalIgnoreCase))throw FtsConfig.Error("reserved fts5 table name: "+Name);
                foreach(string column in Config.Columns)
                    if(column.Equals("rank",StringComparison.OrdinalIgnoreCase) || column.Equals("rowid",StringComparison.OrdinalIgnoreCase))
                        throw FtsConfig.Error("reserved fts5 column name: "+column);
            }
            if(Config.Columns.Contains(Name,StringComparer.OrdinalIgnoreCase))throw FtsConfig.Error("reserved fts column/table name");
            if(create)
            {
                try{CreateStorage();}
                catch(EngineException error)when(!five && error.Code==ResultCode.Error)
                {throw FtsConfig.Error("vtable constructor failed: "+Name);}
            }
            else if(five)_=Setting5("version",I(4));
        }
        catch{_tokenizer?.Dispose();Sql.Dispose();throw;}
    }
    public override bool ReadOnly=>false;
    internal override bool UsesManagedCallbacks=>false;
    internal override bool ReuseCursor=>true;
    // Keep independent FTS/RTREE reads on their established shared iterator.
    // Nested-loop FTS filters still benefit from execution-private pooling.
    internal override bool ReuseIndependentCursor=>false;
    public override string Declaration=>"CREATE TABLE x("+string.Join(',',Config.Columns.Select(ShadowStore.Quote))+","+ShadowStore.Quote(Name)+" HIDDEN,"+(Config.Five?"rank":"docid")+" HIDDEN"+(!Config.Five?","+ShadowStore.Quote(Config.Language??"__langid")+" HIDDEN":"")+")";
    private void CreateStorage()
    {
        if(Config.Five){Create5();return;}
        if(Config.Content is null)Db.Execute(CreateShadow("content","docid INTEGER PRIMARY KEY"+string.Concat(Enumerable.Range(0,Count).Select(c=>", '"+("c"+c+Config.Columns[c]).Replace("'","''")+"'"))+(Config.Language is null?"":", langid")+")"));
        Db.Execute(CreateShadow("segments","blockid INTEGER PRIMARY KEY, block BLOB)")+";"+CreateShadow("segdir","level INTEGER,idx INTEGER,start_block INTEGER,leaves_end_block INTEGER,end_block INTEGER,root BLOB,PRIMARY KEY(level, idx))"));
        if(Config.Docsize)Db.Execute(CreateShadow("docsize","docid INTEGER PRIMARY KEY, size BLOB)"));
        Db.Execute(CreateShadow("stat","id INTEGER PRIMARY KEY, value BLOB)"));
    }
    private string CreateShadow(string suffix,string declaration)=>"CREATE TABLE "+ShadowStore.Quote(Schema)+".'"+(Name+"_"+suffix).Replace("'","''")+"'("+declaration;
    internal FtsIndex Index()
    {
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && !_partial5 && (_dirty || _version==pager.ImageVersion))return _index;
        _index=Config.Five?Fts5Index.Load(Sql,Table,Config):Fts4Index.Load(Sql,Table,Config.Prefix.Length+1,Config.Descending);
        _writeCacheBytes=long.MaxValue; // A query-owned full view is not admitted as a write cache.
        _reads5=null;
        _partial5=false;
        if(Config.Five){_settings=null;_origin5=null;_=Setting5("version",I(4));}
        if(_dirty){foreach(var deletion in _deletes5)_index.Delete(deletion.Rowid);foreach(var (key,docs) in _pending.Terms)foreach(var (id,positions) in docs)_index.Set(key,id,new(positions));}else _totals=null;
        _version=pager.ImageVersion;return _index;
    }
    internal FtsIndex VocabularyIndex(bool rows)
    {
        if(!rows)return Index();
        // fts5vocab(row) counts encoded positions without reading column
        // names. Retain that behavior on a schema with corrupt column bounds,
        // while col/instance and ordinary query readers validate the bounds.
        var pager=Db.Schemas[Schema].Pager;pager.BeginRead();
        if(_index is not null && !_partial5 && (_dirty || _version==pager.ImageVersion))return _index;
        var result=Fts5Index.Load(Sql,Table,Config,vocabularyRows:true);
        if(_dirty){foreach(var deletion in _deletes5)result.Delete(deletion.Rowid);foreach(var (key,docs) in _pending.Terms)foreach(var (id,positions) in docs)result.Set(key,id,new(positions));}
        return result;
    }
    internal long[] Totals()
    {
        if(_totals is not null)return _totals;var totals=new long[Count+2];if(Config.Five)Sql.FtsDataReads++;var row=Sql.One(Config.Five?"SELECT block FROM "+Table("data")+" WHERE rowid=1":"SELECT value FROM "+Table("stat")+" WHERE id=0");
        if(row is null && Config.Five)throw Fts5Index.CorruptBlob(Table("data"),1);
        if(row is not null)
        {
            // sqlite3Fts5IndexGetAverages reads the row count and nCol totals.
            // Trailing bytes are ignored and disappear on the next write.
            int at=0,limit=Config.Five?Count+1:totals.Length;
            for(int i=0;i<limit && at<row[0].ByteLength;i++)totals[i]=(long)FtsVarint.Read(row[0].Bytes,ref at,Config.Five);
            if(!Config.Five && at!=row[0].ByteLength)throw FtsVarint.Corrupt();
        }
        // A failed read must not leave a successful, zero-filled cache entry.
        return _totals=totals;
    }
    internal SqlValue[]? Content(long id)
    {
        WorkDiagnostics.Count(WorkCounter.FtsContentReads);
        if(Config.Content=="" && !Config.ContentlessUnindexed){if(!Config.Five)throw FtsConfig.Error("SQL logic error");return new SqlValue[Count];}
        CheckSqlName();_contentSql??="SELECT "+string.Join(',',Enumerable.Range(0,Count).Select(ReadColumn))+(Config.Language is null?"":","+(Config.Content is null?"langid":ShadowStore.Quote(Config.Language)))+" FROM "+ContentTable+" WHERE "+IdColumn+"=?1";
        var result=ReadContentRow(_contentSql,I(id));
        if(result is not null && Config.Five && Config.Locale && !OwnContent)for(int c=0;c<Count;c++)if(Db.DecodeFtsLocale(result[c],out var text,out _))result[c]=text;return result;
    }
    private EngineException MissingContent(long id)=>Config.Five && Config.Content!=""?
        new(ResultCode.CorruptVtab,"fts5: missing row "+id+" from content table '"+Schema.Replace("'","''")+"'.'"+(Config.Content??Name+"_content").Replace("'","''")+"'"):
        FtsVarint.Corrupt();
    internal long[] Sizes(long id)
    {
        long[] sizes=new long[Count];
        if(Config.Docsize)
        {
            var row=Sql.One("SELECT "+(Config.Five?"sz":"size")+" FROM "+Table("docsize")+" WHERE "+(Config.Five?"id":"docid")+"=?1",I(id));if(row is not null){int at=0;for(int i=0;i<Count;i++)sizes[i]=(long)FtsVarint.Read(row[0].Bytes,ref at,Config.Five);if(at!=row[0].ByteLength)throw FtsVarint.Corrupt();return sizes;}
        }
        if(Config.Five && Config.Content==""){for(int c=0;c<Count;c++)if(Config.Indexed[c])sizes[c]=-1;return sizes;}
        return SizesFromContent(id,Content(id),sizes);
    }
    private long[] SizesFromContent(long id,SqlValue[]? content,long[]? sizes=null)
    {
        sizes??=new long[Count];if(content is not null)for(int c=0;c<Count;c++){if(!Config.Indexed[c])continue;int col=c;Tokenizer.Tokenize(IndexText(content[c]),new(FtsTokenizeFlags.Auxiliary,Config.Five?Locale(id,c):null),(t,s,e,f)=>{if((f&FtsTokenFlags.Colocated)==0)sizes[col]++;});}return sizes;
    }
    private void Pending(FtsKey key,long id,List<FtsPosition> positions)
    {
        WorkDiagnostics.Count(WorkCounter.PendingPostingBytes,key.Term.Length+positions.Count*8L);
        if(!_pending.Terms.TryGetValue(key,out var docs)){_pending.Terms[key]=docs=[];_pendingBytes+=key.Term.Length+64;}
        docs.TryGetValue(id,out var old);
        if(_savepoints.Count>0)LogPending(key,id,old);
        if(old is not null)_pendingBytes-=old.Count*8;else _pendingBytes+=24;docs[id]=positions;_pendingBytes+=positions.Count*8;
    }
    private void ResetPending()
    {
        // Freeze each checkpoint's original pending state; completed batches
        // must not remain chained in the undo journal. Lists are immutable.
        CapturePendingSavepoints();
        _pending=new();_pendingBytes=0;_origin5=null;_deletes5=[];_secureDeletes5=null;_pendingRows5=0;_pendingDelete5=false;
        // A partial write view has no query cursor borrowing its postings.
        // Reuse its empty containers and keep validated config/totals across
        // commits; discarding it would reload metadata for every inserted row.
        if(_partial5 && _index is not null){_index.Terms.Clear();_index.Documents.Clear();_writeCacheBytes=0;}
    }
    private void FlushPending(){if(Config.Five)Sync5();else Flush4();}
    private void FlushIfNeeded(){if(_pendingBytes>=(Config.Five?Setting5("hashsize",I(1024*1024)).ToInteger():_maxPending4))FlushPending();}
    private void Remove(long id,bool removeContent=true)
    {
        if(Config.ContentlessDelete){RemoveContentless5(id,removeContent);return;}
        if(_partial5 && Config.Content is null){RemoveOwned(id,removeContent);return;}
        var index=Index();SqlValue[]? content=null;bool fetched=false;
        if(!index.Documents.TryGetValue(id,out var keys)){content=Content(id);fetched=true;if(content is null)return;}
        var totals=Totals();long[] sizes;
        // Keep the first read at its original lazy boundary, then share its
        // owned result between existence, token-size and byte-size consumers.
        if(!Config.Docsize && !(Config.Five && Config.Content==""))
        {if(!fetched){content=Content(id);fetched=true;}sizes=SizesFromContent(id,content);}
        else sizes=Sizes(id);
        CheckDeleteTotals5(totals,sizes);
        if(totals[0]>0)totals[0]--;for(int c=0;c<Count;c++)totals[c+1]=Math.Max(0,totals[c+1]-sizes[c]);
        if(!fetched)content=Content(id);if(content is not null)totals[^1]=Math.Max(0,totals[^1]-Enumerable.Range(0,Count).Where(c=>Config.Indexed[c]).Sum(c=>content[c].Cast(Affinity.Text).ByteLength));
        if(keys is not null){RecordSecureDeletes5(keys,id);foreach(var key in keys)Pending(key,id,[]);}index.Delete(id);
        if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize")+" WHERE "+(Config.Five?"id":"docid")+"=?1",I(id));
        if(OwnContent && removeContent)Sql.Write("DELETE FROM "+ContentTable+" WHERE "+IdColumn+"=?1",I(id));_dirty=true;
        if(Config.Five && keys is {Count:>0})_pendingDelete5=true;
        if(!Config.Five)ClearEmptyContent4();
    }
    private void Add(long id,IReadOnlyList<SqlValue> values,int language,string?[]? locales=null)
    {
        // Update/rebuild already loaded the index. Writing owned content changes
        // the pager image too, but does not invalidate these pending postings.
        var index=_index??WriteIndex();var totals=Totals();long[] sizes=new long[Count];long bytes=0;
        for(int column=0;column<Count;column++)
        {
            if(!Config.Indexed[column])continue;bytes+=values[column].Cast(Affinity.Text).ByteLength;int position=-1,col=column;
            Tokenizer.Tokenize(IndexText(values[column]),new(FtsTokenizeFlags.Document,locales?[column],language),(token,start,end,flags)=>
            {
                WorkDiagnostics.Count(WorkCounter.FtsTokens);WorkDiagnostics.Count(WorkCounter.FtsTokenBytes,token.Length);
                if((flags&FtsTokenFlags.Colocated)==0 || Config.Five && position<0){position++;sizes[col]++;}else if(position<0)throw FtsConfig.Error("colocated token must follow a token");
                if(token.IsEmpty)return;if(Config.Five && token.Length>32768)token=token[..32768];var pos=new FtsPosition(Config.Five && Config.Detail=="none"?0:col,Config.Five && Config.Detail!="full"?0:position);bool duplicates=Config.Five && Config.Detail=="full";index.Add(new(language,0,FtsIndex.Key(token)),id,pos,duplicates);
                for(int p=0;p<Config.Prefix.Length;p++){int n=Config.Five?PrefixBytes(token,Config.Prefix[p]):Config.Prefix[p];if(n>0 && token.Length>=n)index.Add(new(language,p+1,FtsIndex.Key(token[..n])),id,pos,duplicates);}
            });
        }
        if(index.Documents.TryGetValue(id,out var keys))foreach(var key in keys)
        {
            // A partial write view removes the old row before tokenizing its
            // replacement. Finished lists are immutable, so pending/undo can
            // share them until flush instead of copying every document term.
            var positions=index.Terms[key][id];Pending(key,id,_partial5?positions:new(positions));
            if(_writeCacheBytes!=long.MaxValue)_writeCacheBytes+=256+key.Term.Length*2L+positions.Capacity*8L;
        }
        totals[0]++;for(int c=0;c<Count;c++)totals[c+1]+=sizes[c];totals[^1]+=bytes;
        if(Config.Docsize)
        {
            var size=SqlValue.FromBlob(FtsVarint.Numbers(sizes,Config.Five));
            if(Config.ContentlessDelete){Sql.Write("INSERT OR REPLACE INTO "+Table("docsize")+" VALUES(?1,?2,?3)",I(id),size,I(Origin5));_pendingRows5++;}
            else Sql.Write("INSERT OR REPLACE INTO "+Table("docsize")+" VALUES(?1,?2)",I(id),size);
        }
        _dirty=true;
    }
    public override long Update(VirtualTableUpdate update)
    {
        if(Config.Five)return Update5(update);
        WriteIndex();
        if(update.Delete){if(Config.Content=="")throw FtsConfig.Error("cannot DELETE from contentless fts4 table");Remove(update.OldRowId!.Value);Db.LastInsertRowId=0;MarkVersion();return 0;}
        var values=update.Values!;
        if(values[Count].Type!=StorageClass.Null){Command(values[Count].GetText(),values);MarkVersion();return 0;}
        if(Config.Content=="" && update.OldRowId is not null)throw FtsConfig.Error("cannot UPDATE contentless fts4 table");
        // fts3InsertData rejects two supplied aliases even when their values
        // agree. External-content tables instead select the docid argument.
        if(Config.Content is null && update.OldRowId is null && update.NewRowId is not null && values[Count+1].Type!=StorageClass.Null)
            throw FtsConfig.Error("SQL logic error");
        var docid=values[Count+1];
        if(docid.Type!=StorageClass.Null)
        {
            // Owned content inserts apply INTEGER PRIMARY KEY affinity;
            // external/contentless indexes require an integer as supplied.
            if(Config.Content is null)docid=docid.ApplyAffinity(Affinity.Numeric);
            if(docid.Type!=StorageClass.Integer)
                throw new EngineException(Config.Content is null?ResultCode.Mismatch:ResultCode.Constraint,
                    Config.Content is null?"datatype mismatch":"constraint failed");
        }
        long? requested=docid.Type==StorageClass.Null?update.NewRowId:docid.ToInteger();
        if(update.OldRowId is not null && update.NewRowId!=update.OldRowId && values[Count+1].ToInteger()==update.OldRowId)requested=update.NewRowId;
        long id=requested??(Config.Content is null?Sql.NewRowId(ContentTable,"docid"):throw new EngineException(ResultCode.Constraint,"constraint failed"));
        // An absent docsize row proves a new external/contentless row. A
        // present one may describe an empty document with no postings, so retain
        // the historical replacement test before attempting removal.
        bool exists=Config.Content is null?Sql.One("SELECT docid FROM "+ContentTable+" WHERE docid=?1",I(id)) is not null:Config.Docsize?Sql.One("SELECT docid FROM "+Table("docsize")+" WHERE docid=?1",I(id)) is not null && Index().Documents.ContainsKey(id):_index!.Documents.ContainsKey(id);
        if(exists && update.OldRowId!=id){if(update.Conflict!=ConflictAction.Replace && Config.Content is null)throw new EngineException(ResultCode.Constraint,"constraint failed");Remove(id);}
        if(update.OldRowId is long old)Remove(old);
        int language=Config.Language is null?0:unchecked((int)values[Count+2].ToInteger());if(language<0)throw new EngineException(ResultCode.Constraint,"constraint failed");
        if(Config.Content is null)
        {
            SqlValue[] row=new SqlValue[Count+1+(Config.Language is null?0:1)];row[0]=I(id);for(int c=0;c<Count;c++)row[c+1]=values[c];if(Config.Language is not null)row[^1]=I(language);
            Sql.Write(ShadowSql(ShadowOperation.InsertContent),row);
        }
        Add(id,values,language);FlushIfNeeded();MarkVersion();
        // fts3UpdateDocTotals replaces stat row 0 before xUpdate returns.
        // Our cached totals flush at Sync, but the observable rowid belongs
        // to this operation. OP_VUpdate replaces it with id only for INSERT.
        Db.LastInsertRowId=0;return id;
    }
    private void MarkVersion()
    {
        ulong next=Db.Schemas[Schema].Pager.ImageVersion;
        // Our own content/docsize writes do not invalidate a validated
        // structure. Preserve that proof across unflushed batch statements;
        // direct shadow edits still have a different pager image on entry.
        if(_structureVersion5!=ulong.MaxValue && _structureVersion5==_version)_structureVersion5=next;
        if(_settingsVersion5==_version)_settingsVersion5=next;
        _version=next;_revision++;_reads5=null;ClearReadCache4();
    }
    private void Command(string command,IReadOnlyList<SqlValue> values)
    {
        command=command.ToLowerInvariant();if(command=="flush"){Flush4();return;}
        if(Db.TestFtsConfiguration && command.StartsWith("nodesize=",StringComparison.Ordinal) && int.TryParse(command[9..],out int nodeSize))
        {if(nodeSize>=24 && nodeSize<=Db.Schemas[Schema].Pager.PageSize-35)_nodeSize4=nodeSize;return;}
        if(Db.TestFtsConfiguration && command.StartsWith("maxpending=",StringComparison.Ordinal) && int.TryParse(command[11..],out int maxPending))
        {
            // Owned interop fixtures may need a larger managed-object budget
            // to keep the same batch that fits SQLite's packed pending hash.
            // The default and all ordinary connections retain the 1-MiB cap.
            if(maxPending>=64 && maxPending<=8*1024*1024)_maxPending4=maxPending;
            return;
        }
        if(Db.TestFtsConfiguration && command.StartsWith("test-no-incr-doclist=",StringComparison.Ordinal) && int.TryParse(command[21..],out int noIncremental))
        {
            // The owned test fixture switches between selective/deferred
            // posting reads and the existing full materialization fallback.
            _noIncrDoclist4=noIncremental!=0;_index=null;_writeCacheBytes=0;ClearReadCache4();return;
        }
        if(command=="integrity-check"){CheckIntegrity(false);return;}
        if(command=="rebuild")
        {
            if(Config.Content=="")throw FtsConfig.Error("cannot rebuild contentless fts table");Flush4();_index=new();ResetPending();_totals=new long[Count+2];
            if(Config.Docsize)Sql.Write("DELETE FROM "+Table("docsize"));
            foreach(var row in ContentStore.Read("SELECT "+IdColumn+","+string.Join(',',Enumerable.Range(0,Count).Select(ReadColumn))+(Config.Language is null?"":","+(Config.Content is null?"langid":ShadowStore.Quote(Config.Language)))+" FROM "+ContentTable))Add(row[0].ToInteger(),row[1..],Config.Language is null?0:(int)row[^1].ToInteger());
            _leafAdd4+=Fts4Index.Save(Sql,Table,_index,Config.Prefix.Length+1,Config.Descending,nodeSize:_nodeSize4);ResetPending();_dirty=true;return;
        }
        if(command=="optimize")
        {
            Flush4();
            // fts3SegmentMerge(FTS3_SEGCURSOR_ALL) returns SQLITE_DONE for a
            // single persisted segment. Group by language/prefix index, not
            // level: one segment at each of two levels still needs merging.
            if(Sql.Scalar("SELECT 1 FROM "+Table("segdir")+" GROUP BY level/1024 HAVING count(*)>1 LIMIT 1") is not null)
                Fts4Index.Optimize(Sql,Table,Config.Prefix.Length+1,Config.Descending,_nodeSize4);
            return;
        }
        if(command.StartsWith("merge=",StringComparison.Ordinal))
        {var args=command[6..].Split(',');if(args.Length is <1 or >2 || !int.TryParse(args[0],out int work) || work<0 || args.Length==2 && (!int.TryParse(args[1],out int minimum) || minimum<2))throw FtsConfig.Error("SQL logic error");int min=args.Length==2?int.Parse(args[1]):8;EnsureLegacyMergeStat4();Flush4();if(work>0)Fts4Index.IncrementalMerge(Sql,Table,Config.Prefix.Length+1,Config.Descending,min,work,_nodeSize4);return;}
        if(command.StartsWith("automerge=",StringComparison.Ordinal) && int.TryParse(command[10..],out int merge) && merge>=0){if(merge==1 || merge>16)merge=8;EnsureLegacyMergeStat4();Sql.Write("INSERT OR REPLACE INTO "+Table("stat")+" VALUES(2,?1)",I(merge));return;}
        throw FtsConfig.Error("SQL logic error");
    }
    private void EnsureLegacyMergeStat4()
    {
        // Only the owned legacy-image adapter enables this boundary. Native
        // fts3DoIncrmerge creates its optional stat shadow on the first command;
        // the fixture must not repair or add it while opening the original bytes.
        if(TestLegacyImage4 && !Db.Schemas[Schema].Catalog.Tables.ContainsKey(Name+"_stat"))
            Db.Execute(CreateShadow("stat","id INTEGER PRIMARY KEY, value BLOB)"));
    }
    public override void Sync()
    {
        if(Config.Five){Sync5();return;}
        long rowid=Db.LastInsertRowId;
        try
        {
            Flush4();
            // fts3SyncMethod separates mandatory 16-way crisis merges from
            // optional incremental work. Small commits never pay to chomp
            // inputs; the native minimum productive budget is 64 leaf pages.
            if(_leafAdd4<=4)return;
            long minimum=Sql.Scalar("SELECT value FROM "+Table("stat")+" WHERE id=2")?.ToInteger()??0;
            if(minimum==0 || minimum==255)return;
            if(minimum==1 || minimum>16)minimum=8;
            if(minimum<2)return;
            long level=Sql.Scalar("SELECT max(level%1024) FROM "+Table("segdir"))?.ToInteger()??0;
            long work=Math.Min(int.MaxValue,_leafAdd4*Math.Clamp(level,0,1023));work=Math.Min(int.MaxValue,work+work/2);
            if(work>64){Fts4Index.IncrementalMerge(Sql,Table,Config.Prefix.Length+1,Config.Descending,(int)minimum,(int)work,_nodeSize4);MarkVersion();}
        }
        finally{Db.LastInsertRowId=rowid;}
    }
    private void Flush4()
    {
        if(!_dirty)return;
        // fts3SyncMethod preserves the application rowid across shadow writes.
        long rowid=Db.LastInsertRowId;
        try
        {
            _leafAdd4+=Fts4Index.Save(Sql,Table,_pending,Config.Prefix.Length+1,Config.Descending,false,nodeSize:_nodeSize4);
            // fts3AllocateSegdirIdx tests the next slot, not the number of
            // siblings. Interrupted/edited directories can contain gaps.
            if(Sql.One("SELECT max(idx) FROM "+Table("segdir"))![0].ToInteger()>=16)
                _leafAdd4+=Fts4Index.AutoCompact(Sql,Table,Config.Prefix.Length+1,Config.Descending,17,_nodeSize4);
            // Native updates doctotal inside xUpdate, before the outer DML
            // publishes changes(). Deferring this metadata write must not
            // replace that count at COMMIT, particularly for tokenless input.
            long changes=Db.Changes;
            try{Sql.Write("INSERT OR REPLACE INTO "+Table("stat")+" VALUES(0,?1)",SqlValue.FromBlob(FtsVarint.Numbers(Totals())));}
            finally{Db.Changes=changes;}
            ResetPending();_dirty=false;MarkVersion();
        }
        finally { Db.LastInsertRowId=rowid; }
    }
    private void Clear(bool savepoints=true){if(savepoints){_savepoints.Clear();ClearPendingUndo();}ResetPending();_index=null;_reads5=null;ClearReadCache4();_partial5=false;_totals=null;_settings=null;_dirty=false;_version=ulong.MaxValue;_structureVersion5=ulong.MaxValue;_revision++;_vocabularyRevision5++;}
    public override void Begin(){_transactionName=Name;_leafAdd4=0;}
    public override void Rollback(){if(_transactionName is not null && Name!=_transactionName){Sql.Dispose();Name=_transactionName;}_transactionName=null;Clear();}
    public override void Commit(){_transactionName=null;_savepoints.Clear();ClearPendingUndo();}
    public override void Savepoint(int id)
    {
        // Both native modules publish pending terms at an explicit savepoint.
        // FTS4 does this through INSERT ... VALUES('flush'), whose successful
        // OP_VUpdate sets last_insert_rowid to zero. Internal statement undo
        // keeps its in-memory checkpoint and does not flush every row.
        if(Db.ActiveWriteScope is null or {FlushVirtualSavepoint:true})
        {
            if(Config.Five)Sync5();
            else if(_pending.Terms.Count!=0){Flush4();Db.LastInsertRowId=0;}
        }
        _savepoints[id]=new(_pendingUndo.Count,_totals?.ToArray(),_dirty,Name,_deletes5,_deletes5.Count,_pendingRows5,_pending.Terms.Count==0,_pendingDelete5,_secureDeletes5);
    }
    public override void RollbackTo(int id)
    {
        _index=null;_reads5=null;ClearReadCache4();_partial5=false;_settings=null;_origin5=null;_version=ulong.MaxValue;_structureVersion5=ulong.MaxValue;_revision++;_vocabularyRevision5++;
        if(_savepoints.TryGetValue(id,out var saved))
        {
            if(Name!=saved.Name){Sql.Dispose();Name=saved.Name;}
            if(saved.Snapshot is not null)_pending=CopyPending(saved.Snapshot);
            else for(int i=_pendingUndo.Count-1;i>=saved.Undo;i--)
            {
                RestorePending(_pending,_pendingUndo[i]);
            }
            if(saved.Snapshot is not null)ClearPendingUndo();else{_pendingUndo.RemoveRange(saved.Undo,_pendingUndo.Count-saved.Undo);if(_pendingLast is not null)ReindexPendingUndo();}
            _totals=saved.Totals?.ToArray();_dirty=saved.Dirty;
            _deletes5=saved.Deletes;_deletes5.RemoveRange(saved.DeleteCount,_deletes5.Count-saved.DeleteCount);_pendingRows5=saved.PendingRows;_pendingDelete5=saved.PendingDelete;
            _secureDeletes5=saved.SecureDeletes;
            _secureDeletes5?.RemoveRange(saved.SecureDeleteCount,_secureDeletes5.Count-saved.SecureDeleteCount);
        }
        else{_pending=new();ClearPendingUndo();_totals=null;_dirty=false;_deletes5=[];_secureDeletes5=null;_pendingRows5=0;_pendingDelete5=false;}
        _pendingBytes=_pending.Terms.Sum(p=>(long)p.Key.Term.Length+64+p.Value.Sum(d=>24L+8L*d.Value.Count))+_deletes5.Count*16L+(_secureDeletes5?.Count??0)*32L;
        foreach(int key in _savepoints.Keys.Where(k=>k>id).ToArray())_savepoints.Remove(key);
    }
    public override void Release(int id)=>ReleasePending(id);
    public override void Rename(string name)
    {
        FlushPending();Sql.Dispose();
        try{foreach(string suffix in Suffixes())Db.Execute("ALTER TABLE "+Table(suffix)+" RENAME TO "+ShadowStore.Quote(name+"_"+suffix));}
        catch(EngineException error)when(!Config.Five && error.Code==ResultCode.Error)
        {throw FtsConfig.Error("SQL logic error");}
        Name=name;Clear(false);
    }
    public override void Destroy()
    {
        // Native DROP opens a statement savepoint. FTS4's pending-term flush
        // is then immediately discarded with the shadows. Preserve its rowid
        // effect without writing an index that this operation will delete.
        bool pendingFlush=!Config.Five && _pending.Terms.Count!=0;
        Sql.Dispose();foreach(string suffix in Suffixes())Db.Execute("DROP TABLE "+Table(suffix));Clear();
        if(pendingFlush)Db.LastInsertRowId=0;
    }
    private IEnumerable<string> Suffixes(){if(OwnContent)yield return "content";yield return Config.Five?"data":"segments";yield return Config.Five?"idx":"segdir";if(Config.Docsize)yield return "docsize";yield return Config.Five?"config":"stat";}
    public override void Dispose(){Sql.Dispose();_externalSql?.Dispose();_tokenizer?.Dispose();Clear();}
    public override IEnumerable<string> IntegrityCheck(bool quick)
    {
        try{CheckIntegrity(!Config.Five);return [];}
        catch(EngineException error)when(((int)error.Code&255)==(int)ResultCode.Corrupt){return [Config.Five && error.Message.StartsWith("fts5:",StringComparison.Ordinal)?error.Message:"malformed inverted index for FTS"+(Config.Five?"5":"4")+" table "+Schema+"."+Name];}
        catch(EngineException error)when(Config.Five && error.Code==ResultCode.Error){throw FtsConfig.Error("SQL logic error");}
        catch(EngineException error)when(!Config.Five && error.Code==ResultCode.Error)
        {return ["unable to validate the inverted index for FTS4 table "+Schema+"."+Name+": SQL logic error"];}
    }
    public override void BestIndex(VirtualIndexInfo info)
    {
        List<string> selected=[];int arg=0;bool match=false,unique=false,hasRank=false,extraRankMatch=false;
        foreach(var c in info.Constraints)
        {
            if(Config.Five && c.Operator==VirtualConstraintOperator.Match && c.Column<0)
                throw new EngineException(ResultCode.Constraint,"unusable MATCH constraint");
            // A MATCH term is implemented by xFilter, never by a residual
            // scalar function. Reject loop orders whose RHS is unavailable,
            // as fts5BestIndexMethod/fts3BestIndexMethod do.
            if(Config.Five && !c.Usable && c.Operator==VirtualConstraintOperator.Match && c.Column>=0 && c.Column<=Count)
                throw new EngineException(ResultCode.Constraint,"unusable MATCH constraint");
            if(!c.Usable || c.IsIn)continue;
            if(Config.Five && c.Column>=0 && c.Column<Count &&
                c.Operator is VirtualConstraintOperator.Like or VirtualConstraintOperator.Glob &&
                Tokenizer is BuiltinFtsTokenizer tokenizer && tokenizer.SupportsPattern(c.Operator==VirtualConstraintOperator.Glob))
            {
                // Trigrams prove only a superset. The SQL LIKE/GLOB residual
                // must still check wildcards, case and the complete string.
                c.ArgumentIndex=++arg;selected.Add(c.Column+":"+(int)c.Operator);match=true;continue;
            }
            if(!Config.Five && c.Column==Count+2 && c.Operator!=VirtualConstraintOperator.Equal)continue;
            bool query=c.Operator==VirtualConstraintOperator.Match && c.Column>=0 && c.Column<=Count || Config.Five && c.Column==Count && c.Operator==VirtualConstraintOperator.Equal;
            // fts3BestIndexMethod consumes only one MATCH constraint. Any
            // additional one remains a scalar error if a row reaches it.
            if(!Config.Five && query && match)continue;
            bool rank=Config.Five && c.Column==Count+1 && c.Operator is VirtualConstraintOperator.Match or VirtualConstraintOperator.Equal;
            if(rank){if(hasRank){extraRankMatch|=c.Operator==VirtualConstraintOperator.Match;continue;}hasRank=true;}
            if(query || rank || (c.Column<0 || !Config.Five && c.Column==Count+1 || !Config.Five && c.Column==Count+2) && c.Operator is VirtualConstraintOperator.Equal or VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.LessThan or VirtualConstraintOperator.LessOrEqual)
            {c.ArgumentIndex=++arg;c.Omit=true;selected.Add(c.Column+":"+(int)(query?VirtualConstraintOperator.Match:c.Operator));match|=query;unique|=(c.Column<0 || !Config.Five && c.Column==Count+1) && c.Operator==VirtualConstraintOperator.Equal;}
        }
        // fts3BestIndex marks both rowid/docid lookup as unique, but MATCH
        // selects the posting strategy and therefore needs statement undo.
        if(!Config.Five && match)unique=false;
        bool desc=info.OrderBy.Count==1 && info.OrderBy[0].Descending;
        info.OrderByConsumed=info.OrderBy.Count==1 && (info.OrderBy[0].Column<0 || !Config.Five && info.OrderBy[0].Column==Count+1);info.IndexNumber=desc && info.OrderByConsumed || !Config.Five && Config.Descending && !info.OrderByConsumed?1:0;info.IndexString=string.Join(',',selected);info.Unique=unique;info.EstimatedCost=unique?1:match?100:1e6;info.EstimatedRows=unique?1:match?100:100000;
        // Rank ordering already needs complete phrase statistics. Avoid
        // opening independent cold streams before that materialized read.
        if(Config.Five && info.OrderBy.Any(o=>o.Column==Count+1))info.IndexNumber|=2;
        if(Config.Five && (info.OrderByConsumed || info.Constraints.Any(c=>c.Usable && c.Operator==VirtualConstraintOperator.Limit)))info.IndexNumber|=4;
        if(extraRankMatch)info.IndexNumber|=8;
    }
    public override VirtualTableCursor Open()=>new Cursor(this);
    internal sealed class Cursor(FtsTable table):ReusableVirtualTableCursor
    {
        private readonly long _cursorId=table.Config.Five?++table.Db.FtsCursorSequence:0;
        private long? _special;
        internal readonly Dictionary<object,(object Value,Action<object>? Destroy)> AuxData=[];
        internal double[]? InverseFrequency;
        internal double[]? PhraseFrequency;
        internal double AverageLength;
        internal string? RankSpec;
        internal (string Name,SqlValue[] Args)? RankFunction;
        private IReadOnlyList<FtsHit>? _detailedHits;
        private SortedDictionary<long,List<FtsPosition>>? _simpleDocuments;
        private Fts5PackedPosting? _packedDocuments;
        private Fts5PostingStream? _stream;
        private FtsQuery.StreamCursor? _expressionStream;
        private FtsPhrase? _simplePhrase;
        internal FtsQuery? Query;
        private FtsIndex? _searchIndex;
        private FtsIndex? _instanceIndex;
        internal FtsIndex SearchIndex=>_searchIndex??=table.QueryIndex(Query!);
        internal FtsIndex InstanceIndex=>_instanceIndex??=table.QueryIndex(Query!,true);
        internal int PhraseDocumentCount(FtsPhrase phrase)
        {
            if(_packedDocuments is null || !ReferenceEquals(phrase,_simplePhrase))return FtsQuery.CountMatches(phrase,SearchIndex,0);
            if(phrase.Columns is null && !phrase.Initial)return _packedDocuments.Rowids.Length;
            int count=0;for(int i=0;i<_packedDocuments.Rowids.Length;i++)if(_packedDocuments.Matches(i,phrase))count++;return count;
        }
        private Dictionary<long,List<FtsHit>>? Matches;
        private long[] _rows=[];
        private int _at,_end,_step=1;
        // Packed and streaming row sources are mutually exclusive. Reuse the
        // same predicate flag so proving an unrestricted stream adds no state.
        private bool _filterRows;
        private int _language;
        private bool _matching;
        private bool _descending;
        internal bool ExtraRankMatch;
        private ulong _revision;
        private List<(int Column,VirtualConstraintOperator Op,SqlValue Value)> _constraints=[];
        private string? _constraintPlan;
        private (int Column,VirtualConstraintOperator Op)[] _constraintLayout=[];
        private SqlValue[]? _content;
        internal FtsTable Table=>table;
        public override bool Eof=>_stream is not null?_stream.Eof:_expressionStream is not null?_expressionStream.Eof:_at==_end;
        public override long RowId=>_stream is not null?_stream.Rowid:_expressionStream is not null?_expressionStream.Rowid:_rows[_at];
        private bool SimplePosition(FtsPosition p)=>(_simplePhrase!.Columns is null || _simplePhrase.Columns.Contains(p.Column)) && (!_simplePhrase.Initial || p.Position==0);
        private IReadOnlyList<FtsHit> SimpleHits()
        {
            if(_stream is not null){List<FtsHit> current=[];foreach(var p in _stream.Positions)if(SimplePosition(p))current.Add(new(_simplePhrase!.Number,p.Column,p.Position,1));return current;}
            if(_packedDocuments is null)return _simpleDocuments![RowId].Where(SimplePosition).Select(p=>new FtsHit(_simplePhrase!.Number,p.Column,p.Position,1)).ToArray();
            List<FtsHit> hits=[];foreach(var p in _packedDocuments.RowPositions(_at))if(SimplePosition(p))hits.Add(new(_simplePhrase!.Number,p.Column,p.Position,1));return hits;
        }
        private IReadOnlyList<FtsHit> IndexHits=>_simplePhrase is not null?SimpleHits():_expressionStream is not null?_expressionStream.Hits:Matches?.GetValueOrDefault(RowId)??[];
        internal IReadOnlyList<FtsHit> Hits=>_detailedHits??=table.Config.Five && table.Config.Detail!="full"?table.DetailedHits(this):IndexHits;
        internal IReadOnlyList<FtsHit> ColumnHits=>table.Config.Detail=="column"?IndexHits:Hits;
        // fts3CursorSeek allows an absent external row: the statement has no
        // data, so xColumn returns NULL. Missing owned content remains corrupt.
        internal SqlValue[] Values=>_content??=table.Content(RowId)??
            (!table.Config.Five && table.Config.Content is not null?new SqlValue[table.Count]:throw table.MissingContent(RowId));
        internal Cursor OpenPhrase(int phrase)
        {
            // xQueryPhrase uses a separate ascending cursor containing just
            // the selected, already-tokenized phrase (numbered zero).
            var cursor=new Cursor(table){Query=Query!.SinglePhrase(phrase),_matching=true,_revision=table._revision};
            try
            {
                cursor._stream=table.TryStream5(cursor.Query,false);
                if(cursor._stream is not null)
                {
                    cursor.Query.TrySimpleKey(0,out cursor._simplePhrase,out _);
                    cursor._filterRows=cursor.NeedsStreamFilter(cursor._simplePhrase);
                    if(cursor._filterRows)cursor.FilterStream();
                }
                else
                {
                    cursor.Matches=cursor.Query.Evaluate(cursor.SearchIndex);
                    cursor._rows=cursor.Matches.Keys.Order().ToArray();cursor._end=cursor._rows.Length;
                }
                return cursor;
            }
            catch{cursor.Reset();throw;}
        }
        internal override void FilterValues(int indexNumber,string? indexString,ReadOnlySpan<SqlValue> arguments)
        {
            Reset();ExtraRankMatch=(indexNumber&8)!=0;int language=0;var constraints=_constraints;_descending=(indexNumber&1)!=0;
            if(_constraintPlan!=indexString)
            {
                _constraintPlan=indexString;_constraintLayout=[];
                if(!string.IsNullOrEmpty(indexString))
                {
                    var plan=indexString.AsSpan();_constraintLayout=new (int,VirtualConstraintOperator)[arguments.Length];int i=0;
                    foreach(var range in plan.Split(',')){var part=plan[range];int colon=part.IndexOf(':');_constraintLayout[i++]=(int.Parse(part[..colon]),(VirtualConstraintOperator)int.Parse(part[(colon+1)..]));}
                }
            }
            for(int i=0;i<_constraintLayout.Length;i++){var c=_constraintLayout[i];constraints.Add((c.Column,c.Op,arguments[i]));}
            foreach(var c in constraints)if(c.Column==table.Count+2 && c.Op==VirtualConstraintOperator.Equal)language=(int)c.Value.ToInteger();
            _language=language;_matching=false;
            Dictionary<long,List<FtsHit>>? matched=null;
            if(table.Config.Five)foreach(var c in constraints)if(c.Column==table.Count+1)RankSpec=c.Value.GetText();
            foreach(var c in constraints)
            {
                if(table.Config.Five && c.Op is VirtualConstraintOperator.Like or VirtualConstraintOperator.Glob)
                {
                    var pattern=FtsQuery.Pattern(c.Value.GetText(),table.Config,table.Tokenizer,c.Column,c.Op==VirtualConstraintOperator.Glob);
                    if(pattern is not null){if(Query is null)Query=pattern;else Query.And(pattern);}
                    continue;
                }
                if(c.Op!=VirtualConstraintOperator.Match || c.Column>table.Count)continue;
                table.Db.DecodeFtsLocale(c.Value,out var queryText,out string? locale);
                string text=queryText.Type==StorageClass.Null?"":queryText.GetText();
                // MATCH tokenizers receive the original bytes. Preserve invalid
                // UTF-8 in the uncommon replacement-character path instead of
                // silently changing token identity through a Unicode roundtrip.
                bool byteText=text.Contains('\ufffd') && (queryText.Type==StorageClass.Blob || queryText.Encoding is 0 or PumaDB.Values.TextEncoding.Utf8) && !System.Text.Unicode.Utf8.IsValid(queryText.Bytes);
                if(byteText)text=System.Text.Encoding.Latin1.GetString(queryText.Bytes);
                if(table.Config.Five && c.Column==table.Count && text.StartsWith('*'))
                {
                    // fts5SpecialMatch exposes actual index reads and an
                    // opaque cursor identity, without opening a posting scan.
                    var command=text.AsSpan(1).TrimStart(' ');int end=command.IndexOf(' ');if(end>=0)command=command[..end];
                    _special=command.Equals("reads",StringComparison.OrdinalIgnoreCase)?table.Sql.FtsDataReads:
                        command.Equals("id",StringComparison.OrdinalIgnoreCase)?_cursorId:throw FtsConfig.Error("unknown special query: "+command.ToString());
                    _rows=[0];_at=0;_end=1;return;
                }
                var query=new FtsQuery(text,table.Config,table.Tokenizer,c.Column<table.Count?c.Column:-1,locale,language,byteText);
                if(Query is null)Query=query;else Query.And(query);
            }
            if(Query is null && table.Config.Five)table.ValidateStructure5();
            if(Query is null && TryPointLookup(constraints,language)){_revision=table._revision;return;}
            if(Query is not null && (indexNumber&2)==0 && (_stream=table.TryStream5(Query,_descending)) is not null)
            {Query.TrySimpleKey(language,out _simplePhrase,out _);_filterRows=NeedsStreamFilter(_simplePhrase);_matching=true;_revision=table._revision;if(_filterRows)FilterStream();return;}
            if(Query is not null && (indexNumber&2)==0 && (_expressionStream=table.TryExpressionStream5(Query,_descending,(indexNumber&4)!=0)) is not null)
            {_filterRows=NeedsStreamFilter(null);_matching=true;_revision=table._revision;if(_filterRows)FilterExpressionStream();return;}
            var index=_searchIndex=Query is not null?table.CursorIndex(Query,out _packedDocuments):null;
            bool simple=Query is not null && (_packedDocuments is not null?Query.TrySimpleKey(language,out _simplePhrase,out _):Query.TrySimple(index!,language,out _simplePhrase,out _simpleDocuments));
            _matching=Query is not null;
            if(simple && _packedDocuments is not null){UsePackedRows();_revision=table._revision;return;}
            if(Query is not null && !simple)matched=Query.Evaluate(index!,language);
            IEnumerable<long> rows;
            if(simple)
            {
                if(!table.Config.Five && _simplePhrase!.Columns is null && !_simplePhrase.Initial)
                {Query!.TrySimpleKey(language,out _,out var key);rows=table.SimpleRows4(key,_simpleDocuments);}
                else rows=_packedDocuments is not null?_simplePhrase!.Columns is null && !_simplePhrase.Initial?_packedDocuments.Rowids:_packedDocuments.MatchingRows(_simplePhrase):_simpleDocuments is null?[]:_simplePhrase!.Columns is null && !_simplePhrase.Initial?_simpleDocuments.Keys:_simpleDocuments.Where(p=>p.Value.Any(SimplePosition)).Select(p=>p.Key);
            }
            else if(matched is not null){Matches=matched;rows=matched.Keys;}
            else
            {
                bool contentless=table.Config.Content=="";
                if(contentless && (!table.Config.Five || !table.Config.Docsize))throw FtsConfig.Error(table.Config.Five?table.Name+": table does not support scanning":"contentless queries require MATCH");
                string column=contentless?"id":table.IdColumn,source=contentless?table.Table("docsize"):table.ContentTable;
                List<SqlValue> parameters=[];List<string> where=[];
                // fts3Filter/FTS5_STMT_LOOKUP use the content B-tree for rowid
                // seeks. Do not materialize every document ID or load postings.
                if(contentless || table.OwnContent || table.Config.ContentRowId.Equals("rowid",StringComparison.OrdinalIgnoreCase))
                    foreach(var c in constraints)if(c.Column<0 || !table.Config.Five && c.Column==table.Count+1)
                    {
                        string? op=c.Op switch{VirtualConstraintOperator.Equal=>"=",VirtualConstraintOperator.GreaterThan=>">",VirtualConstraintOperator.GreaterOrEqual=>">=",VirtualConstraintOperator.LessThan=>"<",VirtualConstraintOperator.LessOrEqual=>"<=",_=>null};
                        if(op is null)continue;parameters.Add(c.Value);where.Add(column+op+"?"+parameters.Count);
                    }
                // fts3Filter prepares its full content expression even if
                // there are no rows. A missing external column must fail at
                // this boundary, not only when xColumn eventually seeks it.
                string projection=!table.Config.Five && table.Config.Content is not null?
                    column+","+string.Join(',',Enumerable.Range(0,table.Count).Select(table.ReadColumn)):column;
                string sql="SELECT "+projection+" FROM "+source+(where.Count==0?"":" WHERE "+string.Join(" AND ",where));
                rows=(contentless?table.Sql.Read(sql,parameters.ToArray()):table.ReadContent(sql,parameters.ToArray())).Select(r=>r[0].ToInteger());
            }
            foreach(var c in constraints)if(c.Column<0 || !table.Config.Five && c.Column==table.Count+1)rows=rows.Where(id=>Compare(id,c.Value,c.Op));
            if(!_matching && constraints.Any(c=>c.Column==table.Count+2))rows=table.Config.Language is null?language==0?rows:[]:rows.Where(id=>table.Content(id)?[^1].ToInteger()==language);
            _rows=_descending?rows.OrderDescending().ToArray():simple?rows as long[]??rows.ToArray():rows.Order().ToArray();_at=0;_end=_rows.Length;_revision=table._revision;
        }
        private bool TryPointLookup(List<(int Column,VirtualConstraintOperator Op,SqlValue Value)> constraints,int language)
        {
            // fts3FilterMethod(FTS3_DOCID_SEARCH) / FTS5_STMT_LOOKUP: one
            // content B-tree probe, with no ID list, LINQ filters or sorting.
            // Content remains lazy, including its authorization and decoding.
            bool contentless=table.Config.Content=="";
            if(contentless && (!table.Config.Five || !table.Config.Docsize))return false;
            if(!contentless && !table.OwnContent && !table.Config.ContentRowId.Equals("rowid",StringComparison.OrdinalIgnoreCase))return false;
            foreach(var c in constraints)
            {
                if(c.Op!=VirtualConstraintOperator.Equal || !(c.Column<0 || !table.Config.Five && c.Column==table.Count+1))continue;
                var value=c.Value.ApplyAffinity(Affinity.Integer);
                if(value.Type!=StorageClass.Integer)return false;
                long id=value.Integer;
                foreach(var bound in constraints)if((bound.Column<0 || !table.Config.Five && bound.Column==table.Count+1) && !Compare(id,bound.Value,bound.Op))return true;
                table.CheckSqlName();
                table._pointSql??="SELECT "+(contentless?"id":table.IdColumn)+" FROM "+(contentless?table.Table("docsize"):table.ContentTable)+" WHERE "+(contentless?"id":table.IdColumn)+"=?1";
                if((contentless?table.Sql.Scalar(table._pointSql,I(id)):table.ReadContentScalar(table._pointSql,I(id))) is null)return true;
                foreach(var bound in constraints)if(bound.Column==table.Count+2)
                {
                    if(table.Config.Language is null){if(language!=0)return true;}
                    else{_content=table.Content(id);if(_content?[^1].ToInteger()!=language)return true;}
                }
                _rows=[id];_end=1;return true;
            }
            return false;
        }
        private void UsePackedRows(long? previous=null)
        {
            // fts5CursorFirst/fts5ExprFirst retain direction and bounds instead
            // of sorting a result set. Borrow immutable ascending cached keys;
            // LIMIT must not copy or visit every row in a completed-term cache.
            var packed=_packedDocuments!;_rows=packed.Rowids;int first=0,last=_rows.Length;
            foreach(var c in _constraints)if(c.Column<0)
            {
                var value=c.Value.ApplyAffinity(Affinity.Integer);
                if(value.Type==StorageClass.Null){last=first;break;}
                if(c.Op is VirtualConstraintOperator.Equal or VirtualConstraintOperator.GreaterOrEqual or VirtualConstraintOperator.GreaterThan)
                    first=Math.Max(first,packed.Bound(value,c.Op==VirtualConstraintOperator.GreaterThan));
                if(c.Op is VirtualConstraintOperator.Equal or VirtualConstraintOperator.LessOrEqual or VirtualConstraintOperator.LessThan)
                    last=Math.Min(last,packed.Bound(value,c.Op!=VirtualConstraintOperator.LessThan));
            }
            if(previous is long id)
            {
                if(_descending)last=Math.Min(last,packed.Bound(I(id),false));
                else first=Math.Max(first,packed.Bound(I(id),true));
            }
            if(first>last)last=first;
            _step=_descending?-1:1;_at=_descending?last-1:first;_end=_descending?first-1:last;
            _filterRows=_simplePhrase!.Columns is not null || _simplePhrase.Initial;
            if(_filterRows)FilterPackedRows();
        }
        private void FilterPackedRows()
        {
            while(_at!=_end && !_packedDocuments!.Matches(_at,_simplePhrase!)){_at+=_step;table.Db.Tick();}
        }
        private static bool Compare(long id,SqlValue value,VirtualConstraintOperator op)
        {
            if(value.Type==StorageClass.Null)return false;
            // Native rowid bounds are integers in the common filter loop.
            // Keep REAL, numeric TEXT and storage-class ordering on the exact
            // SQL comparator, without reconstructing a SqlValue per integer.
            int c=value.Type==StorageClass.Integer?id.CompareTo(value.Integer):SqlValue.Compare(I(id),value.ApplyAffinity(Affinity.Integer));
            return op switch{VirtualConstraintOperator.Equal=>c==0,VirtualConstraintOperator.GreaterThan=>c>0,VirtualConstraintOperator.GreaterOrEqual=>c>=0,VirtualConstraintOperator.LessThan=>c<0,VirtualConstraintOperator.LessOrEqual=>c<=0,_=>true};
        }
        private bool NeedsStreamFilter(FtsPhrase? phrase)
        {
            // fts5FilterMethod establishes rowid bounds once, before Next.
            // Expression streams already align their own terms/positions. A
            // simple unrestricted term likewise needs no repeated constraint
            // walk; column/initial-position predicates retain the full filter.
            if(phrase is {Initial:true} || phrase?.Columns is not null)return true;
            foreach(var constraint in _constraints)if(constraint.Column<0)return true;
            return false;
        }
        private void FilterStream()
        {
            while(!_stream!.Eof)
            {
                bool matches=true,seek=false;
                foreach(var c in _constraints)if(c.Column<0 && !Compare(_stream.Rowid,c.Value,c.Op))
                {
                    // Monotone bounds stop at the far endpoint; integer bounds
                    // use the doclist index instead of decoding preceding rows.
                    if(c.Value.Type==StorageClass.Null || (_descending?c.Op is VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.GreaterOrEqual:c.Op is VirtualConstraintOperator.LessThan or VirtualConstraintOperator.LessOrEqual) ||
                        c.Op==VirtualConstraintOperator.Equal && Compare(_stream.Rowid,c.Value,_descending?VirtualConstraintOperator.LessThan:VirtualConstraintOperator.GreaterThan))
                    {_stream.Stop();return;}
                    var value=c.Value.ApplyAffinity(Affinity.Integer);
                    if(value.Type==StorageClass.Integer)
                    {
                        long bound=value.Integer;
                        if(c.Op==VirtualConstraintOperator.GreaterThan){if(bound==long.MaxValue){_stream.Stop();return;}bound++;}
                        if(c.Op==VirtualConstraintOperator.LessThan){if(bound==long.MinValue){_stream.Stop();return;}bound--;}
                        _stream.Seek(bound);seek=true;break;
                    }
                    matches=false;
                }
                if(seek){table.Db.Tick();continue;}
                if(matches && _stream.Matches(_simplePhrase!))return;
                if(matches)_stream.Next();else _stream.Skip();table.Db.Tick();
            }
        }
        public override SqlValue Column(int ordinal)=>_special is long special?ordinal==table.Count?I(special):SqlValue.Null:ordinal<table.Count?Values[ordinal]:ordinal==table.Count?SqlValue.FromObject(this):ordinal==table.Count+1?table.Config.Five?Query is null?SqlValue.Null:table.Rank(this):I(RowId):_matching?I(_language):table.Config.Language is null?I(0):Values.Length>table.Count?Values[^1]:I(0);
        private void FilterExpressionStream()
        {
            var stream=_expressionStream!;
            while(!stream.Eof)
            {
                bool matches=true,seek=false;
                foreach(var c in _constraints)if(c.Column<0 && !Compare(stream.Rowid,c.Value,c.Op))
                {
                    if(c.Value.Type==StorageClass.Null || (_descending?c.Op is VirtualConstraintOperator.GreaterThan or VirtualConstraintOperator.GreaterOrEqual:c.Op is VirtualConstraintOperator.LessThan or VirtualConstraintOperator.LessOrEqual) ||
                        c.Op==VirtualConstraintOperator.Equal && Compare(stream.Rowid,c.Value,_descending?VirtualConstraintOperator.LessThan:VirtualConstraintOperator.GreaterThan))
                    {stream.Stop();return;}
                    var value=c.Value.ApplyAffinity(Affinity.Integer);
                    if(value.Type==StorageClass.Integer)
                    {
                        long bound=value.Integer;
                        if(c.Op==VirtualConstraintOperator.GreaterThan){if(bound==long.MaxValue){stream.Stop();return;}bound++;}
                        if(c.Op==VirtualConstraintOperator.LessThan){if(bound==long.MinValue){stream.Stop();return;}bound--;}
                        stream.Seek(bound);seek=true;break;
                    }
                    matches=false;
                }
                if(seek){table.Db.Tick();continue;}if(matches)return;stream.Next();table.Db.Tick();
            }
        }
        public override void Next()
        {
            try
            {
                if(table.Config.Five && Query is not null && _revision!=table._revision)
                {
                    // fts5TripCursors/fts5CursorReseek: retain auxiliary state, reopen
                    // postings and seek beyond the row already returned to SQL.
                    long previous=RowId;_stream?.Stop();_stream=null;_expressionStream?.Stop();_expressionStream=null;_instanceIndex=null;var index=_searchIndex=table.CursorIndex(Query,out _packedDocuments);IEnumerable<long> rows;
                    if(_packedDocuments is not null)
                    {Query.TrySimpleKey(_language,out _simplePhrase,out _);UsePackedRows(previous);_revision=table._revision;_content=null;_detailedHits=null;table.Db.Tick();return;}
                    if(Query.TrySimple(index!,_language,out _simplePhrase,out _simpleDocuments))rows=_simpleDocuments is null?[]:_simpleDocuments.Where(p=>p.Value.Any(SimplePosition)).Select(p=>p.Key);
                    else{Matches=Query.Evaluate(index!,_language);rows=Matches.Keys;}
                    foreach(var c in _constraints)if(c.Column<0)rows=rows.Where(id=>Compare(id,c.Value,c.Op));
                    _rows=(_descending?rows.Where(id=>id<previous).OrderDescending():rows.Where(id=>id>previous).Order()).ToArray();_at=0;_end=_rows.Length;_step=1;_filterRows=false;_revision=table._revision;
                }
                else if(_stream is not null){_stream.Next();if(_filterRows)FilterStream();}
                else if(_expressionStream is not null){_expressionStream.Next();if(_filterRows)FilterExpressionStream();}
                else{_at+=_step;if(_filterRows)FilterPackedRows();}
                _content=null;_detailedHits=null;table.Db.Tick();
            }
            catch (EngineException error) when (table.Config.Five && error.Code == ResultCode.CorruptVtab &&
                (error.Message.StartsWith("fts5: corruption ", StringComparison.Ordinal) ||
                 error.Message.StartsWith("fts5: corrupt structure record ", StringComparison.Ordinal)) &&
                !error.Data.Contains(Fts5Index.DeferredPositionDiagnostic))
            {
                // fts5FilterMethod restores pConfig->pzErrmsg before returning.
                // Later xNext index errors retain CORRUPT_VTAB but have no
                // diagnostic destination. Filter and integrity errors keep
                // their detailed messages, as do content/SQL callback errors.
                throw FtsVarint.Corrupt();
            }
        }
        internal override void Reset(){foreach(var data in AuxData.Values)if(data.Destroy is not null)table.Db.ReleaseCallback(()=>data.Destroy(data.Value));AuxData.Clear();Query=null;_special=null;_stream?.Stop();_stream=null;_expressionStream?.Stop();_expressionStream=null;_searchIndex=null;_instanceIndex=null;_packedDocuments=null;Matches=null;_rows=[];_at=_end=0;_step=1;_filterRows=false;_content=null;_detailedHits=null;_simplePhrase=null;_simpleDocuments=null;InverseFrequency=null;PhraseFrequency=null;RankSpec=null;RankFunction=null;_constraints.Clear();}
    }
}
