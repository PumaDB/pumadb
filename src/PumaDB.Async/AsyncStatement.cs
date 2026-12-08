using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Async;

internal interface IAsyncChild
{
    ResultCode CloseCore(bool abort);
}

public sealed class AsyncStatement : IAsyncDisposable, IAsyncChild
{
    private readonly AsyncDatabase _database;
    private readonly Statement _statement;
    private readonly AsyncSession? _session;
    private readonly SqlValue[] _bindings;
    private bool _dirty, _pending, _busy, _finalized;
    private bool _ownershipBusy;
    private Task<AsyncResult<Unit>>? _finalize;
    private CancellationTokenRegistration _executionCancellation = default;
    private long _generation;
    private bool _cancelledExecution;
    private Task<AsyncResult<Unit>>? _abort;
    private StatementMetadata _metadata;
    internal object Owner => (object?)_session ?? this;
    public StatementMetadata Metadata => Volatile.Read(ref _metadata);
    public string Sql => Metadata.Sql;
    public int ParameterCount => _bindings.Length;
    public int ColumnCount => Metadata.Columns.Count;
    public bool ReadOnly => Metadata.ReadOnly;

    internal AsyncStatement(AsyncDatabase database, Statement statement, AsyncSession? session)
    {
        _database = database; _statement = statement; _session = session;
        _bindings = new SqlValue[statement.ParameterCount]; _metadata = ReadMetadata();
    }

    private StatementMetadata ReadMetadata() => new(_statement.Sql,
        Array.AsReadOnly(Enumerable.Range(0, _statement.ColumnCount).Select(_statement.GetColumnName).ToArray()),
        Array.AsReadOnly(Enumerable.Range(1, _statement.ParameterCount).Select(_statement.GetParameterName).ToArray()),
        _statement.ReadOnly);

    public int FindParameter(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        for (int i = 0; i < Metadata.Parameters.Count; i++) if (Metadata.Parameters[i] == name) return i + 1;
        return 0;
    }

    // Binding edits only facade-owned values. No worker dispatch or engine lock is needed.
    public ResultCode BindNull(int index) => BindValue(index, SqlValue.Null);
    public ResultCode Bind(int index, long value) => BindValue(index, SqlValue.FromInteger(value));
    public ResultCode Bind(int index, double value) => BindValue(index, SqlValue.FromReal(value));
    public ResultCode BindText(int index, string value) => BindValue(index, SqlValue.FromText(value));
    public ResultCode BindText(int index, ReadOnlySpan<byte> value) => BindValue(index, SqlValue.FromText(value));
    public ResultCode BindBlob(int index, ReadOnlySpan<byte> value) => BindValue(index, SqlValue.FromBlob(value));
    public ResultCode BindZeroBlob(int index, long length) => length < 0 || length > _database.ValueLimit
        ? ResultCode.TooBig : BindBlob(index, new byte[(int)length]);
    public ResultCode BindValue(int index, SqlValue value)
    {
        lock (_database.Executor.Sync)
        {
            if (_pending || _busy || _finalized || _finalize is not null || _session?.Ended == true) return ResultCode.Misuse;
            if ((uint)(index - 1) >= _bindings.Length) return ResultCode.Range;
            if (value.ByteLength > _database.ValueLimit) { _bindings[index - 1] = SqlValue.Null; _dirty = true; return ResultCode.TooBig; }
            _bindings[index - 1] = value.OwnedCopy(); _dirty = true; return ResultCode.Ok;
        }
    }
    public ResultCode ClearBindings()
    {
        lock (_database.Executor.Sync)
        {
            if (_pending || _busy || _finalized || _finalize is not null) return ResultCode.Misuse;
            Array.Clear(_bindings); _dirty = true; return ResultCode.Ok;
        }
    }

