using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.Async;

public sealed partial class AsyncDatabase
{
    private ValueTask<AsyncResult<Unit>> Configure(Action<Database> action, CancellationToken token)
        => Schedule<Unit>(null, () => { action(Core!); return new(ResultCode.Ok); }, token);

    public ValueTask<AsyncResult<bool>> ConfigureAsync(DatabaseSetting setting, bool? value = null,
        CancellationToken cancellationToken = default)
        => Schedule(null, () => new WorkResult<bool>(ResultCode.Ok, Core!.Configure(setting, value)), cancellationToken);
    public ValueTask<AsyncResult<int>> SetLimitAsync(LimitCategory category, int value,
        CancellationToken cancellationToken = default)
        => Schedule(null, () => new WorkResult<int>(ResultCode.Ok, Core!.Limits.Set(category, value)), cancellationToken);
    public ValueTask<AsyncResult<StatusValue>> GetStatusAsync(DatabaseStatus status, bool resetHighWater = false,
        CancellationToken cancellationToken = default)
        => Schedule(null, () => new WorkResult<StatusValue>(ResultCode.Ok, Core!.GetStatus(status, resetHighWater)), cancellationToken);
    public ValueTask<AsyncResult<FileControlResult>> ControlFileAsync(FileControl control, long? value = null,
        string schema = "main", CancellationToken cancellationToken = default)
        => Schedule(null, () => { var result = Core!.ControlFile(control, value, schema); return new WorkResult<FileControlResult>(result.Code, result); }, cancellationToken);
    public ValueTask<AsyncResult<IReadOnlyList<DatabaseFileInfo>>> GetDatabasesAsync(CancellationToken cancellationToken = default)
        => Schedule<IReadOnlyList<DatabaseFileInfo>>(null, () => new(ResultCode.Ok, Array.AsReadOnly(Core!.GetDatabases().ToArray())), cancellationToken);
    public ValueTask<AsyncResult<TableColumnMetadata>> GetTableColumnMetadataAsync(string table, string column,
        string? schema = null, CancellationToken cancellationToken = default)
        => Schedule(null, () => new WorkResult<TableColumnMetadata>(ResultCode.Ok, Core!.GetTableColumnMetadata(table, column, schema)), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetLastInsertRowIdAsync(long rowid, CancellationToken cancellationToken = default)
        => Configure(database => database.SetLastInsertRowId(rowid), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetClientDataAsync<T>(string name, T? value, Action<T>? destroy = null,
        CancellationToken cancellationToken = default) where T : class
        => Configure(database => database.SetClientData(name, value, destroy), cancellationToken);
    public ValueTask<AsyncResult<T>> GetClientDataAsync<T>(string name, CancellationToken cancellationToken = default) where T : class
        => Schedule(null, () => new WorkResult<T>(ResultCode.Ok, Core!.GetClientData<T>(name)), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetBusyTimeoutAsync(int milliseconds, CancellationToken cancellationToken = default)
        => Configure(database => database.SetBusyTimeout(milliseconds), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetBusyHandlerAsync(Func<int, bool>? callback, CancellationToken cancellationToken = default)
        => Configure(database => database.SetBusyHandler(callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetProgressHandlerAsync(int interval, Func<bool>? callback, CancellationToken cancellationToken = default)
        => Configure(database => database.SetProgressHandler(interval, callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetAuthorizerAsync(Func<AuthorizationRequest, AuthorizationResult>? callback,
        CancellationToken cancellationToken = default) => Configure(database => database.SetAuthorizer(callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetTraceAsync(TraceEvents events, Action<TraceEvent>? callback,
        CancellationToken cancellationToken = default) => Configure(database => database.SetTrace(events, callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetUpdateHookAsync(Action<UpdateEvent>? callback, CancellationToken cancellationToken = default)
        => Configure(database => database.SetUpdateHook(callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetCommitHookAsync(Func<bool>? callback, CancellationToken cancellationToken = default)
        => Configure(database => database.SetCommitHook(callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetRollbackHookAsync(Action? callback, CancellationToken cancellationToken = default)
        => Configure(database => database.SetRollbackHook(callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetWalHookAsync(Func<Database, string, uint, ResultCode>? callback,
        CancellationToken cancellationToken = default) => Configure(database => database.SetWalHook(callback), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetAutoCheckpointAsync(int pages, CancellationToken cancellationToken = default)
        => Configure(database => database.SetAutoCheckpoint(pages), cancellationToken);
    public ValueTask<AsyncResult<Unit>> SetCollationNeededAsync(Action<Database, string>? callback,
        CancellationToken cancellationToken = default) => Configure(database => database.SetCollationNeeded(callback), cancellationToken);

    private ValueTask<AsyncResult<AsyncRegistration>> Register(Func<Database, CallbackRegistration> factory, CancellationToken token)
        => Schedule(null, () => new WorkResult<AsyncRegistration>(ResultCode.Ok, new(this, factory(Core!))), token);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterScalarAsync(string name, int argumentCount, ScalarFunction callback,
        FunctionFlags flags = FunctionFlags.None, object? userData = null, Action<object?>? destroy = null,
        CancellationToken cancellationToken = default)
        => Register(database => database.RegisterScalar(name, argumentCount, callback, flags, userData, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterAggregateAsync(string name, int argumentCount,
        Func<AggregateFunction> factory, FunctionFlags flags = FunctionFlags.None, object? userData = null,
        Action<object?>? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterAggregate(name, argumentCount, factory, flags, userData, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterWindowAsync(string name, int argumentCount,
        Func<WindowFunction> factory, FunctionFlags flags = FunctionFlags.None, object? userData = null,
        Action<object?>? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterWindow(name, argumentCount, factory, flags, userData, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterCollationAsync(string name, CollationComparison comparison,
        Action? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterCollation(name, comparison, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterModuleAsync(string name, VirtualTableModule module,
        Action? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterModuleOwned(name, module, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterFtsTokenizerAsync(string name,
        Func<IReadOnlyList<string>, FtsTokenizer> factory, Action? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterFtsTokenizer(name, factory, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterFtsFunctionAsync(string name, FtsExtensionFunction function,
        object? userData = null, Action<object?>? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterFtsFunction(name, function, userData, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterRtreeGeometryAsync(string name, RtreeGeometryCallback callback,
        object? userData = null, Action<object?>? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterRtreeGeometry(name, callback, userData, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> RegisterRtreeQueryAsync(string name, RtreeQueryCallback callback,
        object? userData = null, Action<object?>? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.RegisterRtreeQuery(name, callback, userData, destroy), cancellationToken);
    public ValueTask<AsyncResult<AsyncRegistration>> SetAutoVacuumHandlerAsync(Func<AutoVacuumRequest, uint> callback,
        Action? destroy = null, CancellationToken cancellationToken = default)
        => Register(database => database.SetAutoVacuumHandler(callback, destroy), cancellationToken);
}

public sealed class AsyncRegistration : IAsyncDisposable
{
    private readonly AsyncDatabase _database;
    private readonly CallbackRegistration _registration;
    private Task<AsyncResult<Unit>>? _dispose;
    internal AsyncRegistration(AsyncDatabase database, CallbackRegistration registration)
    { _database = database; _registration = registration; }
    public async ValueTask DisposeAsync()
    {
        Task<AsyncResult<Unit>> task;
        lock (_database.Executor.Sync)
        {
            if (_database.InCallback) throw new InvalidOperationException("A callback cannot asynchronously release its registrations.");
            if (_database.Closed) return;
            task = _dispose ??= _database.Schedule<Unit>(null, () =>
            { _registration.Dispose(); return new(ResultCode.Ok); }, cleanup: true).AsTask();
        }
        var result = await task.ConfigureAwait(false);
        if (!result.Succeeded) { lock (_database.Executor.Sync) _dispose = null; }
        result.ThrowIfFailed();
    }
}
