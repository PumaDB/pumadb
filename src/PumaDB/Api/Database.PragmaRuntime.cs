using PumaDB.Core;
using PumaDB.Memory;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private List<SqlValue[]> RuntimePragma(PragmaCommand pragma,DatabaseSchema schema,SqlValue value,bool hasValue,bool boolean)
    {
        string name=pragma.Name.Name.ToLowerInvariant();
        List<SqlValue[]> Number(long number)=>[[SqlValue.FromInteger(number)]];
        List<SqlValue[]> Flag(ref bool flag){if(hasValue){flag=boolean;SchemaVersion++;return [];}return Number(flag?1:0);}
        IEnumerable<DatabaseSchema> Targets()=>pragma.Name.Schema is null?Schemas.Values:[schema];
        switch(name)
        {
            case "busy_timeout":if(hasValue)SetBusyTimeout(unchecked((int)value.ToInteger()));return Number(_busyTimeout);
            case "query_only":return Flag(ref QueryOnly);
            case "defer_foreign_keys":
                if (hasValue && !boolean) ClearDeferredForeignAuthorization();
                return Flag(ref DeferForeignKeys);
            case "ignore_check_constraints":return Flag(ref IgnoreCheckConstraints);
            case "reverse_unordered_selects":return Flag(ref ReverseUnorderedSelects);
            case "cell_size_check":return Flag(ref CellSizeCheck);
            case "trusted_schema":return Flag(ref _trustedSchema);
            case "writable_schema":
                if(hasValue && value.GetText().Equals("reset",StringComparison.OrdinalIgnoreCase)){WritableSchema=false;foreach(var s in Schemas.Values){s.IgnoreMalformedSql=false;s.Invalidate();}SchemaVersion++;return [];}
                if(hasValue){WritableSchema=boolean;foreach(var s in Schemas.Values){s.IgnoreMalformedSql=WritableSchema&&!_defensive;if(s.IgnoreMalformedSql)s.ResolvedTables.Clear();}SchemaVersion++;return [];}
                return Number(WritableSchema?1:0);
            case "fullfsync":case "checkpoint_fullfsync":
                if(hasValue)foreach(var s in Schemas.Values)s.Pager.Configure(name=="fullfsync"?s.Pager.Options with{FullFileSync=boolean}:s.Pager.Options with{CheckpointFullFileSync=boolean});
                return hasValue?[]:Number((name=="fullfsync"?Main.Pager.Options.FullFileSync:Main.Pager.Options.CheckpointFullFileSync)?1:0);
            case "wal_autocheckpoint":
                if(hasValue)SetAutoCheckpoint(unchecked((int)value.ToInteger()));
                return Number(Main.Pager.Options.AutoCheckpointPages);
            case "journal_size_limit":
                if(hasValue)schema.Pager.Configure(schema.Pager.Options with{JournalSizeLimit=Math.Max(-1,value.ToInteger())});
                return Number(schema.Pager.Options.JournalSizeLimit);
            case "cache_size":
                if(hasValue){schema.CacheSize=unchecked((int)value.ToInteger());SetCacheSize(schema);ConfigureSpill(schema);return [];}
                return Number(schema.CacheSize);
            case "cache_spill":
                if(hasValue)
                {
                    if(value.Type==StorageClass.Text && !long.TryParse(value.GetText(),out _))_cacheSpill=boolean;
                    else{int pages=unchecked((int)value.ToInteger());if(pages<0)pages=(int)Math.Min(int.MaxValue,Math.Abs((long)pages)*1024/(schema.Pager.PageSize+136));if(pages!=0)schema.SpillPages=pages;_cacheSpill=pages!=0;}
                    foreach(var s in Schemas.Values)ConfigureSpill(s);
                    return [];
                }
                return Number(_cacheSpill?Math.Max(schema.SpillPages,schema.Pager.Options.CachePages):0);
            case "mmap_size":
                if(hasValue){long bytes=value.ToInteger()<0?Options.Storage.DatabaseMmapBytes:Math.Min(0x7fff0000L,value.ToInteger());if(pragma.Name.Schema is null)_defaultMmapBytes=bytes;foreach(var s in Targets())s.Pager.Configure(s.Pager.Options with{DatabaseMmapBytes=bytes});}
                return schema.Pager.Ephemeral?[]:Number(schema.Pager.Options.DatabaseMmapBytes);
            case "max_page_count":if(hasValue && value.ToInteger()>0)schema.Pager.MaximumPages=(uint)Math.Min(DatabaseConstants.MaximumPageCount,value.ToInteger());return Number(schema.Pager.MaximumPages);
            case "locking_mode":
            {
                bool changing = hasValue && value.GetText().ToLowerInvariant() is "exclusive" or "normal";
                if (changing)
                {
                    bool exclusive = SchemaNames.Equal(value.GetText(), "exclusive");
                    if (pragma.Name.Schema is null) _defaultExclusive = exclusive;
                    foreach (var target in Targets()) target.Pager.RequestExclusive(exclusive);
                }
                // pragma.c queries dfltLockMode for an unqualified getter,
                // including invalid values. TEMP never leaves exclusive mode.
                bool selected = pragma.Name.Schema is null && !changing ? _defaultExclusive
                    : schema.Pager.Exclusive;
                return [[SqlValue.FromText(selected ? "exclusive" : "normal")]];
            }
            case "secure_delete":
                if(hasValue){int secure=SchemaNames.Equal(value.GetText(),"fast") || value.ToInteger()==2?2:boolean?1:0;if(pragma.Name.Schema is null)_defaultSecureDelete=secure;foreach(var s in Targets()){s.SecureDelete=secure;s.Tree.SecureDelete=secure==1;}}
                return Number(schema.SecureDelete);
            case "data_version":schema.Pager.BeginRead();return Number((long)schema.Pager.ExternalDataVersion);
            case "shrink_memory":foreach(var s in Schemas.Values)s.Pager.ReleaseCache();return [];
            case "soft_heap_limit":case "hard_heap_limit":
                long limit=ManagedBufferLimits.Configure(hasValue?value.ToInteger():-1,name=="hard_heap_limit");
                if(hasValue && ManagedBufferLimits.Soft>0 && ManagedBufferLimits.Used>ManagedBufferLimits.Soft)foreach(var s in Schemas.Values)s.Pager.ReleaseCache();
                return Number(limit);
            case "temp_store":
                if(hasValue)
                {
                    int store=value.Type==StorageClass.Text?value.GetText().ToLowerInvariant() switch{"file"=>1,"memory"=>2,_=>(int)value.ToInteger()}:(int)value.ToInteger();if(store is <0 or >2)store=0;
                    if(store!=_tempStore)
                    {
                        // pragma.c/invalidateTempStorage only restricts a
                        // transaction when a TEMP B-tree has actually opened.
                        if(Schemas.TryGetValue("temp",out var temp))
                        {
                            if(!AutoCommit)throw new EngineException(ResultCode.Error,"temporary storage cannot be changed from within a transaction");
                            if(HasSchemaOwners(temp))throw new EngineException(ResultCode.Locked,"temporary database is locked");
                            temp.Pager.Dispose();Schemas.Remove("temp");
                        }
                        _tempStore=store;SchemaVersion++;
                    }
                    return [];
                }
                return Number(_tempStore);
            case "collation_list":
                var names=new List<string>{"RTRIM","NOCASE","BINARY"};
                if(_collations is not null)foreach(string collation in _collations.Keys)if(!names.Contains(collation,SchemaNames.Comparer))names.Add(collation);
                return names.Select((collation,i)=>new[]{SqlValue.FromInteger(i),SqlValue.FromText(collation)}).ToList();
            case "compile_options":return RuntimeCatalog.CompileOptions.Select(s=>new[]{SqlValue.FromText(s)}).ToList();
            case "function_list":
                var functions=RuntimeCatalog.Functions.Select(f=>new[]{SqlValue.FromText(f.Name),SqlValue.FromInteger(f.Builtin),SqlValue.FromText(f.Kind),SqlValue.FromText(f.Encoding),SqlValue.FromInteger(f.Arity),SqlValue.FromInteger(f.Flags)}).ToList();
                if(_functions is not null)foreach(var overloads in _functions.Values)foreach(var f in overloads.Values)
                    functions.Add([SqlValue.FromText(PragmaFunctionName(f.Name)),SqlValue.FromInteger(0),SqlValue.FromText(f.Window?"w":f.Scalar is null?"a":"s"),SqlValue.FromText("utf8"),SqlValue.FromInteger(f.Arity),SqlValue.FromInteger((int)f.Flags)]);
                if(_ftsFunctions is not null)foreach(string function in _ftsFunctions.Keys)
                    if(!functions.Any(f=>SchemaNames.Equal(f[0].GetText(),function) && f[4].ToInteger()==-1))functions.Add([SqlValue.FromText(function),SqlValue.FromInteger(0),SqlValue.FromText("s"),SqlValue.FromText("utf8"),SqlValue.FromInteger(-1),SqlValue.FromInteger(0)]);
                return functions;
            case "pragma_list":return RuntimeCatalog.Pragmas.Select(p=>new[]{SqlValue.FromText(p.Name)}).ToList();
            case "module_list":return ModuleNames.Select(s=>new[]{SqlValue.FromText(s)}).ToList();
            case "foreign_key_list":
            {
                var table=PragmaTable(pragma.Name.Schema,value.GetText());if(table is null)return [];
                var result=new List<SqlValue[]>();int id=0;
                foreach(var key in table.Table.ForeignKeys.Reverse())
                {for(int seq=0;seq<key.Columns.Count;seq++)result.Add([SqlValue.FromInteger(id),SqlValue.FromInteger(seq),SqlValue.FromText(key.ParentTable),SqlValue.FromText(key.Columns[seq]),key.ParentColumns.Count>seq?SqlValue.FromText(key.ParentColumns[seq]):SqlValue.Null,SqlValue.FromText(ForeignAction(key.OnUpdate)),SqlValue.FromText(ForeignAction(key.OnDelete)),SqlValue.FromText("NONE")]);id++;}
                return result;
            }
            case "index_info":case "index_xinfo":return PragmaIndex(pragma.Name.Schema,value.GetText(),name=="index_xinfo");
            case "table_list":
            {
                var result=new List<SqlValue[]>();
                foreach(var s in Targets())
                {
                    foreach(var tableName in s.Catalog.Tables.Keys.Concat(s.Catalog.Views.Keys).Concat(s.Catalog.VirtualTables.Keys).Prepend(s.Name=="temp"?"sqlite_temp_schema":"sqlite_schema").Reverse())
                    {
                        if(hasValue && !SchemaNames.Equal(tableName,value.GetText()))continue;
                        ResolvedTable? table;
                        try
                        {
                            table=tableName=="sqlite_temp_schema"?TryResolveTable(s,new(s.Name,"sqlite_schema")):TryResolveTable(s,new(s.Name,tableName));
                        }
                        catch(Exception error) when (IsEngineFailure(error) && Error(error).Code!=ResultCode.NoMemory &&
                            (s.Catalog.Views.ContainsKey(tableName) || s.Catalog.VirtualTables.ContainsKey(tableName)))
                        {
                            // pragma.c probes view/module columns with DONT_LOG and
                            // ignores resolution failures, except allocation failure.
                            // Keep the catalog row even when its columns cannot bind.
                            result.Add([SqlValue.FromText(s.Name),SqlValue.FromText(tableName),
                                SqlValue.FromText(s.Catalog.Views.ContainsKey(tableName)?"view":"virtual"),
                                SqlValue.FromInteger(0),SqlValue.FromInteger(0),SqlValue.FromInteger(0)]);
                            continue;
                        }
                        if(table is null)continue;
                        result.Add([SqlValue.FromText(s.Name),SqlValue.FromText(tableName),SqlValue.FromText(table.Virtual is not null?"virtual":table.View is not null?"view":ShadowTable(s,tableName)?"shadow":"table"),SqlValue.FromInteger(table.Table.Columns.Count),SqlValue.FromInteger(table.View is null && table.Table.WithoutRowid?1:0),SqlValue.FromInteger(table.Table.Strict?1:0)]);
                    }
                }
                if(pragma.Name.Schema is null && !Schemas.ContainsKey("temp") && (!hasValue || SchemaNames.Equal(value.GetText(),"sqlite_temp_schema")))result.Add([SqlValue.FromText("temp"),SqlValue.FromText("sqlite_temp_schema"),SqlValue.FromText("table"),SqlValue.FromInteger(5),SqlValue.FromInteger(0),SqlValue.FromInteger(0)]);
                return result;
            }
            case "lock_proxy_file":throw new EngineException(ResultCode.Error,"PUMA_EXOTIC_VFS_UNSUPPORTED: proxy locking is excluded; use the local macOS VFS");
            case "legacy_alter_table":case "legacy_file_format":case "read_uncommitted":case "case_sensitive_like":case "count_changes":case "empty_result_callbacks":case "short_column_names":case "full_column_names":case "temp_store_directory":case "data_store_directory":throw new EngineException(ResultCode.Error,"PUMA_PRAGMA_EXCLUDED: "+name);
            default:return [];
        }
    }
    private static string ForeignAction(ForeignKeyAction action)=>action switch{ForeignKeyAction.NoAction=>"NO ACTION",ForeignKeyAction.SetDefault=>"SET DEFAULT",ForeignKeyAction.SetNull=>"SET NULL",_=>action.ToString().ToUpperInvariant()};
    private void ConfigureSpill(DatabaseSchema schema)
    {
        // Uncommitted pages live in the private undo store, never in the shared WAL.
        long bytes=!_cacheSpill?long.MaxValue:schema.SpillPages>0?(long)Math.Max(schema.SpillPages,schema.Pager.Options.CachePages)*schema.Pager.PageSize:Options.Storage.UndoMemoryBytes;
        schema.Pager.Configure(schema.Pager.Options with{UndoMemoryBytes=bytes});
    }
    internal static void SetCacheSize(DatabaseSchema schema)
    {long pages=schema.CacheSize<0?-(long)schema.CacheSize*1024/(schema.Pager.PageSize+136):schema.CacheSize;schema.Pager.Configure(schema.Pager.Options with{CachePages=(int)Math.Clamp(pages,1,int.MaxValue)});}
    private ResolvedTable? PragmaTable(string? schema,string name)
    {
        if(schema is not null)return TryResolveTable(Schema(schema),new(schema,name));
        if(Schemas.TryGetValue("temp",out var temp) && TryResolveTable(temp,new(null,name)) is { } found)return found;
        foreach(var s in Schemas.Values)if(TryResolveTable(s,new(null,name)) is { } table)return table;
        return null;
    }
    private List<SqlValue[]> PragmaIndex(string? schema,string name,bool extended)
    {
        var owner=schema is not null?Schema(schema):Schemas.Values.FirstOrDefault(s=>PragmaIndexes(s).Any(i=>SchemaNames.Equal(i.Name,name)) || s.Catalog.Tables.TryGetValue(name,out var t) && t.WithoutRowid);
        if(owner is null)return [];
        TableDefinition table;List<(IndexTerm Term,int Column,bool Key)> columns=[];
        var index=PragmaIndexes(owner).FirstOrDefault(i=>SchemaNames.Equal(i.Name,name));
        if(index is not null)
        {
            table=owner.Catalog.Tables[index.TableName];
            foreach(var term in index.Terms)columns.Add((term,term.ColumnName is null?-2:table.FindColumn(term.ColumnName),true));
            if(table.WithoutRowid && index.PrimaryKey)
            {for(int i=0;i<table.Columns.Count;i++)if(!columns.Any(c=>c.Column==i))columns.Add((new(table.Columns[i].Name,table.Columns[i].Name,Collation:table.Columns[i].Collation),i,false));}
            else if(table.WithoutRowid)
            {foreach(var term in table.PrimaryKey!.Columns)if(!index.Terms.Any(t=>SchemaNames.Equal(t.ColumnName??"",term.ColumnName!) && SchemaNames.Equal(t.Collation,term.Collation)))columns.Add((term,table.RequireColumn(term.ColumnName!),false));}
            else columns.Add((new("rowid"),-1,false));
        }
        else if(owner.Catalog.Tables.TryGetValue(name,out table!) && table.WithoutRowid)
        {
            foreach(var term in table.PrimaryKey!.Columns)columns.Add((term,table.RequireColumn(term.ColumnName!),true));
            for(int i=0;i<table.Columns.Count;i++)if(!columns.Any(c=>c.Column==i))columns.Add((new(table.Columns[i].Name,table.Columns[i].Name,Collation:table.Columns[i].Collation),i,false));
        }
        else return [];
        var result=new List<SqlValue[]>();
        for(int i=0;i<columns.Count;i++)
        {var c=columns[i];if(!extended && !c.Key)continue;SqlValue[] row=[SqlValue.FromInteger(i),SqlValue.FromInteger(c.Column),c.Column>=0?SqlValue.FromText(table.Columns[c.Column].Name):SqlValue.Null];if(extended)row=[..row,SqlValue.FromInteger(c.Term.Descending?1:0),SqlValue.FromText(c.Term.Collation),SqlValue.FromInteger(c.Key?1:0)];result.Add(row);}
        return result;
    }
    private static string PragmaFunctionName(string name)
    {
        // callback.c folds only ASCII bytes when storing a function name.
        return string.Create(name.Length,name,static (output,input)=>
        {
            for(int i=0;i<input.Length;i++)output[i]=input[i] is >= 'A' and <= 'Z'?(char)(input[i]+32):input[i];
        });
    }
    private static IEnumerable<IndexDefinition> PragmaIndexes(DatabaseSchema schema)=>schema.Catalog.Tables.Values.SelectMany(SchemaCatalog.AutoIndexes).Concat(schema.Catalog.Indexes.Values.Where(i=>i.Sql is not null));
}
