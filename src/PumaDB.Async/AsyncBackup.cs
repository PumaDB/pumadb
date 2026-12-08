using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.Async;

public sealed partial class AsyncDatabase
{
    public ValueTask<AsyncResult<AsyncBackup>> BeginBackupAsync(AsyncDatabase destination, string sourceSchema = "main",
        string destinationSchema = "main", CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (destination == this || destination.Executor != Executor)
            throw new ArgumentException("Backup requires distinct connections sharing an AsyncExecutor.", nameof(destination));
        lock (Executor.Sync)
        {
            if (cancellationToken.IsCancellationRequested) return ValueTask.FromResult(Rejected<AsyncBackup>(ResultCode.Interrupt,
                DiagnosticOrigin.Engine, "Cancelled before backup admission.", CancellationObservation.NotStarted));
            if (Reservation is not null || destination.Reservation is not null || Running || destination.Running ||
                Pending.Count != 0 || destination.Pending.Count != 0 || Closing || destination.Closing)
                return ValueTask.FromResult(Rejected<AsyncBackup>(ResultCode.Busy, DiagnosticOrigin.Ownership,
                    "Both backup connections must be idle and unreserved."));
            var backup = new AsyncBackup(this, destination);
            Reservation = destination.Reservation = backup;
            return Start();
            async ValueTask<AsyncResult<AsyncBackup>> Start()
            {
                bool succeeded = false;
                try
                {
                    var result = await Schedule<AsyncBackup>(backup, () =>
                    {
                        CheckCancellation();
                        var opened = Core!.TryBeginBackup(destination.Core!, sourceSchema, destinationSchema);
                        if (opened.Backup is null) return new(opened.Code, Error: opened.Error);
                        backup.SetHandle(opened.Backup);
                        return new(ResultCode.Ok, backup);
                    }, cancellationToken, second: destination).ConfigureAwait(false);
                    succeeded = result.Succeeded;
                    return result;
                }
                finally { if (!succeeded) backup.ReleaseOwners(); }
            }
        }
    }

    public async Task BackupToAsync(AsyncDatabase destination, int pagesPerStep = 128,
        string sourceSchema = "main", string destinationSchema = "main", CancellationToken cancellationToken = default)
    {
        if (pagesPerStep < 1) throw new ArgumentOutOfRangeException(nameof(pagesPerStep));
        var opened = await BeginBackupAsync(destination, sourceSchema, destinationSchema, cancellationToken).ConfigureAwait(false);
        await using var backup = opened.ThrowIfFailed()!;
        while (true)
        {
            var step = await backup.StepAsync(pagesPerStep, cancellationToken).ConfigureAwait(false);
            step.ThrowIfFailed();
            if (step.Code == ResultCode.Done) break;
        }
        (await backup.FinishAsync().ConfigureAwait(false)).ThrowIfFailed();
    }
}

public sealed class AsyncBackup : IAsyncDisposable
{
    private readonly AsyncDatabase _source, _destination;
    private BackupSession? _backup;
    private bool _finished, _pending;
    private Task<AsyncResult<Unit>>? _finish;
    internal AsyncBackup(AsyncDatabase source, AsyncDatabase destination) { _source = source; _destination = destination; }
    internal void SetHandle(BackupSession backup) => _backup = backup;
    internal void ReleaseOwners()
    {
        lock (_source.Executor.Sync)
        {
            if (ReferenceEquals(_source.Reservation, this)) _source.Reservation = null;
            if (ReferenceEquals(_destination.Reservation, this)) _destination.Reservation = null;
        }
    }

    public async ValueTask<AsyncResult<BackupProgress>> StepAsync(int pages = 128, CancellationToken cancellationToken = default)
    {
        ValueTask<AsyncResult<BackupProgress>> request;
        lock (_source.Executor.Sync)
        {
            if (_finished || _pending || _finish is not null) return _source.Rejected<BackupProgress>(ResultCode.Misuse,
                DiagnosticOrigin.Lifetime, "Backup has finished or has outstanding work.");
            _pending = true;
            request = _source.Schedule(this, () =>
            {
                try
                {
                    _source.CheckCancellation();
                    var code = _backup!.TryStep(pages);
                    var progress = new BackupProgress(_backup.PageCount, _backup.RemainingPages, _backup.Complete);
                    if (code is not (ResultCode.Ok or ResultCode.Done or ResultCode.Busy or ResultCode.Locked)) FinishCore();
                    return new WorkResult<BackupProgress>(code, progress, _destination.Core!.LastError);
                }
                catch { FinishCore(); throw; }
            }, cancellationToken, second: _destination);
        }
        try { return await request.ConfigureAwait(false); }
        finally { lock (_source.Executor.Sync) _pending = false; }
    }

    private ResultCode FinishCore()
    {
        if (_finished) return ResultCode.Ok;
        try { return _backup!.Finish(); }
        finally
        {
            _finished = true; ReleaseOwners();
            _source.CheckPhysicalClose(); _destination.CheckPhysicalClose();
        }
    }
    public ValueTask<AsyncResult<Unit>> FinishAsync()
    {
        lock (_source.Executor.Sync)
        {
            if (_source.InCallback || _destination.InCallback) return ValueTask.FromResult(_source.Rejected<Unit>(ResultCode.Misuse,
                DiagnosticOrigin.Ownership, "A callback cannot asynchronously finish its backup."));
            _finish ??= _source.Schedule<Unit>(this, () => new(FinishCore()), cleanup: true, second: _destination).AsTask();
            return new(_finish);
        }
    }
    public async ValueTask DisposeAsync() => (await FinishAsync().ConfigureAwait(false)).ThrowIfFailed();
}
