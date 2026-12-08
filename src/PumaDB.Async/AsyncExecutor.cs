using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.Async;

public sealed record AsyncExecutorOptions
{
    public int WorkerCount { get; init; } = 2;
    public int MaximumRequests { get; init; } = 128;
    public int MaximumRequestsPerConnection { get; init; } = 8;
    public long MaximumInputBytes { get; init; } = 16 * 1024 * 1024;
    public long MaximumInputBytesPerConnection { get; init; } = 4 * 1024 * 1024;
}

public readonly record struct ExecutorStatistics(int Workers, int Connections, int OutstandingRequests,
    long RetainedInputBytes, long CompletedRequests, long RejectedRequests);

/// <summary>Fixed blocking workers, bounded admission, and one engine call at a time per connection.</summary>
public sealed class AsyncExecutor : IAsyncDisposable
{
    private static readonly Lazy<AsyncExecutor> Shared = new(() => new());
    internal static AsyncExecutor Default => Shared.Value;
    internal readonly object Sync = new();
    internal readonly AsyncExecutorOptions Options;
    private readonly Queue<AsyncDatabase> _ready = new();
    private readonly Stack<Worker> _idle = new();
    private readonly Worker[] _workers;
    private int _connections, _requests;
    private long _bytes, _completed, _rejected;
    private bool _stopping;
    private Task? _dispose;

    public AsyncExecutor(AsyncExecutorOptions? options = null)
    {
        Options = options ?? new();
        if (Options.WorkerCount is < 1 or > 64 || Options.MaximumRequests < 1 ||
            Options.MaximumRequestsPerConnection < 1 || Options.MaximumInputBytes < 1 ||
            Options.MaximumInputBytesPerConnection < 1) throw new ArgumentOutOfRangeException(nameof(options));
        _workers = Enumerable.Range(0, Options.WorkerCount).Select(i => new Worker(this, i)).ToArray();
        foreach (var worker in _workers) worker.Thread.Start();
    }

    public ExecutorStatistics GetStatistics()
    {
        lock (Sync) return new(_workers.Length, _connections, _requests, _bytes, _completed, _rejected);
    }

    internal void Attach()
    {
        lock (Sync) { ObjectDisposedException.ThrowIf(_stopping, this); _connections++; }
    }
    internal void Detach() { lock (Sync) _connections--; }

    internal ValueTask<AsyncResult<T>> Submit<T>(AsyncDatabase database, object? owner, Func<WorkResult<T>> work,
        CancellationToken token, long bytes = 0, bool cleanup = false, Action? copyInput = null,
        AsyncDatabase? second = null, bool control = false)
    {
        lock (Sync)
        {
            if (token.IsCancellationRequested) return ValueTask.FromResult(database.Rejected<T>(ResultCode.Interrupt,
                DiagnosticOrigin.Engine, "Cancelled before admission.", CancellationObservation.NotStarted));
            var failure = database.AdmissionFailure(owner, cleanup, dispatch: control);
            if (failure is not null) return ValueTask.FromResult(database.Rejected<T>(failure.Value.Code,
                failure.Value.Origin, failure.Value.Message));
            if (second is not null && (second.Running || second.Pending.Count != 0))
                return ValueTask.FromResult(database.Rejected<T>(ResultCode.Busy, DiagnosticOrigin.Ownership,
                    "The backup destination has outstanding work."));
            if (_stopping || !cleanup && (_requests >= Options.MaximumRequests ||
                database.Pending.Count + (database.Running ? 1 : 0) >= Options.MaximumRequestsPerConnection ||
                bytes > Options.MaximumInputBytes - _bytes || bytes > Options.MaximumInputBytesPerConnection - database.InputBytes))
            {
                _rejected++;
                return ValueTask.FromResult(database.Rejected<T>(ResultCode.Busy, DiagnosticOrigin.SchedulerCapacity,
                    "The executor request or input budget is full."));
            }
            copyInput?.Invoke(); // Admission owns the budget before copying mutable inputs.
            if (second is not null) second.Running = true;
            var request = new Request<T>(database, owner, work, token, bytes, cleanup, second);
            request.Node = database.Pending.AddLast(request);
            _requests++; _bytes += bytes; database.InputBytes += bytes;
            MakeReady(database);
            request.Registration = token.UnsafeRegister(static state => ((Request)state!).Cancel(), request);
            return new(request.Completion.Task);
        }
    }

    private sealed class Worker
    {
        internal readonly AutoResetEvent Wake = new(false);
        internal readonly Thread Thread;
        internal Worker(AsyncExecutor executor, int index)
            => Thread = new(() => executor.Run(this)) { IsBackground = true, Name = $"PumaDB.Async {index + 1}" };
    }

    private void Run(Worker worker)
    {
        while (true)
        {
            Request? request = null;
            lock (Sync)
            {
                while (_ready.TryDequeue(out var database))
                {
                    database.Ready = false;
                    if (database.Running || database.Pending.First is null) continue;
                    request = database.Pending.First.Value;
                    database.Pending.RemoveFirst(); request.Node = null;
                    database.Running = true; request.Started = true;
                    break;
                }
                if (request is null)
                {
                    if (_stopping) return;
                    _idle.Push(worker);
                }
            }
            if (request is null) { worker.Wake.WaitOne(); continue; }
            request.Execute();
            request.Registration.Dispose();
            lock (Sync)
            {
                request.Database.Running = false;
                Release(request);
                MakeReady(request.Database);
            }
            request.Publish();
            request.Database.CompletePhysicalClose();
            request.Second?.CompletePhysicalClose();
        }
    }

