using System.Text;
using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

/// <summary>A prepared managed program. Serialize use through its owning connection.</summary>
public sealed partial class Statement : IDisposable
{
    private readonly Database _database;
    internal Statement? Previous, Next; // Connection-owned list, protected by Gate.
    internal bool ModuleOwned; // Lifetime belongs to a built-in module's shadow-statement cache.
    internal readonly ParsedSqlStatement Parsed;
    internal readonly PrepareOptions Options;
    internal SqlValue[] Bindings;
    private VmMachine? _machine;
    private VmMachine? _idleMachine;
    internal bool ReadsSchema(DatabaseSchema schema)=>_machine?.ReadsSchema(schema)??false;
    private SqlValue[]? _row;
    private string?[]? _parameterNames;
    private (byte[] Name, int Index)[]? _parameterUtf8;
    private bool _disposed;
    private bool _executing;
    private bool _retryInitialWrite;
    internal bool BusyChangesPending;
    private long _traceStarted;
    public bool Busy => !_disposed && _machine is not null && _last is not ResultCode.Done;
    private bool _schemaRollbackAborted;
    // sqlite3BtreeTripAllCursors invalidates real B-tree readers. A virtual
    // cursor with no B-tree reader of its own can continue; any live shadow
    // statement is tracked separately and still receives the abort.
    internal void AbortSchemaRollback() { if(Busy && (!_executing || Program.Command is SelectCommand) && _machine?.OnlyVirtualReads!=true)_schemaRollbackAborted=true; }
    public Database Database => _database;
    public int DataCount => _row?.Length ?? 0;
    private ResultCode _last = ResultCode.Ok;
    private Exception? _lastFailure;
    internal bool VirtualTableProhibited => _lastFailure is EngineException { VirtualTableProhibited: true };
    internal SqlProgram Program;
    internal long SchemaVersion;
    internal readonly bool RequiresSchema;
    internal bool BindingsChanged;
    [System.Runtime.CompilerServices.InlineArray(8)]
    private struct Counters { private long _first; }
    private Counters _status;
    internal void Count(StatementStatus status,long count=1) => _status[(int)status]+=count;
    public long GetStatus(StatementStatus status,bool reset=false)
    {
        lock(_database.Gate)
        {
            if((uint)status>=8) throw new ArgumentOutOfRangeException(nameof(status));
            _machine?.FlushCounters();
            long value=_status[(int)status];if(reset) _status[(int)status]=0;return value;
        }
    }
    public IReadOnlyList<QueryPlanEntry> GetQueryPlan()
    {
        lock(_database.Gate)
        {
            ObjectDisposedException.ThrowIf(_disposed,this);
            if(_machine is null)_database.Reprepare(this);
            return _database.QueryPlan(Program);
        }
    }


