using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Vm;

internal sealed class VmMachine(Database database, Statement statement, SqlProgram program) : IDisposable
{
    private int _pc, _cursor;
    private int _reportedFastSteps;
    private int _reportedFastRows,_reportedScanSteps;
    private bool _fastTerminalRead;
    private Database.QueryExecution? _queryContext;
    private IReadOnlyList<SqlValue[]>? _rows;
    private IEnumerator<SqlValue[]>? _queryRows;
    private SqlValue[]? _registers;
    private StatementScope? _scope;
    private StatementScope? _idleScope;
    internal bool ReadsSchema(DatabaseSchema schema)=>_scope?.ReadsSchema(schema)??false;
    internal bool OnlyVirtualReads=>_scope?.OnlyVirtualReads==true;
    internal bool CanRestartInitialWrite => program.Command is InsertCommand or UpdateCommand or DeleteCommand or
        WithCommand { Command: InsertCommand or UpdateCommand or DeleteCommand } or
        ControlCommand { Kind: "CREATE" or "DROP" or "ALTER" } &&
        _scope?.CanRestartInitialWrite == true && !database.HasTransactionSnapshot && database.ActiveReaders == 0 && database.WriteScopes.Count == 1;
    private SqlValue[]? _scalarValues;
    private readonly ProjectionProgram? _scalarProjection = program.ScalarSelect ?
        ProjectionProgram.TryCreate(((SelectCommand)program.Command).Plan.Columns, null,database:database) : null;
    private readonly TableSelect? _tableSelect = program.Command is SelectCommand query && program.TableRead is not null ? TableSelect.TryCreate(database, query.Plan,program.TableRead) : null;
    private readonly InsertRegisters? _insertRegisters = program.Command is InsertCommand insert ? InsertRegisters.TryCreate(database, insert) : null;
    private readonly UpdateRegisters? _updateRegisters = program.Command is UpdateCommand update ? UpdateRegisters.TryCreate(database, update) : null;
    private bool _done;
    private bool ExplainsMutation => program.Command is ExplainCommand {Program.Command:
        InsertCommand or UpdateCommand or DeleteCommand or WithCommand {Command:InsertCommand or UpdateCommand or DeleteCommand}};
    internal bool UsesProgram(SqlProgram candidate) => ReferenceEquals(program, candidate);
    internal void Restart()
    {
        if (!_done || _scope is not null || _rows is not null || _registers is not null)
            throw new InvalidOperationException("Only a successfully disposed virtual machine can restart.");
        _pc = 0; _reportedFastSteps=_reportedFastRows=_reportedScanSteps=0;_fastTerminalRead=false;_cursor = 0; _done = false;
    }
    internal ResultCode Step(out SqlValue[]? row)
    {
        if(_scope is not null)_scope.ClockMilliseconds=0;
        // Scalar registers, bound scans and UpdateRegisters use local state only.
        // UpdateRegisters excludes triggers, foreign keys and virtual tables.
        // counters flush directly to the statement; no general query context
        // or callback-owned statement context is needed around every row.
        if((program.ScalarSelect || _tableSelect is {IsScan:true} || _updateRegisters is not null) && !database.TraceEnabled)
        {
            StatementScope? previous=database.ExecutingScope;
            try {database.ExecutingScope=_scope;return program.ScalarSelect?StepScalar(out row):_updateRegisters is not null?StepWrite(out row):StepTable(out row);}
            catch {_fastTerminalRead=true;throw;}
            finally {database.ExecutingScope=previous;}
        }
        return StepWithContext(out row);
    }
    private ResultCode StepWithContext(out SqlValue[]? row)
    {
        StatementScope? previous = database.ExecutingScope;
        Statement? priorStatement=database.CurrentStatement;database.CurrentStatement=statement;
        var priorQuery=database.QueryContext;
        if(program.Command is SelectCommand && !program.ScalarSelect && _tableSelect is null)database.QueryContext=_queryContext??=new(database);
        try { database.ExecutingScope = _scope; return StepCore(out row); }
        catch {if(program.ScalarSelect || _tableSelect is not null)_fastTerminalRead=true;throw;}
        finally { database.ExecutingScope = previous; database.CurrentStatement=priorStatement;database.QueryContext=priorQuery; }
    }
    private ResultCode StepCore(out SqlValue[]? row)
    {
        if (program.ScalarSelect) return StepScalar(out row);
        if (_tableSelect is not null) return StepTable(out row);
        if (_insertRegisters is not null || _updateRegisters is not null) return StepWrite(out row);
        row = null;
        while (_pc < program.Instructions.Length)
        {
            statement.Count(StatementStatus.VmSteps); database.Tick(); Instruction instruction = program.Instructions[_pc++];
            switch (instruction.Code)
            {
                case OpCode.Init: break;
                case OpCode.Transaction: _scope ??= EnterScope(false); database.ExecutingScope = _scope; break;
                case OpCode.InitCoroutine:
                    _queryRows=database.QueryIterator(((SelectCommand)program.Command).Plan,statement.Bindings).GetEnumerator();break;
                case OpCode.Yield:
                    if(_queryRows!.MoveNext())_registers=_queryRows.Current;else _pc=instruction.P2;break;
                case OpCode.Goto:_pc=instruction.P2;break;
                case OpCode.EndCoroutine:_queryRows!.Dispose();_queryRows=null;break;
                case OpCode.OpenRead:
                    _rows = database.SelectRows(((SelectCommand)program.Command).Plan, statement.Bindings); break;
                case OpCode.Rewind: _cursor = 0; if (_rows!.Count == 0) _pc = instruction.P2; break;
                case OpCode.Filter: break; // Query cursor applies predicates before its ordering/grouping stage.
                case OpCode.Project: _registers = _rows![_cursor]; break;
                case OpCode.ResultRow:
                    if (program.Command is SelectCommand) { row = _registers; statement.Count(StatementStatus.Rows); return ResultCode.Row; }
                    if (_rows is not null && _cursor < _rows.Count)
                    { row = _rows[_cursor++]; _pc--; statement.Count(StatementStatus.Rows); return ResultCode.Row; }
                    break;
                case OpCode.Next:
                    if (++_cursor < _rows!.Count) _pc = instruction.P2;
                    else _pc = program.Instructions.Length - 1;
                    break;
                case OpCode.ExecuteWrite:
                    bool control = program.Command is ControlCommand { Kind: "BEGIN" or "COMMIT" or "END" or "ROLLBACK" or "SAVEPOINT" or "RELEASE" or "ATTACH" or "DETACH" or "VACUUM" };
                    if (!control && program.Command is not PragmaCommand) _scope ??= EnterScope(!program.ReadOnly, program.Command is InsertCommand or UpdateCommand or DeleteCommand or WithCommand {Command:InsertCommand or UpdateCommand or DeleteCommand});
                    database.ExecutingScope = _scope;
                    _rows = database.ExecuteCommand(program.Command, statement.Bindings, _insertRegisters); _cursor = 0;
                    // EXPLAIN retains the inner VDBE's changeCntOn flag. Its
                    // zero changes publish only when the listing is halted.
                    if(ExplainsMutation)_scope!.DeferChanges(0);
                    break;
                case OpCode.Halt:
                    // Control/PRAGMA programs have no StatementScope to release
                    // schema-cookie reads. BEGIN/SAVEPOINT must not pin a
                    // database snapshot before its first OP_Transaction read.
                    if (_scope is null && database.ActiveReaders == 0) database.EndIdleReads();
                    CompleteScope(); _done = true; return ResultCode.Done;
            }
        }
        _done = true; return ResultCode.Done;
    }
    private StatementScope EnterScope(bool write, bool countChanges = false)
    {
        if (_idleScope is null) return database.EnterStatement(write, countChanges,
            statementUndo: _insertRegisters is { HasTriggers: true } || _insertRegisters is null && _updateRegisters is null &&
                (program.Command is not InsertCommand insert || !database.SingleTableInsertWithoutUndo(insert)));
        StatementScope scope = _idleScope; _idleScope = null; scope.Restart(); scope.ClockMilliseconds=0; return scope;
    }
    private ResultCode StepWrite(out SqlValue[]? row)
    {
        _pc++;
        row = null; database.Tick();
        _scope = EnterScope(true, true); database.ExecutingScope = _scope;
        _rows = database.ExecuteCommand(program.Command, statement.Bindings, _insertRegisters, _updateRegisters);
        database.Tick(); CompleteScope(); _done = true;
        return ResultCode.Done;
    }
    private ResultCode StepTable(out SqlValue[]? row)
    {
        bool first=_pc++==0;
        database.Tick();
        if (first)
        {
            _scope = EnterScope(false); database.ExecutingScope = _scope; _tableSelect!.Start(statement.Bindings);
        }
        row = _tableSelect!.Next();
        if (row is not null) return ResultCode.Row;
        _fastTerminalRead=true;
        CompleteScope(); _done = true; return ResultCode.Done;
    }
    private void CompleteScope()
    {
        FlushCounters();
        _scope?.Complete(); _idleScope = _scope; _scope = null;_queryContext?.Dispose();_queryContext=null;
    }