    private void Release(Request request)
    {
        _requests--; _bytes -= request.Bytes; request.Database.InputBytes -= request.Bytes; _completed++;
        if (request.Second is { } second)
        {
            second.Running = false;
            MakeReady(second);
        }
    }

    private void MakeReady(AsyncDatabase database)
    {
        // At most one readiness entry per connection, even when its queued
        // request is cancelled and replaced before a worker reaches it.
        if (database.Ready || database.Running || database.Pending.Count == 0) return;
        database.Ready = true; _ready.Enqueue(database);
        // Prefer a recently active worker to keep hot connection/buffer data on
        // one CPU. Request selection remains FIFO; no connection owns a thread.
        if (_idle.TryPop(out var worker)) worker.Wake.Set();
    }

    public ValueTask DisposeAsync()
    {
        lock (Sync)
        {
            if (_dispose is not null) return new(_dispose);
            if (_connections != 0) throw new InvalidOperationException("Dispose all async connections before their executor.");
            _stopping = true;
            while (_idle.TryPop(out var worker)) worker.Wake.Set();
            _dispose = Task.Run(() =>
            {
                foreach (var worker in _workers) worker.Thread.Join();
                foreach (var worker in _workers) worker.Wake.Dispose();
            });
            return new(_dispose);
        }
    }

    internal abstract class Request(AsyncDatabase database, object? owner, CancellationToken token,
        long bytes, bool cleanup, AsyncDatabase? second)
    {
        internal readonly AsyncDatabase Database = database;
        internal readonly object? Owner = owner;
        internal readonly CancellationToken Token = token;
        internal readonly long Bytes = bytes;
        internal readonly bool Cleanup = cleanup;
        internal readonly AsyncDatabase? Second = second;
        internal LinkedListNode<Request>? Node;
        internal CancellationTokenRegistration Registration;
        internal bool Started, Finished, CancellationObserved;
        internal void Cancel()
        {
            lock (Database.Executor.Sync)
            {
                if (Finished) return;
                CancellationObserved = true;
                if (!Started)
                {
                    if (Node is not null) Database.Pending.Remove(Node);
                    Node = null; Finished = true;
                    Database.Executor.Release(this);
                    CancelQueued();
                }
                else if (Database.ActiveRequest == this)
                { Database.Core?.Interrupt(); Second?.Core?.Interrupt(); }
            }
        }
        internal abstract void CancelQueued();
        internal abstract void Execute();
        internal abstract void Publish();
    }

    private sealed class Request<T>(AsyncDatabase database, object? owner, Func<WorkResult<T>> work,
        CancellationToken token, long bytes, bool cleanup, AsyncDatabase? second)
        : Request(database, owner, token, bytes, cleanup, second)
    {
        internal readonly TaskCompletionSource<AsyncResult<T>> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private AsyncResult<T>? _result;
        private Exception? _failure;
        internal override void CancelQueued() => Completion.TrySetResult(Database.Rejected<T>(ResultCode.Interrupt,
            DiagnosticOrigin.Engine, "Cancelled while queued.", CancellationObservation.NotStarted));
        internal override void Execute()
        {
            lock (Database.Executor.Sync)
            {
                var failure = Database.AdmissionFailure(Owner, Cleanup, dispatch: true);
                if (Token.IsCancellationRequested || failure is not null)
                {
                    _result = Token.IsCancellationRequested
                        ? Database.Rejected<T>(ResultCode.Interrupt, DiagnosticOrigin.Engine, "Cancelled before execution.", CancellationObservation.NotStarted)
                        : Database.Rejected<T>(failure!.Value.Code, failure.Value.Origin, failure.Value.Message);
                    Finished = true; return;
                }
                Database.ActiveRequest = this;
                Database.WorkerThread = Environment.CurrentManagedThreadId;
                if (Second is not null) Second.WorkerThread = Environment.CurrentManagedThreadId;
                Database.Core?.EnterAsyncOperation(); Second?.Core?.EnterAsyncOperation();
            }
            WorkResult<T> value;
            try
            {
                try { value = work(); }
                catch (Exception error) when (PumaDB.Api.Database.IsEngineFailure(error))
                { value = new(Database.Core?.Capture(error) ?? ResultCode.Error, Error: Database.Core?.LastError ?? new(ResultCode.Error, error.Message)); }
                lock (Database.Executor.Sync)
                {
                    _result = Database.Capture(value, CancellationObserved, Second);
                    Finished = true;
                    Database.ActiveRequest = null;
                    if (CancellationObserved) { Database.Core?.ClearAsyncInterrupt(); Second?.Core?.ClearAsyncInterrupt(); }
                }
            }
            catch (Exception error) { _failure = error; }
            finally
            {
                lock (Database.Executor.Sync)
                {
                    Finished = true; Database.ActiveRequest = null;
                    Database.CheckPhysicalClose(_failure); Second?.CheckPhysicalClose(_failure);
                    if (CancellationObserved) { Database.Core?.ClearAsyncInterrupt(); Second?.Core?.ClearAsyncInterrupt(); }
                    Database.Core?.LeaveAsyncOperation(); Second?.Core?.LeaveAsyncOperation();
                    Database.WorkerThread = 0;
                    if (Second is not null) Second.WorkerThread = 0;
                }
            }
        }
        internal override void Publish()
        {
            if (_failure is not null) Completion.TrySetException(_failure);
            else Completion.TrySetResult(_result!);
        }
    }
}
