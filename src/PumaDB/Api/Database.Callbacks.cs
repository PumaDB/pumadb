using System.Diagnostics;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Storage;

namespace PumaDB.Api;

[Flags]
public enum TraceEvents { None = 0, Statement = 1, Profile = 2, Row = 4, Close = 8 }
public readonly record struct TraceEvent(TraceEvents Kind, Database Database, Statement? Statement, TimeSpan Elapsed = default)
{
    /// <summary>The executed statement text, or a comment describing a trigger/nested statement. Excludes the following SQL tail.</summary>
    public string? Sql { get; init; }
}
public enum UpdateOperation { Delete = 9, Insert = 18, Update = 23 }
public readonly record struct UpdateEvent(UpdateOperation Operation, string Schema, string Table, long RowId);
public readonly record struct AutoVacuumRequest(string Schema, uint DatabasePages, uint FreePages, int PageSize);

public sealed partial class Database
{
    private Func<bool>? _progress;
    private int _progressInterval;
    internal Func<AuthorizationRequest,AuthorizationResult>? Authorizer;
    private Func<int,bool>? _busy;
    private Action<TraceEvent>? _trace;
    private TraceEvents _traceEvents;
    private Action<UpdateEvent>? _update;
    private Func<bool>? _commit;
    private Action? _rollback;
    private Func<Database,string,uint,ResultCode>? _walHook;
    private Func<AutoVacuumRequest,uint>? _autoVacuum;
    private Action? _autoVacuumDestroy;
    private object? _autoVacuumIdentity;
    private int _restrictedCallback;
    internal bool RestrictedCallback=>_restrictedCallback!=0;
    private bool _written;
    private List<(string Schema,uint Frames)>? _pendingWal;
    internal bool HasPendingWal => _pendingWal is {Count:>0};
    internal void CommitCompleted() { _written=false; EndForeignAuthorizationTransaction(); }
    private PagePager[] _interruptPagers = [];
    public bool IsInterrupted => Volatile.Read(ref _interrupt) != 0;
    internal bool TraceEnabled => _trace is not null;
    internal bool HasProgress => _progress is not null;
    private void CheckCallbackAccess()
    { if(_restrictedCallback!=0)throw new EngineException(ResultCode.Misuse,"connection operations are prohibited in this callback"); }
    private T InvokeHook<T>(Func<T> callback)
    {
        try{CallbackDepth++;_restrictedCallback++;return callback();}
        catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"Hook callback failed: "+e.Message,e);}
        finally{_restrictedCallback--;CallbackDepth--;}
    }
    public void SetProgressHandler(int interval, Func<bool>? callback)
    {
        lock (Gate)
        {
            CheckOpen();
            bool wasEnabled = _progress is not null;
            _progressInterval = Math.Max(1, interval);
            _progress = interval > 0 ? callback : null;
            _steps = 0;
            // Fast DML plans depend on whether progress callbacks are enabled.
            // Replacing an enabled callback only changes runtime state.
            if (wasEnabled != (_progress is not null)) InvalidateRegistrations();
        }
    }
    public void SetAuthorizer(Func<AuthorizationRequest,AuthorizationResult>? callback)
    { lock(Gate){CheckOpen();CheckRegistrationChange();Authorizer=callback;InvalidateRegistrations();} }
    public void SetBusyHandler(Func<int,bool>? callback)
    {
        lock(Gate){CheckOpen();_busy=callback;_busyTimeout=0;foreach(var schema in Schemas.Values)InstallBusy(schema.Pager);}
    }
    private void InstallBusy(PagePager pager)
    { pager.Configure(pager.Options with{BusyHandler=_busy is null?null:InvokeBusy}); }
    private bool InvokeBusy(int count)=>!IsInterrupted && InvokeHook(()=>_busy!(count));
    public void SetBusyTimeout(int milliseconds)
    { lock(Gate){CheckOpen();_busy=null;SetBusyTimeoutCore(milliseconds);} }
    public void SetTrace(TraceEvents events, Action<TraceEvent>? callback)
    { lock(Gate){CheckOpen();_traceEvents=events;_trace=callback;} }
    public void SetUpdateHook(Action<UpdateEvent>? callback) {lock(Gate){CheckOpen();_update=callback;}}
    /// <summary>Return true to veto and roll back a commit.</summary>
    public void SetCommitHook(Func<bool>? callback) {lock(Gate){CheckOpen();_commit=callback;}}
    public void SetRollbackHook(Action? callback) {lock(Gate){CheckOpen();_rollback=callback;}}
    public void SetWalHook(Func<Database,string,uint,ResultCode>? callback)
    {lock(Gate){CheckOpen();_walHook=callback;foreach(var schema in Schemas.Values)schema.Pager.Configure(schema.Pager.Options with{AutoCheckpointPages=0});}}
    public void SetAutoCheckpoint(int pages)
    {lock(Gate){CheckOpen();_walHook=null;foreach(var schema in Schemas.Values)schema.Pager.Configure(schema.Pager.Options with{AutoCheckpointPages=Math.Max(0,pages)});}}
    public CallbackRegistration SetAutoVacuumHandler(Func<AutoVacuumRequest,uint> callback, Action? destroy = null)
    {
        ArgumentNullException.ThrowIfNull(callback);
        lock(Gate){CheckOpen();if(_autoVacuumDestroy is not null)ReleaseCallback(_autoVacuumDestroy);_autoVacuum=callback;_autoVacuumDestroy=destroy;object identity=new();_autoVacuumIdentity=identity;
            return new(()=>{lock(Gate){if(_autoVacuumIdentity!=identity)return;_autoVacuum=null;_autoVacuumDestroy=null;_autoVacuumIdentity=null;if(destroy is not null)ReleaseCallback(destroy);}});}
    }
    internal void Trace(TraceEvents kind, Statement? statement, long started = 0, string? sql = null)
    {
        if(_trace is null || (_traceEvents&kind)==0)return;
        if(sql is null && kind is TraceEvents.Statement or TraceEvents.Profile)
        {
            sql=statement?.ExecutedSql;
            if(kind==TraceEvents.Statement && CurrentStatement is not null && !ReferenceEquals(CurrentStatement,statement))sql="-- "+sql;
        }
        var item=new TraceEvent(kind,this,statement,started==0?default:Stopwatch.GetElapsedTime(started)){Sql=sql};
        try{CallbackDepth++;_restrictedCallback++;_trace(item);}
        catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"Trace callback failed: "+e.Message,e);}
        finally{_restrictedCallback--;CallbackDepth--;}
    }
    // Row events are the hot trace path. They carry no SQL or timing payload;
    // keep statement text decoding and profile-clock work outside this call.
    internal void TraceRow(Statement statement)
    {
        if (_trace is null || (_traceEvents & TraceEvents.Row) == 0) return;
        try { CallbackDepth++; _restrictedCallback++; _trace(new(TraceEvents.Row, this, statement)); }
        catch (Exception e) when (!IsEngineFailure(e)) { throw new EngineException(ResultCode.Error, "Trace callback failed: " + e.Message, e); }
        finally { _restrictedCallback--; CallbackDepth--; }
    }
    internal void NotifyUpdate(UpdateOperation operation, ResolvedTable target, long rowid)
    {
        if(_update is null || target.Table.WithoutRowid || target.Virtual is not null || target.Table.Name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase))return;
        try{CallbackDepth++;_restrictedCallback++;_update(new(operation,target.Schema.Name,target.Table.Name,rowid));}
        catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"Update callback failed: "+e.Message,e);}
        finally{_restrictedCallback--;CallbackDepth--;}
    }
    internal void BeforeCommit()
    {
        if(!_written && _virtualWriters.Count==0)return;
        if(_commit is null)return;
        try{if(InvokeHook(_commit))throw new EngineException(ResultCode.ConstraintCommitHook,"constraint failed");}
        catch{RollbackTransaction();throw;}
    }
    internal void CommitPager(DatabaseSchema schema)
    {
        if(schema.Tree.AutoVacuum && !schema.Tree.IncrementalVacuum && schema.Pager.TransactionState==PagerTransactionState.Write)
        {
            uint pages=_autoVacuum is null?int.MaxValue:AutoVacuumPages(schema);
            schema.Tree.Vacuum(maximumPages:(int)Math.Min(int.MaxValue,pages));
        }
        long sequence=schema.Pager.CommitSequence;schema.Pager.Commit(retainRead:schema.ReadOwners!=0);
        if(_walHook is not null && sequence!=schema.Pager.CommitSequence && !schema.Pager.Ephemeral)
            (_pendingWal??=[]).Add((schema.Name,schema.Pager.LastCommitFrames));
    }
    private uint AutoVacuumPages(DatabaseSchema schema)=>InvokeHook(()=>_autoVacuum!(new(schema.Name,schema.Pager.PageCount,schema.Tree.GetMeta(0),schema.Pager.PageSize)));
    internal void NotifyRollback()
    {
        bool notify=_written || !AutoCommit;_written=false;
        if(notify && _rollback is not null)ReleaseCallback(()=>{_restrictedCallback++;try{_rollback();}finally{_restrictedCallback--;}});
    }
    internal void AfterOperation()
    {
        if(AutoCommit)_written=false;
        if(_pendingWal is not {Count:>0})return;
        var pending=_pendingWal.ToArray();_pendingWal.Clear();
        foreach(var item in pending)if(_walHook is { } callback)
        {
            // Like sqlite3_wal_hook: the commit is already durable; a callback
            // error is reported without rolling back published data. Checkpoint is allowed.
            ResultCode code;
            try{CallbackDepth++;code=callback(this,item.Schema,item.Frames);}
            catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"WAL callback failed: "+e.Message,e);}
            finally{CallbackDepth--;}
            if(code!=ResultCode.Ok)throw new EngineException(code,EngineInfo.ErrorString(code));
        }
    }
    private void ReleaseApiResources()
    {
        CloseTokenizers();
        CloseFtsFunctions();
        if(_functions is not null){foreach(var overloads in _functions.Values)foreach(var f in overloads.Values)f.Destroy(this);_functions.Clear();}
        if(_collations is not null){foreach(var c in _collations.Values){CollationCallbacks.Remove(c.Id);if(c.Destroy is not null)ReleaseCallback(c.Destroy);}_collations.Clear();}
        if(_unresolvedCollations is not null){foreach(var id in _unresolvedCollations.Values)CollationCallbacks.Remove(id);_unresolvedCollations.Clear();}
        if(_autoVacuumDestroy is not null)ReleaseCallback(_autoVacuumDestroy);_autoVacuum=null;_autoVacuumDestroy=null;_autoVacuumIdentity=null;
        if(_moduleOwners is not null){foreach(var owner in _moduleOwners.Values)if(owner.Destroy is not null)ReleaseCallback(owner.Destroy);_moduleOwners.Clear();}
        _modules.Clear();
        ClearClientData();_progress=null;Authorizer=null;_busy=null;_trace=null;_update=null;_commit=null;_rollback=null;_walHook=null;_collationNeeded=null;
        _interruptPagers=[];
    }
}