    // A one-row expression program needs reusable registers, not a table/row
    // list, projection list and generic materialization pipeline per execution.
    private ResultCode StepScalar(out SqlValue[]? row)
    {
        bool first=_pc++==0;
        row = null; database.Tick();
        if (first)
        {
            _scope = EnterScope(false); database.ExecutingScope = _scope;
            SelectPlan plan = ((SelectCommand)program.Command).Plan;
            bool include = plan.Where is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(database, plan.Where, null, statement.Bindings)) == true;
            if (include)
            {
                if (_scalarProjection is not null)
                { _scalarProjection.Start(statement.Bindings); _scalarValues = _scalarProjection.Evaluate(); }
                else
                {
                    _scalarValues ??= new SqlValue[plan.Columns.Length];
                    for (int i = 0; i < plan.Columns.Length; i++)
                        _scalarValues[i] = ExpressionRuntime.Evaluate(database, plan.Columns[i], null, statement.Bindings);
                }
            }
            long offset = database.QueryLimit(plan.Offset,0,statement.Bindings,null);
            long limit = database.QueryLimit(plan.Limit,-1,statement.Bindings,null);
            if (include && offset <= 0 && limit != 0) { row = _scalarValues; return ResultCode.Row; }
        }
        _fastTerminalRead=true;CompleteScope(); _done = true; return ResultCode.Done;
    }
    internal void Abort(bool preserveTransactionReads = true)
    {
        FlushCounters();
        var previous=database.CurrentStatement;var previousQuery=database.QueryContext;
        database.CurrentStatement=statement;database.QueryContext=_queryContext??previousQuery;
        try
        {
            try {_queryRows?.Dispose();}
            finally {_queryRows=null;try {_scope?.Abort(preserveTransactionReads);}finally {_scope=null;_done=true;_queryContext?.Dispose();_queryContext=null;}}
        }
        finally{database.CurrentStatement=previous;database.QueryContext=previousQuery;}
    }
    internal void Fail(Exception failure, bool restartInitialWrite = false)
    {
        try
        {
            int code=failure switch {EngineException e=>(int)e.Code,PumaDB.Platform.VfsException e=>e.ResultCode,_=>0};
            // A declined busy wait leaves BEGIN active, but must not establish
            // a read that did not precede this unmutated first writer. This
            // also preserves a completed SELECT's transaction snapshot.
            restartInitialWrite |= (code & 255) == (int)ResultCode.Busy && CanRestartInitialWrite;
            // OP_Transaction can return BUSY before the statement changes
            // anything. It must retain the preceding changes() result.
            if ((code & 255) == (int)ResultCode.Busy && _scope?.PreserveChangesBeforeMutation() == true)
                statement.BusyChangesPending = true;
            if (failure is EngineException engine && PumaDB.Schema.RowConstraints.GetConflictAction(engine) == PumaDB.Schema.ConflictAction.Fail)
            { _scope?.Complete(); _scope = null; _done = true; }
            else
            {
                // BEGIN alone has no B-tree snapshot. A failed first writer
                // must release its new read before retrying, without ending
                // the explicit SQL transaction or pinning that stale read.
                Abort(preserveTransactionReads: !restartInitialWrite);
                // vdbeaux.c rolls back the whole transaction for interrupted
                // writers, even when interruption precedes their first write.
                // Read-only cancellation preserves the transaction.
                if ((code&255)==(int)ResultCode.Interrupt && !program.ReadOnly)
                    database.Changes=0;
                if ((code&255)==(int)ResultCode.Interrupt && !program.ReadOnly && !database.AutoCommit ||
                    failure is EngineException rollback && PumaDB.Schema.RowConstraints.GetConflictAction(rollback) == PumaDB.Schema.ConflictAction.Rollback)
                    database.RollbackTransaction();
            }
        }
        catch (Exception cleanup) when (Database.IsEngineFailure(cleanup)) { failure.Data["CleanupFailure"] = cleanup; }
    }
    public void Dispose()
    {
        FlushCounters();
        if (!_done)
        {
            // SQLite completes a DML statement when reset/finalized after RETURNING.
            // All mutations have run before the first buffered result is exposed.
            if (_rows is not null && (!program.ReadOnly || ExplainsMutation)) { _scope?.Complete(); _scope = null; _done = true; }
            else Abort();
        }
        _queryRows?.Dispose();_queryRows=null;_queryContext?.Dispose();_queryContext=null;
        _rows = null; _registers = null;
        // A scalar projection owns the same output array as _scalarValues.
        if (_scalarProjection is not null) _scalarProjection.Clear();
        else if (_scalarValues is not null) SqlValue.ClearRegisters(_scalarValues);
        _tableSelect?.Clear();
        _insertRegisters?.Clear();
        _updateRegisters?.Clear();
    }
    internal void FlushCounters()
    {
        if(program.ScalarSelect || _tableSelect is not null || _insertRegisters is not null || _updateRegisters is not null)
        {statement.Count(StatementStatus.VmSteps,_pc-_reportedFastSteps);_reportedFastSteps=_pc;}
        if(program.ScalarSelect || _tableSelect is not null)
        {
            int rows=_pc-(_fastTerminalRead?1:0);statement.Count(StatementStatus.Rows,rows-_reportedFastRows);_reportedFastRows=rows;
            if(_tableSelect is {IsScan:true})
            {int scans=Math.Max(0,rows-1);statement.Count(StatementStatus.FullScanSteps,scans-_reportedScanSteps);_reportedScanSteps=scans;}
        }
    }
}
