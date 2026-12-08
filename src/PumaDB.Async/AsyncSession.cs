using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Async;

public sealed partial class AsyncDatabase
{
    public async Task<AsyncSession> BeginSessionAsync(CancellationToken cancellationToken = default)
    {
        var result = await Schedule<AsyncSession>(null, () =>
        {
            var session = new AsyncSession(this);
            Core!.RetainMaintenance();
            lock (Executor.Sync) Reservation = session;
            return new(ResultCode.Ok, session);
        }, cancellationToken).ConfigureAwait(false);
        return result.ThrowIfFailed()!;
    }

    public async Task<AsyncTransaction> BeginTransactionAsync(TransactionMode mode = TransactionMode.Deferred,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        var result = await Schedule<AsyncTransaction>(null, () =>
        {
            var transaction = new AsyncTransaction(this);
            Core!.RetainMaintenance();
            lock (Executor.Sync) Reservation = transaction;
            try
            {
                var begin = ExecuteCore("BEGIN " + mode.ToString().ToUpperInvariant(), transaction);
                if (begin.Code != ResultCode.Ok)
                {
                    transaction.EndCore(true);
                    return new(begin.Code, Error: begin.Error);
                }
                return new(ResultCode.Ok, transaction);
            }
            catch { transaction.EndCore(true); throw; }
        }, cancellationToken).ConfigureAwait(false);
        return result.ThrowIfFailed()!;
    }
}

/// <summary>Explicit connection reservation across application awaits; disposal rolls back an open transaction.</summary>
public class AsyncSession : IAsyncDisposable
{
    internal readonly AsyncDatabase Database;
    internal readonly HashSet<IAsyncChild> Children = [];
    internal bool Ended;
    private Task<AsyncResult<Unit>>? _dispose;
    internal AsyncSession(AsyncDatabase database) => Database = database;

    public ValueTask<AsyncResult<PreparedStatementInfo>> PrepareAsync(string sql, PrepareOptions options = default,
        CancellationToken cancellationToken = default) => Database.Prepare(sql, options, this, cancellationToken);
    public ValueTask<AsyncResult<ExecutionSummary>> TryExecuteAsync(string sql,
        Func<OwnedRow, IReadOnlyList<string>, bool>? rowCallback = null, CancellationToken cancellationToken = default)
        => Database.Execute(sql, this, rowCallback, cancellationToken);
    public async Task<ExecutionSummary> ExecuteAsync(string sql, CancellationToken cancellationToken = default)
        => (await TryExecuteAsync(sql, cancellationToken: cancellationToken).ConfigureAwait(false)).ThrowIfFailed()!;
    public Task<IReadOnlyList<OwnedRow>> QueryAsync(string sql, IReadOnlyList<SqlValue>? parameters = null,
        long maximumResultBytes = 16 * 1024 * 1024, CancellationToken cancellationToken = default)
        => Database.Query(sql, parameters, maximumResultBytes, this, cancellationToken);
    public IAsyncEnumerable<OwnedRow> StreamAsync(string sql, IReadOnlyList<SqlValue>? parameters = null,
        StreamOptions? options = null, CancellationToken cancellationToken = default)
        => Database.Stream(sql, parameters, options ?? new(), this, cancellationToken);
    public ValueTask<AsyncResult<AsyncBlob>> OpenBlobAsync(string table, string column, long rowid, bool writable = false,
        string schema = "main", CancellationToken cancellationToken = default)
        => Database.OpenBlob(table, column, rowid, writable, schema, this, cancellationToken);

    private static string Identifier(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (name.Contains('\0')) throw new ArgumentException("Savepoint name contains NUL.", nameof(name));
        return "\"" + name.Replace("\"", "\"\"") + "\"";
    }
    public Task<ExecutionSummary> SavepointAsync(string name, CancellationToken cancellationToken = default)
        => ExecuteAsync("SAVEPOINT " + Identifier(name), cancellationToken);
    public Task<ExecutionSummary> ReleaseSavepointAsync(string name, CancellationToken cancellationToken = default)
        => ExecuteAsync("RELEASE " + Identifier(name), cancellationToken);
    public Task<ExecutionSummary> RollbackToAsync(string name, CancellationToken cancellationToken = default)
        => ExecuteAsync("ROLLBACK TO " + Identifier(name), cancellationToken);

    internal ResultCode EndCore(bool rollback)
    {
        if (Ended) return ResultCode.Ok;
        ResultCode result = ResultCode.Ok;
        try
        {
            foreach (var child in Children.ToArray())
            {
                try
                {
                    var code = child.CloseCore(rollback);
                    if (code != ResultCode.Ok) { result = code; Database.Core!.AsyncCleanupError ??= Database.Core.LastError; }
                }
                catch (Exception error) when (PumaDB.Api.Database.IsEngineFailure(error))
                { result = Database.Core!.Capture(error); Database.Core.AsyncCleanupError ??= Database.Core.LastError; }
            }
            if (rollback && !Database.Core!.AutoCommit) Database.Core.RollbackTransaction();
        }
        finally
        {
            Ended = true;
            lock (Database.Executor.Sync)
            { if (ReferenceEquals(Database.Reservation, this)) Database.Reservation = null; Database.ActiveExecution = null; }
            Database.Core!.ReleaseMaintenance();
            Database.CheckPhysicalClose();
        }
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        Task<AsyncResult<Unit>> task;
        lock (Database.Executor.Sync)
        {
            if (Database.InCallback) throw new InvalidOperationException("A callback cannot asynchronously dispose its session.");
            if (_dispose is not null) task = _dispose;
            else
            {
                if (Ended) return;
                task = _dispose = Database.Schedule<Unit>(this, () => new(EndCore(true)), cleanup: true).AsTask();
            }
        }
        (await task.ConfigureAwait(false)).ThrowIfFailed();
    }
}

public sealed class AsyncTransaction : AsyncSession
{
    internal AsyncTransaction(AsyncDatabase database) : base(database) { }
    public ValueTask<AsyncResult<ExecutionSummary>> TryCommitAsync(CancellationToken cancellationToken = default)
        => Database.Schedule(this, () =>
        {
            var result = Database.ExecuteCore("COMMIT", this);
            if (result.Code == ResultCode.Ok || Database.Core!.AutoCommit)
            {
                var cleanup = EndCore(false);
                if (cleanup != ResultCode.Ok) result = result with { Code = cleanup, CleanupError = Database.Core!.AsyncCleanupError };
            }
            return result;
        }, cancellationToken);
    public async Task<ExecutionSummary> CommitAsync(CancellationToken cancellationToken = default)
        => (await TryCommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailed()!;
    public ValueTask<AsyncResult<Unit>> TryRollbackAsync()
        => Database.Schedule<Unit>(this, () => new(EndCore(true)), cleanup: true);
    public async Task RollbackAsync() => (await TryRollbackAsync().ConfigureAwait(false)).ThrowIfFailed();
}
