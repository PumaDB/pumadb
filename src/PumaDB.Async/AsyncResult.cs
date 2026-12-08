using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Async;

public readonly record struct Unit;
public enum DiagnosticOrigin { Engine, SchedulerCapacity, Ownership, Lifetime }
public enum CancellationObservation { None, NotStarted, ObservedDuringExecution, TooLate }
public enum PublicationState { Published, Indeterminate }
public sealed record SchemaPublication(string Schema, PublicationState State);
public sealed record OperationEffects(IReadOnlyList<SchemaPublication> Publications, int CompletedStatements = 0,
    int ConsumedUtf8Bytes = 0, bool TransactionOpen = false)
{
    public static OperationEffects None { get; } = new(Array.Empty<SchemaPublication>());
    public bool MayHaveCommitted => Publications.Count != 0;
}
public sealed record OperationSnapshot(long Changes, long TotalChanges, long LastInsertRowId, bool AutoCommit,
    IReadOnlyDictionary<string, TransactionState> Transactions)
{
    public static OperationSnapshot Empty { get; } = new(0, 0, 0, true,
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, TransactionState>(new Dictionary<string, TransactionState>()));
}

/// <summary>Owned diagnostics and effects captured before the worker releases the connection.</summary>
public sealed record AsyncResult<T>(ResultCode Code, T? Value, ErrorInfo? Error, OperationSnapshot Snapshot,
    CancellationObservation Cancellation, OperationEffects Effects, DiagnosticOrigin Origin = DiagnosticOrigin.Engine,
    ErrorInfo? CleanupError = null)
{
    public bool Succeeded => Code is ResultCode.Ok or ResultCode.Row or ResultCode.Done;
    public T? ThrowIfFailed()
    {
        if (Succeeded) return Value;
        if (Code == ResultCode.Interrupt && Cancellation != CancellationObservation.None &&
            !Effects.MayHaveCommitted && CleanupError is null)
            throw new AsyncOperationCanceledException(Error?.Message ?? "Operation cancelled.", Snapshot, Effects);
        throw new AsyncDatabaseException(Code, Error?.Message ?? EngineInfo.ErrorString(Code), Snapshot, Effects, CleanupError);
    }
}

public sealed class AsyncDatabaseException(ResultCode code, string message, OperationSnapshot snapshot,
    OperationEffects effects, ErrorInfo? cleanupError = null) : Exception(message)
{
    public ResultCode Code { get; } = code;
    public OperationSnapshot Snapshot { get; } = snapshot;
    public OperationEffects Effects { get; } = effects;
    public ErrorInfo? CleanupError { get; } = cleanupError;
}

public sealed class AsyncOperationCanceledException(string message, OperationSnapshot snapshot,
    OperationEffects effects) : OperationCanceledException(message)
{
    public OperationSnapshot Snapshot { get; } = snapshot;
    public OperationEffects Effects { get; } = effects;
}

/// <summary>Values belong to this row and survive stepping, disposal, and awaits.</summary>
public sealed class OwnedRow : IReadOnlyList<SqlValue>
{
    private readonly SqlValue[] _values;
    internal OwnedRow(Statement statement)
    {
        _values = new SqlValue[statement.ColumnCount];
        for (int i = 0; i < _values.Length; i++) _values[i] = statement.CopyValue(i);
    }
    public int Count => _values.Length;
    public SqlValue this[int index] => _values[index];
    internal long ByteSize
    {
        get
        {
            long bytes = 32L * _values.Length;
            foreach (ref readonly var value in _values.AsSpan()) bytes += value.ByteLength;
            return bytes;
        }
    }
    public IEnumerator<SqlValue> GetEnumerator() => ((IEnumerable<SqlValue>)_values).GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed record StatementMetadata(string Sql, IReadOnlyList<string> Columns,
    IReadOnlyList<string?> Parameters, bool ReadOnly);
public sealed record PreparedStatementInfo(AsyncStatement? Statement, int ConsumedUtf8Bytes);
public sealed record ExecutionSummary(int CompletedStatements, int ConsumedUtf8Bytes);
public sealed record CloseReceipt(Task Completion);
public sealed record BackupProgress(uint PageCount, uint RemainingPages, bool Complete);

public sealed record StreamOptions
{
    public int BatchRows { get; init; } = 64;
    public long BatchBytes { get; init; } = 64 * 1024;
    internal void Validate()
    {
        if (BatchRows is < 1 or > 4096 || BatchBytes < 1) throw new ArgumentOutOfRangeException(nameof(StreamOptions));
    }
}

internal readonly record struct WorkResult<T>(ResultCode Code, T? Value = default,
    ErrorInfo? Error = null, ErrorInfo? CleanupError = null, int CompletedStatements = 0, int ConsumedUtf8Bytes = 0,
    DiagnosticOrigin Origin = DiagnosticOrigin.Engine);