    private async ValueTask<AsyncResult<T>> Operation<T>(Func<WorkResult<T>> action, CancellationToken token = default,
        long bytes = 0, Action? copyInput = null)
    {
        ValueTask<AsyncResult<T>> result;
        lock (_database.Executor.Sync)
        {
            if (_pending || _finalized || _finalize is not null) return _database.Rejected<T>(ResultCode.Misuse,
                DiagnosticOrigin.Lifetime, "Statement is closed or already has an outstanding operation.");
            _pending = true;
            try { result = _database.Schedule(Owner, action, token, bytes, copyInput: copyInput); }
            catch { _pending = false; throw; }
        }
        try
        {
            var completed = await result.ConfigureAwait(false);
            if (completed.Code == ResultCode.Interrupt && completed.Cancellation == CancellationObservation.NotStarted && _busy)
                await AbortAsync().ConfigureAwait(false);
            return completed;
        }
        finally { lock (_database.Executor.Sync) _pending = false; }
    }

    public ValueTask<AsyncResult<OwnedRow>> StepAsync(CancellationToken cancellationToken = default)
        => Operation(() =>
        {
            var code = StepCore();
            return new WorkResult<OwnedRow>(code, code == ResultCode.Row ? new(_statement) : null,
                Origin: _ownershipBusy ? DiagnosticOrigin.Ownership : DiagnosticOrigin.Engine);
        }, cancellationToken);

