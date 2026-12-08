using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal bool QueryOnly,DeferForeignKeys,IgnoreCheckConstraints,ReverseUnorderedSelects,WritableSchema,CellSizeCheck;
    internal enum PureFunctionContext : byte { None, Index, GeneratedColumn, Check }
    internal PureFunctionContext PureContext;
    internal bool PureTemporarySchema;
    internal bool PureFunctions=>PureContext!=PureFunctionContext.None;
    internal PumaDB.Values.TextEncoding ConnectionEncoding=>_main.EncodingCache;
    internal bool EncodingFixed;
    private bool _defensive,_trustedSchema=true;
    private int _busyTimeout,_tempStore;
    private bool _cacheSpill=true;
    private long? _defaultMmapBytes;
    private bool _defaultExclusive;
    private int _defaultSecureDelete;
    private DatabaseSchema ConfigureAttached(string name,PagePager pager)
    {
        pager.Configure(pager.Options with{FullFileSync=Main.Pager.Options.FullFileSync,CheckpointFullFileSync=Main.Pager.Options.CheckpointFullFileSync,AutoCheckpointPages=Main.Pager.Options.AutoCheckpointPages,DatabaseMmapBytes=_defaultMmapBytes??Options.Storage.DatabaseMmapBytes});
        if(_busyTimeout>0)ConfigureBusy(pager);else if(_busy is not null)InstallBusy(pager);
        _interruptPagers=[..Schemas.Values.Select(s=>s.Pager),pager];
        pager.RequestExclusive(_defaultExclusive);
        var schema=new DatabaseSchema(name,pager,this){SecureDelete=Main.SecureDelete,IgnoreMalformedSql=WritableSchema&&!Defensive};
        schema.Tree.SecureDelete=schema.SecureDelete==1;ConfigureSpill(schema);return schema;
    }
    internal long QueryMemoryBytes=>_tempStore==2?long.MaxValue:Options.QueryMemoryBytes;
    public bool Defensive
    {
        get{lock(Gate)return _defensive;}
        set{lock(Gate){_defensive=value;foreach(var s in Schemas.Values)s.IgnoreMalformedSql=WritableSchema&&!value;SchemaVersion++;}}
    }
    public bool TrustedSchema
    {
        get{lock(Gate)return _trustedSchema;}
        set{lock(Gate){_trustedSchema=value;SchemaVersion++;}}
    }
    private PagePager OpenPager(string filename,PagerOptions storage,bool attachment=false)
    {
        if(_busyTimeout>0)storage=storage with{BusyHandler=TimeoutHandler(_busyTimeout)};
        else if(_busy is not null)storage=storage with{BusyHandler=InvokeBusy};
        if(Options.Uri && filename.StartsWith("file:",StringComparison.Ordinal))
        {
            filename=SqliteFilename.Parse(filename,true,out var parameters);
            if(parameters.TryGetValue("mode",out string? mode))
            {
                if(mode is not ("ro" or "rw" or "rwc" or "memory"))throw new EngineException(ResultCode.Error,"no such access mode: "+mode);
                if(storage.ReadOnly && mode is "rw" or "rwc" || !storage.Create && mode == "rwc")
                    throw new EngineException(ResultCode.Permission,"access mode not allowed: "+mode);
                // sqlite3ParseUri replaces all access-mode bits for MEMORY;
                // it does not inherit READONLY from the original open flags.
                if(mode=="memory"){filename=":memory:";storage=storage with{ReadOnly=false};}
                else storage=storage with{ReadOnly=mode=="ro",Create=mode=="rwc"};
            }
            if(parameters.TryGetValue("cache",out string? cache) && cache!="private")throw new EngineException(ResultCode.Error,cache=="shared"?"PUMA_SHARED_CACHE_UNSUPPORTED":"no such cache mode: "+cache);
            if(parameters.TryGetValue("vfs",out string? vfs) && vfs!="pumadb" && vfs!="unix")throw new EngineException(ResultCode.Error,"no such vfs: "+vfs);
            if(parameters.TryGetValue("nolock",out string? noLock) && UriBoolean(noLock))throw new EngineException(ResultCode.Error,"PUMA_NOLOCK_UNSUPPORTED: WAL requires file locking");
            if(parameters.TryGetValue("immutable",out string? immutable) && UriBoolean(immutable))storage=storage with{Immutable=true};
            if(parameters.TryGetValue("psow",out string? psow))storage=storage with{PowerSafeOverwrite=SqliteFilename.ParseBoolean(psow,true)};
        }
        // attach.c applies these restrictions after parsing the URI, so an
        // explicit mode cannot re-enable writes or creation forbidden here.
        if(attachment)storage=storage with{Create=AttachCreateEnabled&&storage.Create,ReadOnly=!AttachWriteEnabled||storage.ReadOnly};
        return filename==":memory:"?PagePager.CreateMemory(storage):filename.Length==0?PagePager.CreateTemporary(storage,Options.Vfs):PagePager.Open(filename,storage,Options.Vfs);
    }
    private static bool UriBoolean(string value)=>value.Equals("yes",StringComparison.OrdinalIgnoreCase)||value.Equals("true",StringComparison.OrdinalIgnoreCase)||value.Equals("on",StringComparison.OrdinalIgnoreCase)||long.TryParse(value,out long number)&&number!=0;
    private void SetBusyTimeoutCore(int milliseconds)
    {
        _busyTimeout=Math.Max(0,milliseconds);
        foreach(var schema in Schemas.Values)ConfigureBusy(schema.Pager);
    }
    private void ConfigureBusy(PagePager pager)
    {
        pager.Configure(pager.Options with{BusyHandler=TimeoutHandler(_busyTimeout)});
    }
    private Func<int,bool>? TimeoutHandler(int limit)
    {
        // main.c uses increasing sleeps, capped by the remaining timeout. Each
        // lock operation starts with count zero; no timer allocation is needed.
        return limit==0?null:count=>
        {
            ReadOnlySpan<int> delays=[1,2,5,10,15,20,25,25,25,50,50,100];
            ReadOnlySpan<int> totals=[0,1,3,8,18,33,53,78,103,128,178,228];
            long elapsed=count<delays.Length?totals[count]:228L+100L*(count-11);
            int delay=(int)Math.Min(count<delays.Length?delays[count]:100,limit-elapsed);
            if(delay<=0 || IsInterrupted)return false;Thread.Sleep(delay);return !IsInterrupted;
        };
    }
}
