using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Async;

/// <summary>An exclusively owned synchronous engine connection executed by bounded workers.</summary>
public sealed partial class AsyncDatabase : IAsyncDisposable
{
    internal readonly AsyncExecutor Executor;
    internal Database? Core;
    internal readonly LinkedList<AsyncExecutor.Request> Pending = [];
    internal AsyncExecutor.Request? ActiveRequest;
    internal bool Running;
    internal bool Ready;
    internal long InputBytes;
    internal int WorkerThread;
    internal int ValueLimit = 1_000_000_000;
    internal bool InCallback => WorkerThread == Environment.CurrentManagedThreadId;
    internal object? Reservation;
    internal object? ActiveExecution;
    internal bool Closing, Closed;
    private bool _detached;
    private Task<AsyncResult<Unit>>? _closeRequest;
    private Task<AsyncResult<Unit>>? _strictClose;
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private OperationSnapshot _snapshot = OperationSnapshot.Empty;
    private Exception? _closeFailure;
    private string? _preflightSql;
    private byte[]? _preflightBytes;
    private long _preflightLimitsRevision;
    private AsyncDatabase(AsyncExecutor executor) { Executor = executor; executor.Attach(); }

    public static ValueTask<AsyncResult<AsyncDatabase>> TryOpenAsync(string filename, DatabaseOptions? options = null,
        AsyncExecutor? executor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filename);
        if (cancellationToken.IsCancellationRequested) return ValueTask.FromResult(NotOpened(ResultCode.Interrupt,
            "Cancelled before opening.", CancellationObservation.NotStarted));
        var database = new AsyncDatabase(executor ?? AsyncExecutor.Default);
        return OpenCore();
        async ValueTask<AsyncResult<AsyncDatabase>> OpenCore()
        {
            bool succeeded = false;
            try
            {
                var result = await database.Schedule(null, () =>
                {
                    var opened = Database.TryOpen(filename, options);
                    if (opened.Database is null) return new WorkResult<AsyncDatabase>(opened.Code, Error: opened.Error);
                    database.Core = opened.Database;
                    database.Core.ClaimAsyncOwnership();
                    if (cancellationToken.IsCancellationRequested)
                    {
                        database.Core.Dispose();
                        return new(ResultCode.Interrupt);
                    }
                    return new(ResultCode.Ok, database);
                }, cancellationToken, Encoding.UTF8.GetByteCount(filename)).ConfigureAwait(false);
                succeeded = result.Succeeded;
                return result;
            }
            finally { if (!succeeded) database.Detach(); }
        }
    }

    private static AsyncResult<AsyncDatabase> NotOpened(ResultCode code, string message, CancellationObservation cancellation)
        => new(code, null, new(code, message), OperationSnapshot.Empty, cancellation, OperationEffects.None);

    public static async Task<AsyncDatabase> OpenAsync(string filename, DatabaseOptions? options = null,
        AsyncExecutor? executor = null, CancellationToken cancellationToken = default)
        => (await TryOpenAsync(filename, options, executor, cancellationToken).ConfigureAwait(false)).ThrowIfFailed()!;

    internal (ResultCode Code, DiagnosticOrigin Origin, string Message)? AdmissionFailure(object? owner, bool cleanup, bool dispatch = false)
    {
        if (!dispatch && WorkerThread == Environment.CurrentManagedThreadId)
            return (ResultCode.Misuse, DiagnosticOrigin.Ownership, "An engine callback cannot enqueue work on its executing connection.");
        if (Closed) return (ResultCode.Misuse, DiagnosticOrigin.Lifetime, "Connection is closed.");
        if (!dispatch && Closing && !cleanup && owner is null)
            return (ResultCode.Misuse, DiagnosticOrigin.Lifetime, "Connection is closing.");
        if (owner is AsyncSession { Ended: true }) return (ResultCode.Misuse, DiagnosticOrigin.Lifetime, "Session has ended.");
        if (Reservation is not null && !ReferenceEquals(Reservation, owner) && !cleanup)
            return (ResultCode.Busy, DiagnosticOrigin.Ownership, "Connection is reserved by an execution or transaction.");
        return null;
    }

    internal ValueTask<AsyncResult<T>> Schedule<T>(object? owner, Func<WorkResult<T>> work,
        CancellationToken token = default, long bytes = 0, bool cleanup = false, Action? copyInput = null,
        AsyncDatabase? second = null, bool control = false) => Executor.Submit(this, owner, work, token, bytes, cleanup, copyInput, second, control);

    internal AsyncResult<T> Rejected<T>(ResultCode code, DiagnosticOrigin origin, string message,
        CancellationObservation cancellation = CancellationObservation.None)
        => new(code, default, new(code, message), _snapshot, cancellation, OperationEffects.None, origin);

    internal AsyncResult<T> Capture<T>(WorkResult<T> value, bool cancelled, AsyncDatabase? second)
    {
        if (Core is not null)
        {
            ValueLimit = Core.Limits.ValueLength;
            // Snapshots are immutable. Reuse the prior map/result when nothing
            // changed, rather than allocating a dictionary after every read.
            var transactions = _snapshot.Transactions;
            bool same = transactions.Count == Core.Schemas.Count;
            if (same)
            {
                foreach (var schema in Core.Schemas)
                {
                    if (!transactions.TryGetValue(schema.Key, out var state) ||
                        state != (TransactionState)(int)schema.Value.Pager.TransactionState)
                    { same = false; break; }
                }
            }
            if (!same)
            {
                var updated = new Dictionary<string, TransactionState>(Core.Schemas.Count);
                foreach (var schema in Core.Schemas)
                    updated.Add(schema.Key, (TransactionState)(int)schema.Value.Pager.TransactionState);
                transactions = new ReadOnlyDictionary<string, TransactionState>(updated);
            }
            if (!same || _snapshot.Changes != Core.Changes || _snapshot.TotalChanges != Core.TotalChanges ||
                _snapshot.LastInsertRowId != Core.LastInsertRowId || _snapshot.AutoCommit != Core.AutoCommit)
                _snapshot = new(Core.Changes, Core.TotalChanges, Core.LastInsertRowId, Core.AutoCommit, transactions);
        }
        var source = Core?.AsyncPublications ?? [];
        var destination = second?.Core?.AsyncPublications ?? [];
        IReadOnlyList<SchemaPublication> publications = Array.Empty<SchemaPublication>();
        if (source.Length + destination.Length != 0)
        {
            var updated = new SchemaPublication[source.Length + destination.Length];
            int at = 0;
            foreach (var item in source)
                updated[at++] = new(item.Schema, item.Published ? PublicationState.Published : PublicationState.Indeterminate);
            foreach (var item in destination)
                updated[at++] = new("destination:" + item.Schema, item.Published ? PublicationState.Published : PublicationState.Indeterminate);
            publications = Array.AsReadOnly(updated);
        }
        var effects = publications.Count == 0 && value.CompletedStatements == 0 && value.ConsumedUtf8Bytes == 0 && _snapshot.AutoCommit
            ? OperationEffects.None
            : new OperationEffects(publications, value.CompletedStatements, value.ConsumedUtf8Bytes, !_snapshot.AutoCommit);
        var error = value.Error ?? (value.Code is ResultCode.Ok or ResultCode.Row or ResultCode.Done ? null : Core?.LastError);
        error ??= value.Code is ResultCode.Ok or ResultCode.Row or ResultCode.Done ? null : new ErrorInfo(value.Code, EngineInfo.ErrorString(value.Code));
        if (Core?.AsyncClosed == true && value.Code is not (ResultCode.Ok or ResultCode.Row or ResultCode.Done))
            _closeFailure ??= new AsyncDatabaseException(value.Code, error?.Message ?? EngineInfo.ErrorString(value.Code),
                _snapshot, effects, value.CleanupError ?? Core.AsyncCleanupError);
        return new(value.Code, value.Value, error, _snapshot,
            !cancelled ? CancellationObservation.None : value.Code is ResultCode.Ok or ResultCode.Done or ResultCode.Row
                ? CancellationObservation.TooLate : CancellationObservation.ObservedDuringExecution,
            effects, value.Origin, CleanupError: value.CleanupError ?? Core?.AsyncCleanupError);
    }

    internal void CheckCancellation()
    {
        if (ActiveRequest?.Token.IsCancellationRequested == true)
            throw new EngineException(ResultCode.Interrupt, "interrupted");
    }

    internal bool Reserve(object owner, object execution)
    {
        lock (Executor.Sync)
        {
            if (Reservation is not null && !ReferenceEquals(Reservation, owner) ||
                ActiveExecution is not null && !ReferenceEquals(ActiveExecution, execution)) return false;
            Reservation = owner; ActiveExecution = execution; return true;
        }
    }

    internal void Release(object owner, object execution)
    {
        lock (Executor.Sync)
        {
            if (ReferenceEquals(ActiveExecution, execution)) ActiveExecution = null;
            if (ReferenceEquals(Reservation, owner) && owner is not AsyncSession) Reservation = null;
        }
    }

    public void Interrupt() { lock (Executor.Sync) Core?.Interrupt(); }

    public ValueTask<AsyncResult<PreparedStatementInfo>> PrepareAsync(string sql, PrepareOptions options = default,
        CancellationToken cancellationToken = default) => Prepare(sql, options, null, cancellationToken);

    internal ValueTask<AsyncResult<PreparedStatementInfo>> Prepare(string sql, PrepareOptions options,
        AsyncSession? session, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return Schedule(session, () => PrepareCore(sql, options, session), token, Encoding.UTF8.GetByteCount(sql));
    }

    public ValueTask<AsyncResult<PreparedStatementInfo>> PrepareUtf8Async(ReadOnlyMemory<byte> sql,
        PrepareOptions options = default, CancellationToken cancellationToken = default)
    {
        byte[] owned = [];
        return Schedule(null, () => WrapPrepared(Core!.Prepare(owned, options), null), cancellationToken,
            sql.Length, copyInput: () => owned = sql.ToArray());
    }

    private WorkResult<PreparedStatementInfo> PrepareCore(string sql, PrepareOptions options, AsyncSession? session)
    {
        CheckCancellation();
        return WrapPrepared(Core!.Prepare(sql, options), session);
    }

    private WorkResult<PreparedStatementInfo> WrapPrepared(PrepareResult result, AsyncSession? session)
    {
        if (result.Code != ResultCode.Ok) return new(result.Code, Error: Core!.LastError);
        if (result.Statement is { } statement && session is null && IsTransactionControl(statement.Parsed))
        {
            statement.FinalizeStatement();
            return new(ResultCode.Misuse, Error: new(ResultCode.Misuse, "Transaction SQL requires an AsyncSession."));
        }
        var child = result.Statement is null ? null : new AsyncStatement(this, result.Statement, session);
        if (child is not null) session?.Children.Add(child);
        return new(ResultCode.Ok, new(child, result.ConsumedUtf8Bytes));
    }

    internal static bool IsTransactionControl(ParsedSqlStatement parsed) => parsed.Tokens.Count != 0 &&
        parsed.Tokens[0].Kind is SqlTokenKind.BEGIN or SqlTokenKind.COMMIT or SqlTokenKind.END or
            SqlTokenKind.ROLLBACK or SqlTokenKind.SAVEPOINT or SqlTokenKind.RELEASE;

    private byte[] Preflight(string sql)
    {
        // Parse the whole script before its first effect, including CREATE TRIGGER
        // bodies and comments; textual keyword matching is not a SQL boundary.
        CheckCancellation();
        if (_preflightBytes is not null && _preflightLimitsRevision == Core!.Limits.Revision &&
            string.Equals(sql, _preflightSql, StringComparison.Ordinal)) return _preflightBytes;
        byte[] bytes = Encoding.UTF8.GetBytes(sql);
        for (int offset = 0; offset < bytes.Length;)
        {
            CheckCancellation();
            var parsed = SqlParser.ParseForExecution(Encoding.UTF8.GetString(bytes.AsSpan(offset)), Core!.Limits);
            if (IsTransactionControl(parsed)) throw new EngineException(ResultCode.Misuse, "Transaction SQL requires an AsyncSession.");
            if (parsed.TailOffset <= 0) break;
            offset += parsed.TailOffset;
        }
        // Cache only validation and owned input, never compiled statements or
        // authorizer decisions. Real preparation still runs for every execution.
        if (bytes.Length <= 16 * 1024)
        {
            _preflightSql = sql; _preflightBytes = bytes;
            _preflightLimitsRevision = Core!.Limits.Revision;
        }
        else { _preflightSql = null; _preflightBytes = null; }
        return bytes;
    }

    public ValueTask<AsyncResult<ExecutionSummary>> TryExecuteAsync(string sql,
        Func<OwnedRow, IReadOnlyList<string>, bool>? rowCallback = null, CancellationToken cancellationToken = default)
        => Execute(sql, null, rowCallback, cancellationToken);

    internal ValueTask<AsyncResult<ExecutionSummary>> Execute(string sql, AsyncSession? session,
        Func<OwnedRow, IReadOnlyList<string>, bool>? rowCallback, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return Schedule(session, () => ExecuteCore(sql, session, rowCallback), token, Encoding.UTF8.GetByteCount(sql));
    }

    internal WorkResult<ExecutionSummary> ExecuteCore(string sql, AsyncSession? session,
        Func<OwnedRow, IReadOnlyList<string>, bool>? callback = null)
    {
        if (ActiveExecution is not null) return new(ResultCode.Busy, Origin: DiagnosticOrigin.Ownership);
        byte[] bytes = session is null ? Preflight(sql) : Encoding.UTF8.GetBytes(sql);
        int offset = 0, completed = 0;
        ResultCode code = ResultCode.Ok;
        ErrorInfo? error = null, cleanup = null;
        while (offset < bytes.Length)
        {
            Statement? statement = null;
            try
            {
                CheckCancellation();
                var prepared = Core!.Prepare(bytes.AsSpan(offset)); statement = prepared.Statement;
                code = prepared.Code;
                if (code != ResultCode.Ok) { error = Core.LastError; break; }
                if (statement is not null)
                {
                    string[]? columns = null;
                    while (true)
                    {
                        CheckCancellation(); code = statement.Step();
                        if (code != ResultCode.Row) break;
                        if (callback is not null)
                        {
                            columns ??= Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName).ToArray();
                            bool proceed;
                            try { proceed = callback(new(statement), Array.AsReadOnly(columns)); }
                            catch (Exception failure) { throw new EngineException(ResultCode.Abort, "Row callback failed: " + failure.Message); }
                            if (!proceed) throw new EngineException(ResultCode.Abort, "query aborted");
                        }
                    }
                    if (code != ResultCode.Done) { error = Core.LastError; break; }
                    completed++;
                }
                if (prepared.ConsumedUtf8Bytes <= 0) break;
                offset += prepared.ConsumedUtf8Bytes; code = ResultCode.Ok;
            }
            catch (Exception failure) when (Database.IsEngineFailure(failure))
            { code = Core!.Capture(failure); error = Core.LastError; break; }
            finally
            {
                if (statement is not null)
                {
                    if (code == ResultCode.Interrupt) statement.AbortAsyncExecution();
                    var final = statement.FinalizeStatement();
                    if (final != ResultCode.Ok && final != code) cleanup = Core!.LastError ?? new(final, EngineInfo.ErrorString(final));
                }
            }
        }
        return new(code, new(completed, offset), error, cleanup, completed, offset);
    }

    public async Task<ExecutionSummary> ExecuteAsync(string sql, CancellationToken cancellationToken = default)
        => (await TryExecuteAsync(sql, cancellationToken: cancellationToken).ConfigureAwait(false)).ThrowIfFailed()!;

    public Task<IReadOnlyList<OwnedRow>> QueryAsync(string sql, IReadOnlyList<SqlValue>? parameters = null,
        long maximumResultBytes = 16 * 1024 * 1024, CancellationToken cancellationToken = default)
        => Query(sql, parameters, maximumResultBytes, null, cancellationToken);

    internal async Task<IReadOnlyList<OwnedRow>> Query(string sql, IReadOnlyList<SqlValue>? parameters,
        long maximumResultBytes, AsyncSession? session, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sql);
        if (maximumResultBytes < 1) throw new ArgumentOutOfRangeException(nameof(maximumResultBytes));
        SqlValue[] owned = [];
        var result = await Schedule(session, () => QueryCore(sql, owned, maximumResultBytes, session), token,
            InputSize(sql, parameters), copyInput: () => owned = CopyParameters(parameters)).ConfigureAwait(false);
        return result.ThrowIfFailed()!;
    }

    private WorkResult<IReadOnlyList<OwnedRow>> QueryCore(string sql, SqlValue[] parameters, long maximumBytes, AsyncSession? session)
    {
        if (ActiveExecution is not null) return new(ResultCode.Busy, Origin: DiagnosticOrigin.Ownership);
        CheckCancellation();
        var prepared = Core!.Prepare(sql);
        if (prepared.Code != ResultCode.Ok) return new(prepared.Code);
        using var statement = prepared.Statement;
        if (statement is null) return new(ResultCode.Ok, Array.Empty<OwnedRow>());
        if (session is null && IsTransactionControl(statement.Parsed)) return new(ResultCode.Misuse);
        BindParameters(statement, parameters);
        var rows = new List<OwnedRow>(); long bytes = 0;
        try
        {
            while (true)
            {
                CheckCancellation();
                var code = statement.Step();
                if (code != ResultCode.Row) return new(code == ResultCode.Done ? ResultCode.Ok : code, rows.AsReadOnly());
                var row = new OwnedRow(statement); bytes = checked(bytes + row.ByteSize);
                if (bytes > maximumBytes) throw new EngineException(ResultCode.TooBig, "Query result budget exceeded; use StreamAsync.");
                rows.Add(row);
            }
        }
        catch { statement.AbortAsyncExecution(); throw; }
    }

    internal static long InputSize(string sql, IReadOnlyList<SqlValue>? parameters)
    {
        long bytes = Encoding.UTF8.GetByteCount(sql);
        if (parameters is not null)
            for (int i = 0; i < parameters.Count; i++) bytes = checked(bytes + 32L + parameters[i].ByteLength);
        return bytes;
    }
    internal static SqlValue[] CopyParameters(IReadOnlyList<SqlValue>? parameters)
    {
        if (parameters is null || parameters.Count == 0) return [];
        var result = new SqlValue[parameters.Count];
        for (int i = 0; i < result.Length; i++) result[i] = parameters[i].OwnedCopy();
        return result;
    }
    internal static void BindParameters(Statement statement, IReadOnlyList<SqlValue> parameters)
    {
        if (parameters.Count != statement.ParameterCount) throw new ArgumentException("Provide every numbered binding.", nameof(parameters));
        for (int i = 0; i < parameters.Count; i++)
        {
            var code = statement.BindValue(i + 1, parameters[i]);
            if (code != ResultCode.Ok) throw new EngineException(code, EngineInfo.ErrorString(code));
        }
    }

    public IAsyncEnumerable<OwnedRow> StreamAsync(string sql, IReadOnlyList<SqlValue>? parameters = null,
        StreamOptions? options = null, CancellationToken cancellationToken = default)
        => Stream(sql, parameters, options ?? new(), null, cancellationToken);

    internal async IAsyncEnumerable<OwnedRow> Stream(string sql, IReadOnlyList<SqlValue>? parameters,
        StreamOptions options, AsyncSession? session, [EnumeratorCancellation] CancellationToken token)
    {
        options.Validate();
        SqlValue[] owned = CopyParameters(parameters);
        var prepared = await Prepare(sql, default, session, token).ConfigureAwait(false);
        await using var statement = prepared.ThrowIfFailed()!.Statement;
        if (statement is null) yield break;
        for (int i = 0; i < owned.Length; i++)
        {
            var code = statement.BindValue(i + 1, owned[i]);
            if (code != ResultCode.Ok) throw new EngineException(code, EngineInfo.ErrorString(code));
        }
        try
        {
            while (true)
            {
                var batch = await statement.ReadBatchAsync(options, token).ConfigureAwait(false);
                batch.ThrowIfFailed();
                foreach (var row in batch.Value!) yield return row;
                if (batch.Code == ResultCode.Done) break;
            }
        }
        finally { if (token.IsCancellationRequested) await statement.AbortAsync().ConfigureAwait(false); }
    }

    public ValueTask<AsyncResult<Unit>> TryCloseAsync()
    {
        lock (Executor.Sync)
        {
            if (InCallback) return ValueTask.FromResult(Rejected<Unit>(ResultCode.Misuse, DiagnosticOrigin.Ownership,
                "A callback cannot asynchronously close its executing connection."));
            if (Closed) return ValueTask.FromResult(new AsyncResult<Unit>(ResultCode.Ok, default, null, _snapshot,
                CancellationObservation.None, OperationEffects.None));
            if (_strictClose is { IsCompleted: false }) return new(_strictClose);
            Closing = true;
            _strictClose = Schedule<Unit>(null, () =>
            {
                var code = Reservation is not null ? ResultCode.Busy : Core!.TryClose();
                lock (Executor.Sync) { if (code == ResultCode.Busy) Closing = _closeRequest is not null; }
                if (Core!.AsyncClosed) PhysicalClose();
                return new(code);
            }, cleanup: true).AsTask();
            return new(_strictClose);
        }
    }

    public async ValueTask<CloseReceipt> CloseDeferredAsync()
    {
        Task<AsyncResult<Unit>> request;
        lock (Executor.Sync)
        {
            if (InCallback) throw new InvalidOperationException("A callback cannot asynchronously close its executing connection.");
            if (Closed) return new(_closed.Task);
            Closing = true;
            request = _closeRequest ??= Schedule<Unit>(null, () =>
            {
                Core!.Dispose(); CheckPhysicalClose(); return new(ResultCode.Ok);
            }, cleanup: true).AsTask();
        }
        (await request.ConfigureAwait(false)).ThrowIfFailed();
        return new(_closed.Task);
    }
    public async ValueTask DisposeAsync()
    {
        var receipt = await CloseDeferredAsync().ConfigureAwait(false);
        await receipt.Completion.ConfigureAwait(false);
    }
    internal void CheckPhysicalClose(Exception? failure = null)
    {
        if (Core?.AsyncClosed != true) return;
        _closeFailure ??= failure;
        PhysicalClose();
    }
    private void PhysicalClose() { lock (Executor.Sync) Closed = true; }
    internal void CompletePhysicalClose()
    {
        if (!Closed) return;
        Detach();
        if (_closeFailure is null) _closed.TrySetResult(); else _closed.TrySetException(_closeFailure);
    }
    private void Detach() { lock (Executor.Sync) { if (_detached) return; _detached = true; Executor.Detach(); } }
}