    /// <summary>Runs and resets a prepared statement in one worker request; no implicit transaction is added.</summary>
    public ValueTask<AsyncResult<IReadOnlyList<OwnedRow>>> RunAsync(IReadOnlyList<SqlValue>? parameters = null,
        long maximumResultBytes = 16 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        if (maximumResultBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumResultBytes));
        long bytes = checked(24L + AsyncDatabase.InputSize(string.Empty, parameters));
        SqlValue[] owned = [];
        return Operation(() => RunCore(owned, null, maximumResultBytes), cancellationToken, bytes,
            () => owned = AsyncDatabase.CopyParameters(parameters));
    }

    /// <summary>Amortizes dispatch across parameter sets. Earlier sets may have committed if a later set fails.</summary>
    public ValueTask<AsyncResult<IReadOnlyList<OwnedRow>>> RunBatchAsync(IReadOnlyList<SqlValue[]> parameterSets,
        long maximumResultBytes = 16 * 1024 * 1024, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(parameterSets);
        if (maximumResultBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumResultBytes));
        long inputBytes = 0;
        for (int i = 0; i < parameterSets.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(parameterSets[i]);
            inputBytes = checked(inputBytes + 24L + AsyncDatabase.InputSize(string.Empty, parameterSets[i]));
        }
        SqlValue[][] owned = [];
        return Operation(() => RunCore(null, owned, maximumResultBytes), cancellationToken, inputBytes, () =>
        {
            owned = new SqlValue[parameterSets.Count][];
            for (int i = 0; i < owned.Length; i++) owned[i] = AsyncDatabase.CopyParameters(parameterSets[i]);
        });
    }

    private WorkResult<IReadOnlyList<OwnedRow>> RunCore(SqlValue[]? single, SqlValue[][]? batch, long maximumResultBytes)
    {
        if (_busy) return new(ResultCode.Misuse);
        if (batch is { Length: 0 }) return new(ResultCode.Ok, Array.Empty<OwnedRow>());
        if (_cancelledExecution) return new(ResultCode.Interrupt, Array.Empty<OwnedRow>());
        if (!_database.Reserve(Owner, this)) return new(ResultCode.Busy, Array.Empty<OwnedRow>(), Origin: DiagnosticOrigin.Ownership);
        var rows = new List<OwnedRow>(); long bytes = 0; int completed = 0;
        ResultCode code = ResultCode.Ok; ErrorInfo? error = null, cleanup = null;
        try
        {
            // This request consumes every ROW and resets on the worker. One
            // reservation and the request's cancellation registration cover it.
            for (int set = 0; set < (batch?.Length ?? 1); set++)
            {
                var parameters = batch is null ? single! : batch[set];
                try
                {
                    _database.CheckCancellation();
                    AsyncDatabase.BindParameters(_statement, parameters);
                    parameters.CopyTo(_bindings, 0); _dirty = false;
                    while (true)
                    {
                        _database.CheckCancellation();
                        long schema = _statement.SchemaVersion;
                        code = _statement.Step();
                        if (schema != _statement.SchemaVersion) Volatile.Write(ref _metadata, ReadMetadata());
                        if (code != ResultCode.Row) break;
                        var row = new OwnedRow(_statement); bytes = checked(bytes + row.ByteSize);
                        if (bytes > maximumResultBytes) throw new EngineException(ResultCode.TooBig, "Batch result budget exceeded.");
                        rows.Add(row);
                    }
                    if (code != ResultCode.Done)
                    {
                        error = _database.Core!.LastError;
                        if (code == ResultCode.Interrupt) AbortCore();
                        break;
                    }
                    completed++; code = ResultCode.Ok;
                }
                catch (Exception failure) when (Database.IsEngineFailure(failure))
                { code = _database.Core!.Capture(failure); error = _database.Core.LastError; AbortCore(); break; }
                finally
                {
                    var reset = _statement.Reset();
                    if (reset != ResultCode.Ok && reset != code) cleanup = _database.Core!.LastError;
                }
            }
            return new(code, rows.AsReadOnly(), error, cleanup, completed);
        }
        finally { EndCancellation(); _busy = false; _database.Release(Owner, this); }
    }

    private ResultCode StepCore(bool retainCancellation = true)
    {
        _ownershipBusy = false;
        if (_cancelledExecution) return ResultCode.Interrupt;
        // Only the serialized worker changes ActiveExecution. A ROW already
        // owns this reservation; re-taking the admission lock adds no protection.
        if (!ReferenceEquals(_database.ActiveExecution, this) && !_database.Reserve(Owner, this))
        { _ownershipBusy = true; return ResultCode.Busy; }
        try
        {
            _database.CheckCancellation();
            if (_dirty)
            {
                for (int i = 0; i < _bindings.Length; i++)
                {
                    var binding = _statement.BindValue(i + 1, _bindings[i]);
                    if (binding != ResultCode.Ok) { _database.Release(Owner, this); return binding; }
                }
                _dirty = false;
            }
            long schema = _statement.SchemaVersion;
            if (!_busy) { _generation++; _abort = null; }
            var code = _statement.Step();
            if (schema != _statement.SchemaVersion) Volatile.Write(ref _metadata, ReadMetadata());
            _busy = code is ResultCode.Row or ResultCode.Busy;
            if (!_busy) { EndCancellation(); _database.Release(Owner, this); }
            else if (code == ResultCode.Row && retainCancellation) RetainCancellation();
            if (code == ResultCode.Interrupt) AbortCore();
            return code;
        }
        catch { AbortCore(); throw; }
    }

    internal ValueTask<AsyncResult<IReadOnlyList<OwnedRow>>> ReadBatchAsync(StreamOptions options, CancellationToken token)
        => Operation<IReadOnlyList<OwnedRow>>(() =>
        {
            var rows = new List<OwnedRow>(); long bytes = 0;
            while (rows.Count < options.BatchRows && bytes < options.BatchBytes)
            {
                var code = StepCore(retainCancellation: false);
                if (code != ResultCode.Row) return new(code, rows.AsReadOnly(),
                    Origin: _ownershipBusy ? DiagnosticOrigin.Ownership : DiagnosticOrigin.Engine);
                var row = new OwnedRow(_statement); rows.Add(row); bytes += row.ByteSize;
            }
            // The active request covers cancellation inside the batch. Retain
            // one registration only when handing a paused execution to the caller.
            RetainCancellation();
            return new(ResultCode.Row, rows.AsReadOnly());
        }, token);

    public ValueTask<AsyncResult<Unit>> ResetAsync() => Operation<Unit>(() =>
    {
        EndCancellation(); _cancelledExecution = false; _abort = null;
        var code = _statement.Reset(); _busy = false; _database.Release(Owner, this); return new(code);
    });

    internal ValueTask<AsyncResult<Unit>> AbortAsync()
    {
        lock (_database.Executor.Sync)
        {
            _abort ??= _database.Schedule<Unit>(Owner, () => new(AbortCore()), cleanup: true, control: true).AsTask();
            return new(_abort);
        }
    }

    private void EndCancellation() { lock (_database.Executor.Sync) { _generation++; _executionCancellation.Unregister(); } }
    private void RetainCancellation()
    {
        _executionCancellation.Unregister();
        var token = _database.ActiveRequest?.Token ?? default;
        if (!token.CanBeCanceled) return;
        RegisterExecutionCancellation(token);
    }

    private void RegisterExecutionCancellation(CancellationToken token)
    {
        long generation = _generation;
        _executionCancellation = token.UnsafeRegister(_ =>
        {
            lock (_database.Executor.Sync)
            {
                if (generation != _generation || !_busy || _finalized) return;
                if (_database.ActiveRequest is { } active && ReferenceEquals(active.Owner, Owner))
                { active.CancellationObserved = true; _database.Core!.Interrupt(); }
                _abort ??= _database.Schedule<Unit>(Owner, () =>
                {
                    if (generation != _generation || !_busy) return new(ResultCode.Ok);
                    return new(AbortCore());
                }, cleanup: true, control: true).AsTask();
            }
        }, null);
    }

    private ResultCode AbortCore()
    {
        EndCancellation(); _cancelledExecution = true;
        var code = _statement.AbortAsyncExecution(); _busy = false; _database.Release(Owner, this); return code;
    }

    public ValueTask<AsyncResult<IReadOnlyList<QueryPlanEntry>>> GetQueryPlanAsync(CancellationToken cancellationToken = default)
        => Operation<IReadOnlyList<QueryPlanEntry>>(() =>
        {
            ApplyIdleBindings();
            return new(ResultCode.Ok, Array.AsReadOnly(_statement.GetQueryPlan().ToArray()));
        }, cancellationToken);
    public ValueTask<AsyncResult<string>> GetExpandedSqlAsync(CancellationToken cancellationToken = default)
        => Operation(() =>
        {
            ApplyIdleBindings();
            return new WorkResult<string>(ResultCode.Ok, _statement.ExpandedSql);
        }, cancellationToken);
    private void ApplyIdleBindings()
    {
        if (!_dirty) return;
        AsyncDatabase.BindParameters(_statement, _bindings); _dirty = false;
    }
    public ValueTask<AsyncResult<IReadOnlyList<ColumnMetadata>>> GetColumnMetadataAsync(CancellationToken cancellationToken = default)
        => Operation<IReadOnlyList<ColumnMetadata>>(() => new(ResultCode.Ok,
            Array.AsReadOnly(Enumerable.Range(0, _statement.ColumnCount).Select(_statement.GetColumnMetadata).ToArray())), cancellationToken);
    public ValueTask<AsyncResult<long>> GetStatusAsync(StatementStatus status, bool reset = false,
        CancellationToken cancellationToken = default) => Operation(() => new WorkResult<long>(ResultCode.Ok,
            _statement.GetStatus(status, reset)), cancellationToken);

    ResultCode IAsyncChild.CloseCore(bool abort) => CloseCore(abort);
    private ResultCode CloseCore(bool abort)
    {
        if (_finalized) return ResultCode.Ok;
        if (abort) AbortCore();
        EndCancellation();
        var code = _statement.FinalizeStatement();
        _finalized = true; _busy = false; Array.Clear(_bindings);
        _session?.Children.Remove(this); _database.Release(Owner, this); _database.CheckPhysicalClose();
        return code;
    }

    public ValueTask<AsyncResult<Unit>> FinalizeAsync()
    {
        lock (_database.Executor.Sync)
        {
            if (_database.InCallback) return ValueTask.FromResult(_database.Rejected<Unit>(ResultCode.Misuse,
                DiagnosticOrigin.Ownership, "A callback cannot asynchronously finalize its connection's statements."));
            if (_finalize is not null) return new(_finalize);
            if (_finalized) return ValueTask.FromResult(new AsyncResult<Unit>(ResultCode.Ok, default, null,
                OperationSnapshot.Empty, CancellationObservation.None, OperationEffects.None));
            _finalize = _database.Schedule<Unit>(Owner, () => new(CloseCore(false)), cleanup: true).AsTask();
            return new(_finalize);
        }
    }
    public async ValueTask DisposeAsync() => (await FinalizeAsync().ConfigureAwait(false)).ThrowIfFailed();
}