    internal Statement(Database database, ParsedSqlStatement parsed, SqlProgram program, bool requiresSchema, PrepareOptions options=default,bool invalidUtf8=false)
    {
        _database = database; Parsed = parsed; Program = program;Options=options;
        Bindings = new SqlValue[parsed.ParameterCount]; SchemaVersion = database.SchemaVersion;
        Array.Fill(Bindings, SqlValue.Null.WithFromBind());
        RequiresSchema = requiresSchema;
        // Normalization/decoding has already proved ordinary SQL valid. Do not
        // scan a retained long tail again merely to expose its managed text.
        if(!invalidUtf8)_displaySql=parsed.Sql;
    }
    private string? _displaySql;
    /// <summary>Full owned SQL as managed text; malformed UTF-8 uses replacement characters for display.</summary>
    public string Sql => _displaySql ??= SqlUtf8.Display(Parsed.Sql);
    // The common full ASCII statement can reuse its owned string. Keep the
    // byte boundary and malformed-input display contract without encoding an
    // entire SQL tail for every statement/profile trace callback.
    internal string ExecutedSql => SqlUtf8.Display(SqlText.SliceUtf8(Parsed.Sql, 0, Parsed.TailOffset));
    /// <summary>Copy of the full original UTF-8 SQL, including malformed bytes and the unused tail.</summary>
    public byte[] GetSqlUtf8() => SqlUtf8.GetBytes(Parsed.Sql);
    public int ParameterCount => Bindings.Length;
    public int ColumnCount => Program.ColumnNames.Length;
    public bool ReadOnly => IsReadOnly(Program);
    private static bool IsReadOnly(SqlProgram program) => program.Command switch
    {
        // sqlite3_stmt_readonly describes the underlying statement, including
        // EXPLAIN. Execution still treats EXPLAIN itself as a read operation.
        ExplainCommand explain => IsReadOnly(explain.Program),
        AttachmentCommand => true,
        ControlCommand { Kind: "COMMIT" or "END" or "ROLLBACK" or "SAVEPOINT" or "RELEASE" } => true,
        ControlCommand { Kind: "BEGIN" } begin => !begin.Tokens.Any(t => t.Is("IMMEDIATE") || t.Is("EXCLUSIVE")),
        PragmaCommand pragma when Schema.SchemaNames.Equal(pragma.Name.Name, "wal_checkpoint") => false,
        _ => program.ReadOnly
    };
    public string GetColumnName(int column) => (uint)column < (uint)ColumnCount ? Program.ColumnNames[column] : throw new ArgumentOutOfRangeException(nameof(column));
    public string? GetParameterName(int index)
    {
        _database.CheckAsyncAccess();
        if (index < 1 || index > ParameterCount) return null;
        if (_parameterNames is null)
        {
            var names = new string?[ParameterCount];
            foreach (var pair in Parsed.Parameters) names[pair.Value - 1] = pair.Key;
            _parameterNames = names;
        }
        return _parameterNames[index - 1];
    }
    public int FindParameter(ReadOnlySpan<byte> nameUtf8)
    {
        _database.CheckAsyncAccess();
        if (_parameterUtf8 is null)
        {
            var names = new (byte[] Name, int Index)[Parsed.Parameters.Count]; int at = 0;
            foreach (var pair in Parsed.Parameters) names[at++] = (Encoding.UTF8.GetBytes(pair.Key), pair.Value);
            _parameterUtf8 = names;
        }
        foreach (var parameter in _parameterUtf8)
            if (nameUtf8.SequenceEqual(parameter.Name)) return parameter.Index;
        return 0;
    }
    // Like sqlite3_bind_int64/double, keep the primitive argument in its native
    // register until the connection lock is held. Passing a complete 32-byte
    // SqlValue through a non-inlineable lock helper adds an unnecessary copy.
    public ResultCode BindNull(int index)
    {
        lock (_database.Gate)
        {
            ResultCode code = BindingStatus(index);
            if (code == ResultCode.Ok) {Bindings[index - 1] = SqlValue.Null.WithFromBind();BindingsChanged|=Program.BindingSensitive;}
            return code;
        }
    }
    public ResultCode Bind(int index, long value)
    {
        lock (_database.Gate)
        {
            ResultCode code = BindingStatus(index);
            if (code == ResultCode.Ok)
            {
                // sqlite3_bind_int64 leaves a value-dependent plan valid when
                // the same integer is rebound. Preserve the cheap nonsensitive path.
                if(Program.BindingSensitive && (Bindings[index-1].Type!=StorageClass.Integer || Bindings[index-1].Integer!=value))BindingsChanged=true;
                Bindings[index - 1] = SqlValue.FromBoundInteger(value);
            }
            return code;
        }
    }
    public ResultCode Bind(int index, double value)
    {
        lock (_database.Gate)
        {
            ResultCode code = BindingStatus(index);
            if (code == ResultCode.Ok) {Bindings[index - 1] = SqlValue.FromBoundReal(value);BindingsChanged|=Program.BindingSensitive;}
            return code;
        }
    }
    public ResultCode BindText(int index, string text) => Set(index, SqlValue.FromText(text));
    public ResultCode BindText(int index, ReadOnlySpan<byte> utf8) => utf8.Length > _database.Limits.ValueLength
        ? RejectOversizedBinding(index) : Set(index, SqlValue.FromText(utf8));
    public ResultCode BindBlob(int index, ReadOnlySpan<byte> bytes) => bytes.Length > _database.Limits.ValueLength
        ? RejectOversizedBinding(index) : Set(index, SqlValue.FromBlob(bytes));
    public ResultCode BindZeroBlob(int index, long count)
        => count < 0 || count > _database.Limits[LimitCategory.Length] ? ResultCode.TooBig : Set(index, SqlValue.FromBlob(new byte[(int)count]));
    public ResultCode BindValue(int index, SqlValue value) => Set(index, value.OwnedCopy());
    private ResultCode RejectOversizedBinding(int index)
    {
        lock (_database.Gate)
        {
            ResultCode code = BindingStatus(index);
            if (code != ResultCode.Ok) return code;
            // vdbeUnbind clears the previous value even when the new value is
            // too large. Reject before allocating a copy of the caller's bytes.
            BindingsChanged |= Program.BindingSensitive;
            Bindings[index - 1] = SqlValue.Null.WithFromBind();
            return _database.BindingResult(ResultCode.TooBig);
        }
    }
    private ResultCode Set(int index, SqlValue value)
    {
        lock (_database.Gate)
        {
            ResultCode code = BindingStatus(index);
            if (code == ResultCode.Ok)
            {
                if(Program.BindingSensitive && (value.Type!=StorageClass.Integer || Bindings[index-1].Type!=StorageClass.Integer || Bindings[index-1].Integer!=value.Integer))BindingsChanged=true;
                // vdbeUnbind expires the old proof before a replacement can
                // fail its length check. The resulting NULL must be replanned.
                Bindings[index - 1] = SqlValue.Null.WithFromBind();
                if (value.ByteLength > _database.Limits.ValueLength) return _database.BindingResult(ResultCode.TooBig);
                Bindings[index - 1] = value.WithFromBind();
            }
            return code;
        }
    }
    private ResultCode BindingStatus(int index) => _database.BindingResult(
        _disposed || _machine is not null || _database.RestrictedCallback ? ResultCode.Misuse :
        (uint)(index - 1) >= (uint)Bindings.Length ? ResultCode.Range : ResultCode.Ok);
    public ResultCode ClearBindings()
    {
        lock (_database.Gate)
        {
            if (_disposed || _executing || _database.RestrictedCallback) return ResultCode.Misuse;
            Array.Fill(Bindings, SqlValue.Null.WithFromBind());BindingsChanged|=Program.BindingSensitive; return ResultCode.Ok;
        }
    }
    public ResultCode Step() => StepCore(0);

