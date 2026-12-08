using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.Api;

// The optional facade owns the connection from creation. A raw handle obtained
// through a synchronous callback is usable only on that operation's worker.
public sealed partial class Database
{
    private bool _asyncOwned;
    private int _asyncThread;
    internal readonly record struct Publication(string Schema, bool Published);
    private List<Publication>? _asyncPublications;
    internal ErrorInfo? AsyncCleanupError;
    internal void CaptureAsyncCleanup(Exception failure)
    {
        if (_asyncOwned && failure.Data["CleanupFailure"] is Exception cleanup)
            AsyncCleanupError ??= Error(cleanup);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void CheckAsyncAccess()
    {
        if (_asyncOwned && Volatile.Read(ref _asyncThread) != Environment.CurrentManagedThreadId)
            throw new EngineException(ResultCode.Misuse, "This connection belongs to PumaDB.Async; raw handles are callback-scoped.");
    }

    internal void ClaimAsyncOwnership()
    {
        _asyncThread = Environment.CurrentManagedThreadId;
        _asyncOwned = true;
        Limits.CheckAccess = CheckAsyncAccess;
        foreach (var schema in Schemas.Values) ObserveAsyncPager(schema.Name, schema.Pager);
    }

    internal PagePager ObserveAsyncPager(string name, PagePager pager)
    {
        if (_asyncOwned)
        {
            pager.CommitObserver = published => (_asyncPublications ??= []).Add(new(name, published));
            pager.CheckpointPoll = Tick;
        }
        return pager;
    }

    internal void EnterAsyncOperation()
    {
        Volatile.Write(ref _asyncThread, Environment.CurrentManagedThreadId);
        _asyncPublications?.Clear();
        AsyncCleanupError = null;
        LastError = null;
    }

    internal Publication[] AsyncPublications => _asyncPublications?.ToArray() ?? [];
    internal bool AsyncClosed => _closed;
    internal void LeaveAsyncOperation() => Volatile.Write(ref _asyncThread, 0);
    internal void ClearAsyncInterrupt()
    {
        Volatile.Write(ref _interrupt, 0);
        foreach (var pager in _interruptPagers) pager.ClearInterrupt();
    }
}

public sealed partial class Statement
{
    // Normal Reset/Finalize may commit RETURNING. Cancellation must abort first.
    internal ResultCode AbortAsyncExecution()
    {
        lock (_database.Gate)
        {
            try { _machine?.Abort(); return ResetLocked(); }
            catch (Exception error) when (Database.IsEngineFailure(error)) { return _database.Capture(error); }
        }
    }
}

public sealed partial class BlobHandle
{
    internal ResultCode AbortAsyncExecution()
    {
        lock (database.Gate)
        {
            ErrorInfo? failure = null;
            try { if (writable) database.RollbackTransaction(); }
            catch (Exception error) when (Database.IsEngineFailure(error))
            { database.Capture(error); failure = database.LastError; database.AsyncCleanupError = failure; }
            var close = Close();
            return failure?.Code ?? close;
        }
    }
}
