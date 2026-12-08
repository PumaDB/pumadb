using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Async;

public sealed partial class AsyncDatabase
{
    public ValueTask<AsyncResult<CheckpointResult>> CheckpointAsync(CheckpointMode mode = CheckpointMode.Passive,
        string? schema = null, CancellationToken cancellationToken = default)
        => Schedule(null, () => { CheckCancellation(); var result = Core!.TryCheckpoint(mode, schema); return new WorkResult<CheckpointResult>(result.Code, result); }, cancellationToken);
    public ValueTask<AsyncResult<Unit>> FlushCacheAsync(CancellationToken cancellationToken = default)
        => Schedule<Unit>(null, () => { CheckCancellation(); return new(Core!.FlushCache()); }, cancellationToken);
    public ValueTask<AsyncResult<Unit>> ReleaseMemoryAsync(CancellationToken cancellationToken = default)
        => Schedule<Unit>(null, () => { Core!.ReleaseMemory(); return new(ResultCode.Ok); }, cancellationToken);
    public ValueTask<AsyncResult<byte[]>> SerializeAsync(string schema = "main", int maximumBytes = 64 * 1024 * 1024,
        CancellationToken cancellationToken = default)
        => Schedule(null, () => { CheckCancellation(); return new WorkResult<byte[]>(ResultCode.Ok, Core!.Serialize(schema, maximumBytes)); }, cancellationToken);

    public static async Task<AsyncDatabase> DeserializeAsync(ReadOnlyMemory<byte> image, DatabaseOptions? options = null,
        bool readOnly = false, int maximumBytes = 64 * 1024 * 1024, AsyncExecutor? executor = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var database = new AsyncDatabase(executor ?? AsyncExecutor.Default);
        byte[] owned = [];
        try
        {
            var result = await database.Schedule<AsyncDatabase>(null, () =>
            {
                database.Core = Database.Deserialize(owned, options, readOnly, maximumBytes);
                database.Core.ClaimAsyncOwnership();
                if (cancellationToken.IsCancellationRequested)
                { database.Core.Dispose(); return new(ResultCode.Interrupt); }
                return new(ResultCode.Ok, database);
            }, cancellationToken, image.Length, copyInput: () => owned = image.ToArray()).ConfigureAwait(false);
            return result.ThrowIfFailed()!;
        }
        catch { database.Detach(); throw; }
    }

    public ValueTask<AsyncResult<AsyncBlob>> OpenBlobAsync(string table, string column, long rowid, bool writable = false,
        string schema = "main", CancellationToken cancellationToken = default)
        => OpenBlob(table, column, rowid, writable, schema, null, cancellationToken);

    internal ValueTask<AsyncResult<AsyncBlob>> OpenBlob(string table, string column, long rowid, bool writable,
        string schema, AsyncSession? session, CancellationToken token) => Schedule<AsyncBlob>(session, () =>
    {
        if (ActiveExecution is not null) return new(ResultCode.Busy, Origin: DiagnosticOrigin.Ownership);
        CheckCancellation();
        var result = Core!.TryOpenBlob(table, column, rowid, writable, schema);
        if (result.Blob is null) return new(result.Code, Error: result.Error);
        var blob = new AsyncBlob(this, result.Blob, session);
        Reserve(blob.Owner, blob); session?.Children.Add(blob);
        return new(ResultCode.Ok, blob);
    }, token);
}

public sealed class AsyncBlob : IAsyncDisposable, IAsyncChild
{
    private readonly AsyncDatabase _database;
    private readonly BlobHandle _blob;
    private readonly AsyncSession? _session;
    private bool _closed;
    private Task<AsyncResult<Unit>>? _close;
    internal object Owner => (object?)_session ?? this;
    public int Length { get; private set; }
    public bool Writable { get; }
    internal AsyncBlob(AsyncDatabase database, BlobHandle blob, AsyncSession? session)
    { _database = database; _blob = blob; _session = session; Length = blob.Length; Writable = blob.Writable; }

    // The caller leases this Memory until completion; native pinning is limited
    // to the underlying synchronous syscall on the worker.
    public ValueTask<AsyncResult<Unit>> ReadAsync(long offset, Memory<byte> destination, CancellationToken cancellationToken = default)
        => Operation(() => _blob.TryRead(offset, destination.Span), cancellationToken, destination.Length);
    public ValueTask<AsyncResult<Unit>> WriteAsync(long offset, ReadOnlyMemory<byte> source, CancellationToken cancellationToken = default)
        => Operation(() => _blob.TryWrite(offset, source.Span), cancellationToken, source.Length);
    public ValueTask<AsyncResult<Unit>> ReopenAsync(long rowid, CancellationToken cancellationToken = default)
        => Operation(() => { var code = _blob.TryReopen(rowid); if (code == ResultCode.Ok) Length = _blob.Length; return code; }, cancellationToken);

    private ValueTask<AsyncResult<Unit>> Operation(Func<ResultCode> work, CancellationToken token, long bytes = 0)
        => _database.Schedule<Unit>(Owner, () =>
        {
            if (_closed) return new(ResultCode.Misuse);
            try
            {
                _database.CheckCancellation();
                var code = work();
                if (code == ResultCode.Interrupt) CloseCore(true);
                return new(code);
            }
            catch (EngineException error) when (error.Code == ResultCode.Interrupt) { CloseCore(true); throw; }
        }, token, bytes);

    ResultCode IAsyncChild.CloseCore(bool abort) => CloseCore(abort);
    private ResultCode CloseCore(bool abort)
    {
        if (_closed) return ResultCode.Ok;
        ResultCode code;
        try { code = abort ? _blob.AbortAsyncExecution() : _blob.Close(); }
        finally
        {
            _closed = true; _session?.Children.Remove(this);
            _database.Release(Owner, this); _database.CheckPhysicalClose();
        }
        return code;
    }
    public ValueTask<AsyncResult<Unit>> CloseAsync()
    {
        lock (_database.Executor.Sync)
        {
            if (_database.InCallback) return ValueTask.FromResult(_database.Rejected<Unit>(ResultCode.Misuse,
                DiagnosticOrigin.Ownership, "A callback cannot asynchronously close its connection's BLOBs."));
            if (_close is not null) return new(_close);
            if (_closed) return ValueTask.FromResult(new AsyncResult<Unit>(ResultCode.Ok, default, null,
                OperationSnapshot.Empty, CancellationObservation.None, OperationEffects.None));
            _close = _database.Schedule<Unit>(Owner, () => new(CloseCore(false)), cleanup: true).AsTask();
            return new(_close);
        }
    }
    public async ValueTask DisposeAsync() => (await CloseAsync().ConfigureAwait(false)).ThrowIfFailed();
}