    private ResultCode StepCore(int writeRetries)
    {
        lock (_database.Gate)
        {
            if (_disposed || _executing || _database.RestrictedCallback) return ResultCode.Misuse;
            _row = null;
            if (_last == ResultCode.Done || (_last != ResultCode.Ok && _last != ResultCode.Row && _last != ResultCode.Busy)) ResetCore();
            try
            {
                _executing = true;
                if(_schemaRollbackAborted)throw new EngineException(ResultCode.AbortRollback,"abort due to ROLLBACK");
                if (_machine is null)
                {
                    if(_database.TraceEnabled){_traceStarted=System.Diagnostics.Stopwatch.GetTimestamp();_database.Trace(TraceEvents.Statement,this);}
                    _database.Reprepare(this); Count(StatementStatus.Runs);
                    VmMachine? reusable = _idleMachine; _idleMachine = null;
                    if (reusable is not null && reusable.UsesProgram(Program))
                    { reusable.Restart(); _machine = reusable; }
                    else _machine = new(_database, this, Program);
                }
                _last = _machine.Step(out _row);
                BusyChangesPending = false;
                if(_schemaRollbackAborted)throw new EngineException(ResultCode.AbortRollback,"abort due to ROLLBACK");
                if(_last==ResultCode.Done){FinishProfile();if(_database.HasPendingWal)_database.AfterOperation();}
                else if(_last==ResultCode.Row && _database.TraceEnabled)_database.TraceRow(this);
                return _last;
            }
            catch (EngineException e) when (e.Code == ResultCode.BusySnapshot && _machine?.CanRestartInitialWrite == true)
            {
                // btreeBeginTrans retries with a fresh snapshot when no read
                // transaction preceded the initial writer reservation. A busy
                // callback may have committed the peer that held the lock.
                // Abort releases the unused snapshot; Reprepare also catches
                // any schema change before evaluating mutation expressions.
                _machine.Fail(e, restartInitialWrite: true);
                _machine = null;
                if (e.Data.Contains("CleanupFailure"))
                {
                    _lastFailure = e;
                    _last = _database.Capture(e);
                    _database.CaptureAsyncCleanup(e);
                    try { FinishProfile(); } catch (Exception cleanup) when (Database.IsEngineFailure(cleanup)) { EngineInfo.Log(_last, cleanup.Message); }
                    _database.RestoreStatementError(e);
                    return _last;
                }
                _executing = false;
                if (writeRetries != 0)
                {
                    _retryInitialWrite = true;
                    return ResultCode.BusySnapshot;
                }
                return RestartInitialWrite();
            }
            catch (Exception e) when (Database.IsEngineFailure(e))
            {
                _lastFailure = e;
                _last = _database.Capture(e);
                _machine?.Fail(e); _machine = null;
                _database.CaptureAsyncCleanup(e);
                _row=null;
                try{FinishProfile();}catch(Exception cleanup)when(Database.IsEngineFailure(cleanup)){EngineInfo.Log(_last,cleanup.Message);}
                // Virtual-table rollback can run shadow SQL and clear the
                // connection error. Like sqlite3VdbeTransferError, publish the
                // outer statement's failure after all halt callbacks finish.
                _database.RestoreStatementError(e);
                return _last;
            }
            finally { _executing = false; }
        }
    }
    private ResultCode RestartInitialWrite()
    {
        // Keep the retry loop off the ordinary Step path (and off the stack).
        // btreeBeginTrans releases an unused snapshot and consults the busy
        // handler on repeated races. A fixed retry count can spuriously fail
        // fast competing writers even when their timeout has not expired.
        int attempt = 0;
        try
        {
            while (true)
            {
                _retryInitialWrite = false;
                ResultCode result = StepCore(1);
                if (!_retryInitialWrite) return result;
                if (_database.Main.Pager.Options.BusyHandler?.Invoke(attempt++) != true)
                    throw new EngineException(ResultCode.Busy, "database is locked");
            }
        }
        catch (Exception failure) when (Database.IsEngineFailure(failure))
        {
            _lastFailure = failure;
            _last = _database.Capture(failure);
            _database.CaptureAsyncCleanup(failure);
            try { FinishProfile(); }
            catch (Exception cleanup) when (Database.IsEngineFailure(cleanup)) { EngineInfo.Log(_last, cleanup.Message); }
            return _last;
        }
    }
    public ResultCode Reset()
    {
        lock (_database.Gate) return ResetLocked();
    }
    private ResultCode ResetLocked()
    {
        if (_disposed || _executing || _database.RestrictedCallback) return ResultCode.Misuse;
        ResultCode code = _last is ResultCode.Row or ResultCode.Done ? ResultCode.Ok : _last;
        Exception? failure = _lastFailure;
        try
        {
            ResetCore();
            // sqlite3VdbeReset transfers this statement's error back to its
            // connection, even after another statement changed that error.
            _database.RestoreStatementError(failure);
            return code;
        }
        catch (Exception e) when (Database.IsEngineFailure(e))
        {
            _machine?.Fail(e); _machine = null; _row = null; _last = ResultCode.Ok; _lastFailure = null;
            return _database.Capture(e);
        }
    }
    private void ResetCore()
    {
        // OP_Transaction leaves a BUSY write retryable. Reset/finalize then
        // halts that unfinished DML program and publishes its zero changes.
        if (BusyChangesPending) { _database.Changes = 0; BusyChangesPending = false; }
        _schemaRollbackAborted=false;
        if (_machine is not null)
        {
            _machine.Dispose();
            _idleMachine = _machine; _machine = null;
        }
        _row = null; _last = ResultCode.Ok; _lastFailure = null;
        FinishProfile();if(_database.HasPendingWal)_database.AfterOperation();
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void FinishProfile()
    {if(_traceStarted!=0){long started=_traceStarted;_traceStarted=0;_database.Trace(TraceEvents.Profile,this,started);}}
    private ref readonly SqlValue Value(int column)
    {
        _database.CheckAsyncAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_row is null) throw new InvalidOperationException("The statement is not positioned on a row.");
        if ((uint)column >= (uint)_row.Length) throw new ArgumentOutOfRangeException(nameof(column));
        return ref _row[column];
    }
    public ColumnType GetColumnType(int column) => Value(column).Type switch
    { StorageClass.Null => ColumnType.Null, StorageClass.Integer => ColumnType.Integer, StorageClass.Real => ColumnType.Real, StorageClass.Text => ColumnType.Text, _ => ColumnType.Blob };
    public long GetInt64(int column) => Value(column).ToInteger();
    public double GetDouble(int column) => Value(column).ToReal();
    public string GetText(int column) => Value(column).GetText();
    public ReadOnlySpan<byte> GetTextUtf8(int column)
    {
        SqlValue value = Value(column);
        if (value.Type == StorageClass.Null) return default;
        if (value.Type != StorageClass.Text || value.Encoding != TextEncoding.Utf8)
            _row![column] = value.Cast(Affinity.Text, TextEncoding.Utf8);
        return _row![column].Bytes;
    }
    public ReadOnlySpan<byte> GetBlob(int column)
    {
        SqlValue value = Value(column);
        if (value.Type == StorageClass.Null) return default;
        // sqlite3_value_blob exposes TEXT's existing bytes without clearing
        // its text flag. Reusing that owned buffer also avoids a needless cast.
        if (value.Type is not (StorageClass.Blob or StorageClass.Text)) _row![column] = value.Cast(Affinity.Blob);
        return _row![column].Bytes;
    }
    public SqlValue CopyValue(int column) => Value(column).OwnedCopy();
    public ResultCode FinalizeStatement()
    {
        lock (_database.Gate)
        {
            if (_disposed) return ResultCode.Ok;
            if (_executing || _database.RestrictedCallback) return ResultCode.Misuse;
            ResultCode code = ResetLocked(); _idleMachine = null; _disposed = true; _database.Release(this); return code;
        }
    }
    public void Dispose() => FinalizeStatement();
}
