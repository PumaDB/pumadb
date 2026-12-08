using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

internal sealed record InsertBinding(ResolvedTable Target, int[] Columns, bool[] Supplied, bool HasExpressions, bool HasMissingDefaults, bool BufferSelect);
internal sealed record UpdateBinding(ResolvedTable Target, string[] Names, int[] Columns, SqlExpression[] Expressions, bool Tuples, SqlExpression? RowidKey, bool[]? Checks);

public sealed partial class Database
{
    private long _pendingChanges;
    private ConflictAction? _triggerConflict;
    internal void BindReturningSubqueries(SqlExpression[] expressions,TableDefinition target)
    {
        // trigger.c/sqlite3ProcessReturningSubqueries marks reads of the
        // mutation target as correlated: each RETURNING row sees that row's
        // changes. Other uncorrelated subqueries retain OP_Once semantics.
        var visited=new SmallReferenceSet<SelectPlan>();
        void Expression(SqlExpression expression)
        {
            if(expression is SubqueryExpression {PreparedQuery:{ } query})Plan(query);
            else if(expression is ExistsExpression exists)Expression(exists.Query);
            else if(expression is InExpression {Query:{ } included})Expression(included);
            else if(expression is RowValueElementExpression element)Expression(element.Operand);
            foreach(var child in QueryChildren(expression))Expression(child);
        }
        void Plan(SelectPlan plan)
        {
            if(!visited.Add(plan))return;
            foreach(var source in plan.Sources)
            {
                if(ReferenceEquals(source.Resolved?.Table,target))plan.CorrelationDepth=Math.Max(1,plan.CorrelationDepth);
                if(source.Query is { } query)Plan(query);
                if(source.CommonTable is { } common)Plan(common.Query);
            }
            foreach(var term in plan.Compounds)Plan(term.Query);
            foreach(var expression in QueryExpressions(plan))Expression(expression);
        }
        foreach(var expression in expressions)Expression(expression);
    }

    internal IReadOnlyList<SqlValue[]> ExecuteCommand(SqlCommand command, SqlValue[] bindings, InsertRegisters? registers = null, UpdateRegisters? updateRegisters = null)
    {
        bool dml = command is InsertCommand or UpdateCommand or DeleteCommand;
        if(dml && TriggerDepth==0 && Authorizer is not null)_triggerAuthorizationGeneration++;
        long previous = _pendingChanges;
        var previousConflict = _triggerConflict;
        var previousForeignAuthorization = _activeForeignAuthorization;
        if (_foreignAuthorizations is not null)
            _activeForeignAuthorization = _foreignAuthorizations.TryGetValue(command, out var authorization) ? authorization : null;
        if(TriggerDepth>0 && _triggerConflict is { } inherited)
        {
            command=command switch {InsertCommand i=>i with {Conflict=inherited,OverrideConflict=true},UpdateCommand u=>u with {Conflict=inherited,OverrideConflict=true},_=>command};
            registers=null;updateRegisters=null;
        }
        if(dml)_triggerConflict=command switch {InsertCommand {OverrideConflict:true} i=>i.Conflict,UpdateCommand {OverrideConflict:true} u=>u.Conflict,_=>null};
        if (dml) _pendingChanges = 0;
        // expr.c uses OP_Once for an uncorrelated scalar subquery, including
        // volatile functions. The cache belongs to this command invocation;
        // trigger commands must not reuse the invoking statement's results.
        var previousQuery = QueryContext;
        bool ownsQuery = command.NeedsQueryContext || command is SelectCommand;
        if (ownsQuery) QueryContext = new(this);
        try
        {
            // Bind trigger bodies before the first row mutation. Preserve the
            // managed API's Step-time authorization/limit error contract.
            try
            {
                if(TriggerDepth==0 && command is InsertCommand insertTrigger && (registers is null || registers.HasTriggers) && insertTrigger.Binding is { } insertBinding)
                    PrepareDmlTriggers(insertBinding.Target,TriggerEvent.Insert);
                else if(TriggerDepth==0 && command is UpdateCommand updateTrigger && updateRegisters is null && updateTrigger.Binding is { } updateBinding)
                    PrepareDmlTriggers(updateBinding.Target,TriggerEvent.Update,updateBinding.Names);
                else if(TriggerDepth==0 && command is DeleteCommand deleteTrigger)
                    PrepareDmlTriggers(ResolveTable(deleteTrigger.Table),TriggerEvent.Delete);
            }
            catch(Exception error) when(error is EngineException or SqlParseException)
            {
                // SQLite rejects these trigger programs before execution and
                // leaves changes() from the previous statement intact.
                if(TriggerDepth==0)ActiveWriteScope?.PreserveChangesOnAbort();
                throw;
            }
            if(dml)
            {
                // OP_Transaction acquires the target writer before evaluating
                // a mutation, even when its predicate/SELECT produces no rows.
                // Deferring this until the first changed row let an empty DML
                // statement in a transaction incorrectly admit another writer.
                var target=command switch
                {
                    InsertCommand insert=>insert.Binding!.Target,
                    UpdateCommand update=>update.Binding!.Target,
                    DeleteCommand delete=>ResolveTable(delete.Table),
                    _=>throw new InvalidOperationException()
                };
                if(target.View is null && target.Virtual is null)
                {
                    if(target.Schema.Pager.ReadOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
                    EnlistWrite(target.Schema, reserveOnly: true);
                }
            }
            IReadOnlyList<SqlValue[]> result = command switch
            {
                WithCommand with => ExecuteWith(with,bindings),
                ExplainCommand explain => Explain(explain),
                SelectCommand query => SelectRows(query.Plan, bindings),
                InsertCommand insert => registers is null ? Insert(insert, bindings) : InsertRegistered(insert, registers, bindings),
                UpdateCommand update => updateRegisters is null ? Update(update, bindings) : UpdateRegistered(update, updateRegisters, bindings),
                DeleteCommand delete => Delete(delete, bindings),
                ControlCommand control => ExecuteControl(control, bindings),
                PragmaCommand pragma => ExecutePragma(pragma, bindings),
                _ => throw new EngineException(ResultCode.Error, "Unsupported SQL program.")
            };
            if (dml)
            {
                // vdbeaux.c publishes changes at halt. RETURNING buffers all
                // mutations before its first row but keeps prior counters
                // visible until DONE, reset or finalize.
                if(TriggerDepth==0 && ActiveWriteScope is { } scope && (_virtualWriters.Count!=0 || command is
                    (InsertCommand {Returning.Length:>0} or UpdateCommand {Returning.Length:>0} or DeleteCommand {Returning.Length:>0})))
                {
                    // build.c emits OP_FkCheck before rewinding the RETURNING
                    // buffer. Immediate violations must never publish a row;
                    // deferred keys retain their statement/commit boundary.
                    if(command is InsertCommand {Returning.Length:>0} or UpdateCommand {Returning.Length:>0} or DeleteCommand {Returning.Length:>0})
                        scope.ValidateBeforeReturning();
                    // A virtual xSync callback can execute nested SQL. Publish
                    // this statement's count only after those callbacks, as
                    // sqlite3VdbeHalt does, including after a nested failure.
                    scope.DeferChanges(_pendingChanges);
                }
                else {Changes=_pendingChanges;TotalChanges+=_pendingChanges;if(TriggerDepth==0)ActiveWriteScope?.RecordChanges(_pendingChanges);}
            }
            return result;
        }
        catch (EngineException e) when (dml && RowConstraints.GetConflictAction(e) == ConflictAction.Fail)
        {
            // sqlite3VdbeHalt checks immediate FK counters before retaining
            // writes for OE_Fail. A prior row's FK failure overrides UNIQUE
            // and aborts the statement instead of leaving an invalid row.
            if(TriggerDepth==0)ActiveWriteScope?.ValidateBeforeFail();
            Changes = _pendingChanges;
            if(TriggerDepth==0){TotalChanges += _pendingChanges;ActiveWriteScope?.RecordChanges(_pendingChanges);}
            throw;
        }
        finally
        {
            if (ownsQuery) { QueryContext!.Dispose(); QueryContext = previousQuery; }
            if (dml) _pendingChanges = previous;
            _triggerConflict = previousConflict;
            _activeForeignAuthorization = previousForeignAuthorization;
        }
    }
    private IReadOnlyList<SqlValue[]> ExecuteWith(WithCommand command,SqlValue[] bindings)
    {
        bool owner=QueryContext is null;QueryContext??=new(this);
        try{return ExecuteCommand(command.Command,bindings);}finally{if(owner){QueryContext.Dispose();QueryContext=null;}}
    }
    private IReadOnlyList<SqlValue[]> InsertRegistered(InsertCommand command, InsertRegisters registers, SqlValue[] bindings)
    {
        try { return InsertRegisteredCore(command, registers, bindings); }
        catch (EngineException e) when (RowConstraints.GetConflictAction(e) == ConflictAction.Ignore) { return []; }
    }
    private IReadOnlyList<SqlValue[]> InsertRegisteredCore(InsertCommand command, InsertRegisters registers, SqlValue[] bindings)
    {
        ResolvedTable target = registers.Binding.Target; TableDefinition table = target.Table;
        if(target.Schema.Pager.ReadOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        SqlValue supplied = registers.Load(this, bindings); SqlValue[] row = registers.Row;
        Tick(); RowConstraints.ApplyAffinities(registers.Affinities, row);
        bool deferredRowid=registers.HasBeforeTriggers && supplied.Type==StorageClass.Null;
        long rowid = deferredRowid ? -1 : supplied.Type == StorageClass.Null ? NextRowid(target) : Rowid(supplied);
        if (table.RowidAlias >= 0) row[table.RowidAlias] = SqlValue.FromInteger(rowid);
        if (registers.Expressions is { } expressions)
        { expressions.Rowid = rowid; expressions.ComputeGenerated(row); }
        SqlRow? current = registers.HasTriggers ? registers.TriggerRow(rowid) : null;
        if (registers.HasBeforeTriggers) FireTriggers(target, TriggerEvent.Insert, TriggerTiming.Before, null, current, null);
        if(deferredRowid)
        {
            // insert.c exposes -1 as NEW.rowid before automatic allocation.
            // A BEFORE trigger can insert into this table, so choose the real
            // rowid only after the trigger has finished.
            rowid=NextRowid(target);
            if(table.RowidAlias>=0)row[table.RowidAlias]=SqlValue.FromInteger(rowid);
            if(registers.Expressions is { } generated){generated.Rowid=rowid;generated.ComputeGenerated(row);}
            current=registers.TriggerRow(rowid);
        }
        registers.Validation?.Validate(row,IgnoreCheckConstraints);
        if (target.Schema.Tree.ContainsTableRow(table.RootPage, rowid))
        {
            ConflictAction action = command.OverrideConflict ? command.Conflict : table.PrimaryKey?.Conflict ?? ConflictAction.Abort;
            if (action == ConflictAction.Ignore) return [];
            if(!registers.ReplaceRowid)ThrowUnique(table, null, action);
        }
        foreach (var index in registers.Indexes)
        {
            index.Load(row, rowid, target.Schema.Tree.Encoding, Limits[LimitCategory.Length]);
            if (!index.Index.Unique || index.HasNull() || target.Schema.Tree.SeekIndexForInsert(index.Index.RootPage,
                index.Values.AsSpan(0, index.Index.Terms.Count), index.Fields) is null) continue;
            ConflictAction action = command.OverrideConflict ? command.Conflict : index.Index.Conflict;
            if (action == ConflictAction.Ignore) return [];
            ThrowUnique(table, index.Index, action);
        }
        // Finish all SQL constraint/length errors before the first storage write.
        ReadOnlySpan<byte> record = RecordCodec.EncodeStoredBuffer(row, table.StorageOrder, table.RowidAlias, target.Schema.Tree.Encoding, Limits[LimitCategory.Length], ref registers.RecordBuffer, table.StoredRealAffinities);
        if (!registers.HasTriggers && TriggerDepth == 0) ValidateSingleInsertForeignKeys(registers, row);
        EnlistWrite(target.Schema);
        foreach (var index in registers.Indexes)
            target.Schema.Tree.InsertEncodedIndex(index.Index.RootPage, index.Record, index.Values, index.Fields);
        target.Schema.Tree.UpsertTable(table.RootPage, rowid, record);
        MarkRowChanged(target.Schema, table.Name, rowid);
        _pendingChanges++; LastInsertRowId = rowid;
        NotifyUpdate(UpdateOperation.Insert,target,rowid);
        if ((registers.HasTriggers || TriggerDepth > 0 || DeferForeignKeys) && ForeignKeys && table.ForeignKeys.Count != 0)
            ActiveWriteScope?.RecordForeignKeyRow(target, SqlRow.Single(table, rowid, row.ToArray()));
        if (registers.HasAfterTriggers) FireTriggers(target, TriggerEvent.Insert, TriggerTiming.After, null, current, null);
        return [];
    }
    private List<SqlValue[]> Insert(InsertCommand command, SqlValue[] bindings)
    {
        InsertBinding prepared = command.Binding ?? BindInsert(command, ResolveTable(command.Table));
        ResolvedTable target = prepared.Target; TableDefinition table = target.Table;
        if(target.Schema.Pager.ReadOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        if(target.Virtual is not null) return InsertVirtual(command,prepared,bindings);
        if (table.RootPage == 1) CheckShadowWrite(target);
        if(command.Transfer is { } transfer && command.Conflict is ConflictAction.Abort or ConflictAction.Rollback)return InsertGeneratedTransfer(command,target,transfer);
        IEnumerable<SqlValue[]> input = command.DefaultValues ? new[] { Array.Empty<SqlValue>() }
            : command.Rows is not null ? EvaluateInsertRows(command.Rows, bindings)
            : prepared.BufferSelect ? BufferedInsertRows(command.Select!, bindings) : QueryIterator(command.Select!, bindings);
        List<SqlValue[]> output = [];
        long reservedRowid = 0;
        int[] columnMap = prepared.Columns; bool[] suppliedColumns = prepared.Supplied;
        bool hasExpressions = prepared.HasExpressions, hasMissingDefaults = prepared.HasMissingDefaults;
        foreach (SqlValue[] values in input)
        {
            Tick();
            if (!command.DefaultValues && values.Length != columnMap.Length) throw new EngineException(ResultCode.Error, $"{values.Length} values for {columnMap.Length} columns");
            SqlValue suppliedRowid = SqlValue.Null;
            for (int i = 0; i < values.Length; i++)
                if (columnMap[i] == -1) suppliedRowid = values[i];
            Func<string, SqlValue[], SqlValue> evaluate = hasMissingDefaults ? RowEvaluator(table, 0, bindings) : NoRowExpressions;
            SqlValue[] row = RowConstraints.Create(table, columnMap, suppliedColumns, values, evaluate);
            if (table.RowidAlias >= 0 && row[table.RowidAlias].Type != StorageClass.Null) suppliedRowid = row[table.RowidAlias];
            bool deferredRowid=!table.WithoutRowid && target.View is null && suppliedRowid.Type==StorageClass.Null && BoundTriggers(target,TriggerEvent.Insert,TriggerTiming.Before).Length!=0;
            long rowid = table.WithoutRowid || target.View is not null ? 0 : deferredRowid ? -1 : suppliedRowid.Type == StorageClass.Null ? NextRowid(target) : Rowid(suppliedRowid);
            if (table.AutoIncrement && !deferredRowid)
            {
                if (suppliedRowid.Type == StorageClass.Null && rowid <= reservedRowid)
                    rowid = reservedRowid == long.MaxValue ? throw new EngineException(ResultCode.Full, "database or disk is full") : reservedRowid + 1;
                reservedRowid = Math.Max(reservedRowid, rowid);
            }
            if (table.RowidAlias >= 0) row[table.RowidAlias] = SqlValue.FromInteger(rowid);
            if (hasExpressions && (!hasMissingDefaults || rowid != 0)) evaluate = RowEvaluator(table, rowid, bindings);
            RowConstraints.ComputeGenerated(table, row, RowEvaluator(table,rowid,bindings,pure:true));
            var current = SqlRow.Single(table, rowid, row);
            try
            {
                FireTriggers(target, TriggerEvent.Insert, TriggerTiming.Before, null, current, null);
                if(deferredRowid)
                {
                    rowid=NextRowid(target);
                    if(table.AutoIncrement)
                    {
                        if(rowid<=reservedRowid)rowid=reservedRowid==long.MaxValue?throw new EngineException(ResultCode.Full,"database or disk is full"):reservedRowid+1;
                        reservedRowid=Math.Max(reservedRowid,rowid);
                    }
                    if(table.RowidAlias>=0)row[table.RowidAlias]=SqlValue.FromInteger(rowid);
                    if(hasExpressions)evaluate=RowEvaluator(table,rowid,bindings);
                    RowConstraints.ComputeGenerated(table,row,RowEvaluator(table,rowid,bindings,pure:true));
                    current=SqlRow.Single(table,rowid,row);
                }
                if (target.View is not null)
                {
                    FireTriggers(target, TriggerEvent.Insert, TriggerTiming.InsteadOf, null, current, null);
                    if (command.Returning.Length != 0) output.Add(Project(command.Returning, current, bindings));
                    continue;
                }
                RowConstraints.Validate(table, row, evaluate, ignoreChecks:IgnoreCheckConstraints, overrideConflict: command.OverrideConflict ? command.Conflict : null,evaluatePure:RowEvaluator(table,rowid,bindings,pure:true),evaluateCheck:RowEvaluator(table,rowid,bindings,pure:true,predicate:true));
                SqlRow? conflict = FindConflict(target, current, null, out IndexDefinition? index);
                UpsertPlan? selected = null;
                if (conflict is not null)
                    for (var clause = command.Upsert; clause is not null; clause = clause.Next)
                    {
                        SqlRow? match = FindConflict(target, current, null, out var matchedIndex, clause);
                        if (match is null) continue;
                        selected = clause; conflict = match; index = matchedIndex; break;
                    }
                if (conflict is not null && selected is { } upsert)
                {
                    if (upsert.Nothing) continue;
                    var context = SchemaNames.Equal(command.UpsertAlias, "excluded")
                        ? SqlRow.Single(table, conflict.RowId, conflict.Values, command.UpsertAlias)
                        : new SqlRow([new RowPart(table, command.UpsertAlias, conflict.RowId, conflict.Values), new RowPart(table, "excluded", rowid, row) {QualifiedOnly=true}]);
                    if (upsert.Where is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this, upsert.Where, context, bindings)) != true) continue;
                    var replacement = conflict.Values.ToArray(); long replacementRowid = conflict.RowId;
                    foreach (var (name, value) in ExpressionRuntime.EvaluateAssignments(this, upsert.Assignments, context, bindings))
                    {
                        if (IsRowid(table, name)) { replacementRowid = Rowid(value); if (table.RowidAlias >= 0) replacement[table.RowidAlias] = SqlValue.FromInteger(replacementRowid); }
                        else replacement[table.RequireColumn(name)] = value;
                    }
                    if (table.RowidAlias >= 0) replacementRowid = Rowid(replacement[table.RowidAlias]);
                    current = UpdateOne(target, conflict, replacementRowid, replacement, ConflictAction.Abort, upsert.Assignments.Keys.ToArray(), bindings);
                }
                else
                {
                    if (conflict is not null)
                    {
                        ConflictAction action = command.OverrideConflict ? command.Conflict : index?.Conflict ??
                            (table.RowidAlias >= 0 ? table.PrimaryKey?.Conflict : null) ?? ConflictAction.Abort;
                        if (action == ConflictAction.Ignore) continue;
                        if (action != ConflictAction.Replace) ThrowUnique(table, index, action);
                        ResolveReplacement(target, current, null, command.OverrideConflict ? command.Conflict : null);
                    }
                    if (ForeignKeys && table.ForeignKeys.Count != 0 && !DeferForeignKeys && TriggerDepth == 0 &&
                        command.Conflict != ConflictAction.Replace && conflict is null &&
                        (command.DefaultValues || command.Rows is { Count: 1 }) && command.Returning.Length == 0 &&
                        BoundTriggers(target, TriggerEvent.Insert, TriggerTiming.Before).Length == 0 &&
                        BoundTriggers(target, TriggerEvent.Insert, TriggerTiming.After).Length == 0)
                        ValidateSingleGenericInsertForeignKeys(target, row);
                    if (_foreignAuthorizationState is not null) RecordAuthorizedForeignParentInsert(target, current);
                    WriteRow(target, current); _pendingChanges++;NotifyUpdate(UpdateOperation.Insert,target,rowid);
                    if (!table.WithoutRowid) LastInsertRowId = rowid;
                    FireTriggers(target, TriggerEvent.Insert, TriggerTiming.After, null, current, null);
                }
                if (command.Returning.Length != 0) output.Add(Project(command.Returning, current, bindings));
            }
            catch (EngineException e) when (RowConstraints.GetConflictAction(e) == ConflictAction.Ignore) { }
        }
        // autoIncrementEnd also initializes a missing sequence entry when
        // INSERT SELECT returns no rows. This internal write is not a change.
        if (table.AutoIncrement) UpdateSequence(target, reservedRowid);
        return output;
    }
    private IEnumerable<SqlValue[]> EvaluateInsertRows(IReadOnlyList<SqlExpression[]> rows, SqlValue[] bindings)
    {
        // insert.c consumes VALUES as a coroutine. A later expression failure
        // must not prevent earlier row attempts (including last_insert_rowid).
        foreach (var expressions in rows)
        {
            var values = new SqlValue[expressions.Length];
            for (int i = 0; i < values.Length; i++) values[i] = ExpressionRuntime.Evaluate(this, expressions[i], null, bindings);
            yield return values;
        }
    }
    internal InsertBinding BindInsert(InsertCommand command, ResolvedTable target)
    {
        TableDefinition table = target.Table;
        string[] columns = command.Columns ?? (command.DefaultValues ? [] : WritableColumnNames(table));
        int[] map = new int[columns.Length]; bool[] supplied = new bool[table.Columns.Count];
        // sqlite3Insert binds aTabColMap during compilation. The first ordinary
        // duplicate wins, while rowid/IPK aliases keep the last supplied value.
        if (table.RowidAlias >= 0) supplied[table.RowidAlias] = true;
        int lastRowid=-1;
        for (int i = 0; i < map.Length; i++)
        {
            if (IsRowid(table, columns[i]))
            {
                // insert.c retains only ipkColumn's final source register.
                // Do not coerce discarded earlier aliases during xUpdate.
                if(lastRowid>=0)map[lastRowid]=-2;
                lastRowid=i;map[i]=-1;continue;
            }
            int column = table.RequireColumn(columns[i]);
            if (table.Columns[column].GeneratedSql is not null) throw new EngineException(ResultCode.Error, $"cannot INSERT into generated column \"{columns[i]}\"");
            map[i] = supplied[column] ? -2 : column; supplied[column] = true;
        }
        bool defaults = false;
        for (int i = 0; i < supplied.Length; i++)
            if (!supplied[i] && table.Columns[i].DefaultExpressionSql is not null) { defaults = true; break; }
        ValidateCheckFunctions(table);
        bool buffer = command.Select is { } select && (InsertNeedsBuffer(target) || InsertReadsTarget(select, target, new()));
        return new(target, map, supplied, HasRowExpressions(table), defaults, buffer);
    }
    private static string[] WritableColumnNames(TableDefinition table)
    {
        int count = 0;
        for (int i = 0; i < table.Columns.Count; i++) if (!table.Columns[i].Hidden) count++;
        var names = new string[count]; int at = 0;
        for (int i = 0; i < table.Columns.Count; i++) if (!table.Columns[i].Hidden) names[at++] = table.Columns[i].Name;
        return names;
    }
    private static bool HasRowExpressions(TableDefinition table)
    {
        if (table.Checks.Count != 0) return true;
        for (int i = 0; i < table.Columns.Count; i++)
            if (i != table.RowidAlias && table.Columns[i].DefaultExpressionSql is not null || table.Columns[i].GeneratedSql is not null) return true;
        return false;
    }
    private Func<string, SqlValue[], SqlValue> RowEvaluator(TableDefinition table, long rowid, SqlValue[] bindings,bool pure=false,bool predicate=false)
        => (sql, row) => EvalSql(sql, SqlRow.Single(table, rowid, row), bindings,pure,predicate,generated:pure && !predicate);
    private static readonly Func<string, SqlValue[], SqlValue> NoRowExpressions = static (_, _) =>
        throw new InvalidOperationException("The table has no row expressions to evaluate.");
    internal UpdateBinding BindUpdate(UpdateCommand command, ResolvedTable target)
    {
        string[] names = command.Assignments.Keys.ToArray();
        int[] columns = new int[names.Length];
        for (int i = 0; i < names.Length; i++) columns[i] = IsRowid(target.Table, names[i]) ? -1 : target.Table.RequireColumn(names[i]);
        SqlExpression[] expressions = command.Assignments.Values.ToArray();
        SqlExpression? key = null;
        if (target.View is null && !target.Table.WithoutRowid && command.From.Length == 0 && command.TargetAccess?.IndexHint is null &&
            command.Where is BinaryExpression { Operator: "=" or "==", Left: NameExpression name, Right: LiteralExpression or ParameterExpression } equal &&
            IsRowid(target.Table, name.Parts[^1]) && IsLocalSeekColumn(target, new(command.Table, command.Alias ?? target.Table.Name, "", null), name)) key = equal.Right;
        bool[]? checks = BindUpdateChecks(target.Table, columns);
        ValidateCheckFunctions(target.Table, checks);
        return new(target, names, columns, expressions, expressions.Any(e => e is RowValueElementExpression), key, checks);
    }
    private List<SqlValue[]> Update(UpdateCommand command, SqlValue[] bindings)
    {
        UpdateBinding prepared = command.Binding ?? BindUpdate(command, ResolveTable(command.Table));
        if(command.FromPlan is { } windowInput && HasQueryWindows(windowInput))return UpdateWindowFrom(command,prepared,windowInput,bindings);
        if(prepared.Target.Virtual is not null) return UpdateVirtual(command,prepared,bindings);
        ResolvedTable target = prepared.Target;
        if(target.Schema.Pager.ReadOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        if(command.FromPlan is {Aggregate:true} aggregate)return UpdateAggregateFrom(command,prepared,aggregate,bindings);
        List<SqlValue[]> output = [];
        // update.c's ONEPASS_SINGLE needs no candidate queue or second seek.
        // Limit this path to a proven single integer key with no progress callback
        // that could mutate the image between candidate collection and reload.
        if (prepared.RowidKey is not null && !HasProgress)
        {
            SqlValue key = ExpressionRuntime.Evaluate(this, prepared.RowidKey, null, bindings);
            if (key.Type == StorageClass.Integer)
            {
                MarkSchemaRead(target.Schema);
                TextEncoding encoding = target.Schema.Tree.Encoding;
                if (!target.Schema.Tree.TryBorrowTableRecord(target.Table.RootPage, key.Integer, out ReadOnlySpan<byte> record)) return output;
                SqlRow original = SqlRow.Single(target.Table, key.Integer, DecodeRow(target.Table, record, key.Integer, encoding), command.Alias);
                Tick();
                try
                {
                    SqlRow current = ApplyUpdate(command, prepared, original, null, bindings);
                    if (command.Returning.Length != 0) output.Add(Project(command.Returning, current, bindings));
                }
                catch (EngineException e) when (RowConstraints.GetConflictAction(e) == ConflictAction.Ignore) { }
                return output;
            }
        }
        var fromRows=command.FromPlan is null?null:QueryInputRows(command.FromPlan,bindings,null);
        var sourceRows = command.From.Length == 0 ? DmlCandidates(target, command.Alias, command.Where, bindings,command.TargetAccess,identityOnly:true) :
            command.TargetAccess is { } hinted?AccessRows(PlanMutationAccess(target,hinted,command.Where,command.From),bindings,null,null):ReadRows(target, command.Alias);
        if(sourceRows.Count==0)return output;
        var queue = new MutationRows(target,sourceRows.Count);
        List<Dictionary<string,SqlValue>>? assignments=command.From.Length==0?null:[];
        foreach (SqlRow candidate in sourceRows)
        {
            if (command.From.Length == 0)
            {
                if (command.Where is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this, command.Where, candidate, bindings)) == true)
                    queue.Add(candidate);
                continue;
            }
            var candidates = fromRows!.Select(right=>JoinRows(candidate,right,null)).ToList();
            if(target.View is not null)
            {
                foreach(var joinedCandidate in candidates)
                    if(command.Where is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,command.Where,joinedCandidate,bindings))==true)
                    {queue.Add(joinedCandidate);assignments!.Add(ExpressionRuntime.EvaluateAssignments(this,command.Assignments,joinedCandidate,bindings));}
                continue;
            }
            SqlRow? match = null;
            for (int i = candidates.Count - 1; i >= 0; i--)
                if (command.Where is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this, command.Where, candidates[i], bindings)) == true)
                { match = candidates[i]; break; }
            if (match is not null)
            {queue.Add(candidate);assignments!.Add(ExpressionRuntime.EvaluateAssignments(this,command.Assignments,match,bindings));}
        }
        sourceRows.Clear();
        for(int i=0;i<queue.Count;i++)
        {
            SqlRow? original = queue.Reload(this,i,command.Alias);
            if (original is null) continue;
            Tick();
            try
            {
                SqlRow current = ApplyUpdate(command, prepared, original, assignments?[i], bindings);
                if (command.Returning.Length != 0) output.Add(Project(command.Returning, current, bindings));
            }
            catch (EngineException e) when (RowConstraints.GetConflictAction(e) == ConflictAction.Ignore) { }
        }
        return output;
    }
    private List<SqlValue[]> UpdateAggregateFrom(UpdateCommand command,UpdateBinding prepared,SelectPlan plan,SqlValue[] bindings)
    {
        // The aggregate produces one representative target identity. Preserve
        // the usual queue/reload boundary: RHS evaluation finishes before any
        // triggers or writes, and an empty ordinary target cannot become rowid 0.
        var target=prepared.Target;var queue=new MutationRows(target,1);
        List<Dictionary<string,SqlValue>> assignments=[];
        foreach(var row in GeneralAggregateRows(plan,bindings,null))
        {
            var part=row.Parts.Single(p=>ReferenceEquals(p.Table,target.Table) && SchemaNames.Equal(p.Alias,command.Alias??target.Table.Name));
            var assigned=ExpressionRuntime.EvaluateAssignments(this,command.Assignments,row,bindings);
            if(part.NullExtended && target.View is null)continue;
            queue.Add(new([part]));assignments.Add(assigned);
        }
        List<SqlValue[]> output=[];
        for(int i=0;i<queue.Count;i++)
        {
            var original=queue.Reload(this,i,command.Alias);if(original is null)continue;
            Tick();
            try
            {
                var current=ApplyUpdate(command,prepared,original,assignments[i],bindings);
                if(command.Returning.Length!=0)output.Add(Project(command.Returning,current,bindings));
            }
            catch(EngineException e) when(RowConstraints.GetConflictAction(e)==ConflictAction.Ignore){ }
        }
        return output;
    }
    private SqlRow ApplyUpdate(UpdateCommand command, UpdateBinding prepared, SqlRow original,
        Dictionary<string, SqlValue>? assigned, SqlValue[] bindings)
    {
        TableDefinition table = prepared.Target.Table;
        SqlValue[] values = original.Values.ToArray(); long rowid = original.RowId;
        if (prepared.Tuples && assigned is null) assigned = ExpressionRuntime.EvaluateAssignments(this, command.Assignments, original, bindings);
        for (int i = 0; i < prepared.Columns.Length; i++)
        {
            // Every RHS observes the original row; new values live in a separate
            // array. Tuple/subquery assignments keep their shared evaluation path.
            SqlValue value = assigned is not null ? assigned[prepared.Names[i]] : ExpressionRuntime.Evaluate(this, prepared.Expressions[i], original, bindings);
            int column = prepared.Columns[i];
            if (column < 0) { rowid = Rowid(value); if (table.RowidAlias >= 0) values[table.RowidAlias] = SqlValue.FromInteger(rowid); }
            else values[column] = value;
        }
        return UpdateOne(prepared.Target, original, rowid, values, command.Conflict, prepared.Names, bindings, command.OverrideConflict, prepared.Checks);
    }
    private SqlRow UpdateOne(ResolvedTable target, SqlRow original, long rowid, SqlValue[] values, ConflictAction conflict, string[] columns, SqlValue[] bindings, bool overrideConflict = true, bool[]? checks = null)
    {
        TableDefinition table = target.Table;
        RowConstraints.ApplyAffinities(table, values);
        if (table.RowidAlias >= 0) rowid = Rowid(values[table.RowidAlias]);
        Func<string, SqlValue[], SqlValue> evaluate = HasRowExpressions(table) ? RowEvaluator(table, rowid, bindings) : NoRowExpressions;
        RowConstraints.ComputeGenerated(table, values, RowEvaluator(table,rowid,bindings,pure:true));
        var current = SqlRow.Single(table, rowid, values);
        ulong image=target.Schema.Pager.ImageVersion;
        FireTriggers(target, TriggerEvent.Update, TriggerTiming.Before, original, current, columns);
        if (target.View is not null) { FireTriggers(target, TriggerEvent.Update, TriggerTiming.InsteadOf, original, current, columns); return current; }
        if(image!=target.Schema.Pager.ImageVersion)
        {
            // update.c reloads the original key after BEFORE triggers and
            // keeps their changes to columns not assigned by the outer UPDATE.
            var latest=ReloadMutationRow(target,original);
            if(latest is null)RowConstraints.Throw(ResultCode.Constraint,"row removed by BEFORE UPDATE trigger",ConflictAction.Ignore);
            else
            {
                for(int i=0;i<values.Length;i++)
                    if(i!=table.RowidAlias && table.Columns[i].GeneratedSql is null && !columns.Contains(table.Columns[i].Name,SchemaNames.Comparer))values[i]=latest.Values[i];
                RowConstraints.ComputeGenerated(table,values,RowEvaluator(table,rowid,bindings,pure:true));
                original=latest;
            }
        }
        checks ??= table.Checks.Count == 0 ? null : BindUpdateChecks(table, columns.Select(n => IsRowid(table,n) ? -1 : table.RequireColumn(n)).ToArray());
        RowConstraints.Validate(table, values, evaluate, ignoreChecks:IgnoreCheckConstraints, overrideConflict: overrideConflict ? conflict : null,evaluatePure:RowEvaluator(table,rowid,bindings,pure:true), checkMask:checks,evaluateCheck:RowEvaluator(table,rowid,bindings,pure:true,predicate:true));
        SqlRow? other = FindConflict(target, current, original, out var index,updatedColumns:columns);
        if (other is not null)
        {
            ConflictAction action = overrideConflict ? conflict : index?.Conflict
                ?? (table.RowidAlias >= 0 ? table.PrimaryKey?.Conflict : null) ?? ConflictAction.Abort;
            if (action != ConflictAction.Replace) ThrowUnique(table, index, action);
            ResolveReplacement(target, current, original, overrideConflict ? conflict : null);
        }
        if (HasIgnoredForeignParents || _foreignAuthorizationState is not null) RecordIgnoredForeignDelete(target, original, columns);
        if (_foreignAuthorizationState is not null) RecordAuthorizedForeignParentInsert(target, current, original);
        ReplaceRow(target, original, current,columns);
        RecordUpdatedForeignKeys(target, current, columns);
        Cascade(target, original, current, updated: columns); _pendingChanges++;NotifyUpdate(UpdateOperation.Update,target,current.RowId);
        FireTriggers(target, TriggerEvent.Update, TriggerTiming.After, original, current, columns);
        return current;
    }
    private bool CanClearDelete(DeleteCommand command, ResolvedTable target)
    {
        if (command.Where is not null || command.Returning.Length != 0 || target.View is not null ||
            target.Virtual is not null || target.Table.RootPage <= 1 || command.DisableTruncate || _update is not null)
            return false;
        // Keep this eligibility check allocation-free for ordinary point
        // deletes, which return above before inspecting schema relationships.
        if (TriggersEnabled)
            foreach (var schema in Schemas.Values)
            foreach (var trigger in schema.Catalog.Triggers.Values)
                if (!trigger.Detached && trigger.Event == TriggerEvent.Delete &&
                    SchemaNames.Equal(trigger.TableName, target.Table.Name) &&
                    SchemaNames.Equal(trigger.TableSchema ?? schema.Name, target.Schema.Name)) return false;
        if (!ForeignKeys) return true;
        if (target.Table.ForeignKeys.Count != 0) return false;
        foreach (var table in target.Schema.Catalog.Tables.Values)
        foreach (var key in table.ForeignKeys)
            if (SchemaNames.Equal(key.ParentTable, target.Table.Name)) return false;
        return true;
    }
    private List<SqlValue[]> Delete(DeleteCommand command, SqlValue[] bindings)
    {
        ResolvedTable target = ResolveTable(command.Table);
        if(target.Virtual is not null) return DeleteVirtual(command,target,bindings);
        List<SqlValue[]> output = [];
        if (CanClearDelete(command, target))
        {
            // delete.c emits OP_Clear when no per-row semantics are required.
            // Clearing an index never evaluates its expressions or collations.
            MarkSchemaRead(target.Schema);
            long count = target.Schema.Tree.CountEntries(target.Table.RootPage, Tick);
            if (count == 0) return output;
            EnlistWrite(target.Schema);
            if (target.Table.WithoutRowid) target.Schema.Tree.ReplaceIndex(target.Table.RootPage, []);
            else target.Schema.Tree.ReplaceTable(target.Table.RootPage, []);
            foreach (var index in target.Schema.Catalog.Indexes.Values)
                if (SchemaNames.Equal(index.TableName, target.Table.Name) && index.RootPage != target.Table.RootPage)
                    target.Schema.Tree.ReplaceIndex(index.RootPage, []);
            MarkTableCleared(target.Schema, target.Table.Name);
            _pendingChanges += count;
            return output;
        }
        if(!HasProgress && target.View is null && !target.Table.WithoutRowid && command.TargetAccess?.IndexHint is null &&
            command.Where is BinaryExpression {Operator:"=" or "==",Left:NameExpression name} equal && SingleDeleteKey(equal.Right) &&
            IsRowid(target.Table,name.Parts[^1]) && IsLocalSeekColumn(target,new(command.Table,command.Alias??target.Table.Name,"",null),name))
        {
            var key=(equal.Right is SubqueryExpression?SingleDeleteSubquery(equal.Right,bindings):ExpressionRuntime.Evaluate(this,equal.Right,null,bindings)).ApplyAffinity(Affinity.Integer);
            MarkSchemaRead(target.Schema);var encoding=target.Schema.Tree.Encoding;
            if(key.Type!=StorageClass.Integer || !target.Schema.Tree.TryBorrowTableRecord(target.Table.RootPage,key.Integer,out var record))return output;
            var row=SqlRow.Single(target.Table,key.Integer,DecodeRow(target.Table,record,key.Integer,encoding),command.Alias);
            Tick();
            try
            {if(RemoveOne(target,row,true)){_pendingChanges++;if(command.Returning.Length!=0)output.Add(Project(command.Returning,row,bindings));}}
            catch(EngineException e)when(RowConstraints.GetConflictAction(e)==ConflictAction.Ignore){}
            return output;
        }
        var candidates = DmlCandidates(target, command.Alias, command.Where, bindings,command.TargetAccess);
        if(candidates.Count==0)return output;
        var queue = new MutationRows(target,candidates.Count);
        foreach(var candidate in candidates)
            if(command.Where is null || ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,command.Where,candidate,bindings))==true)
                queue.Add(candidate);
        candidates.Clear();
        for(int i=0;i<queue.Count;i++)
        {
            SqlRow? row = queue.Reload(this,i,command.Alias);
            if (row is null) continue;
            Tick();
            try
            {
                if(!RemoveOne(target, row, true))continue;
                if (target.View is null) { _pendingChanges++; }
                if (command.Returning.Length != 0) output.Add(Project(command.Returning, row, bindings));
            }
            catch (EngineException e) when (RowConstraints.GetConflictAction(e) == ConflictAction.Ignore) { }
        }
        return output;
    }
    private static bool SingleDeleteKey(SqlExpression expression)
        =>expression is LiteralExpression or ParameterExpression ||
          expression is SubqueryExpression query && SqlSemanticValidator.TryGetQuery(query,out var plan) &&
          plan!.CorrelationDepth==0 && plan.BindingState?.AggregateShortcut is not null &&
          plan.Where is null && plan.Sources[0].On is null && plan.Order.Length==0 && plan.Limit is null && plan.Offset is null;
    private SqlValue SingleDeleteSubquery(SqlExpression expression,SqlValue[] bindings)
    {
        // A trigger invoked by INSERT SELECT must not inherit its caller's
        // scalar-result cache. Repeated invocations see the new table image.
        var outer=QueryContext;QueryContext=null;
        try{return ExpressionRuntime.Evaluate(this,expression,null,bindings);}
        finally{QueryContext=outer;}
    }
    internal QueryAccess PlanMutationAccess(ResolvedTable target,SelectSource access,SqlExpression? where,SelectSource[]? from=null,bool identityOnly=false)
    {
        var source=access with {Resolved=target};
        // FROM columns remain visible to the availability proof, so a target
        // scan cannot accidentally use a not-yet-bound joined value as a key.
        SelectSource[] sources=from is {Length:>0}?[source,..from]:[source];
        // UPDATE's candidate queue needs identity and WHERE values only; the
        // current complete row is reloaded before evaluating assignments and
        // triggers. Expand requirements explicitly instead of an unbound '*',
        // which would incorrectly prove any index covering for DELETE.
        IEnumerable<string> names=identityOnly && target.View is null
            ?target.Table.WithoutRowid?target.Table.PrimaryKey!.Columns.Select(c=>c.ColumnName!):["rowid"]
            :target.Table.Columns.Select(c=>c.Name);
        var columns=names.Select(n=>(SqlExpression)new NameExpression([access.Alias,n])).ToList();
        if(where is not null)columns.Add(where); // Keep every value read by the later residual evaluation.
        var plan=new SelectPlan(columns.ToArray(),[],sources,where,[],null,null,false,[],null);
        // The mutation queue re-evaluates the original WHERE before loading
        // the current row; it has no SELECT expression-register binding.
        return PlanAccess(plan,0,where,expressionCovering:false);
    }
    private List<SqlRow> DmlCandidates(ResolvedTable target, string? alias, SqlExpression? where, SqlValue[] bindings,SelectSource? access=null,bool identityOnly=false)
    {
        // Keep read-snapshot ownership even when the bounded seek finds
        // no row. Remaining WHERE evaluation and queued identity reload are unchanged.
        MarkSchemaRead(target.Schema);
        if(access is not null)return MutationAccessRows(PlanMutationAccess(target,access,where,identityOnly:identityOnly),bindings,null);
        var rows=SeekCandidates(target, new(new(target.Schema.Name, target.Table.Name), alias ?? target.Table.Name, "", null), where, bindings, null,identityOnly);
        if(where is null)Count(StatementStatus.FullScanSteps,rows.Count);
        return rows;
    }
    private List<SqlRow> MutationAccessRows(QueryAccess access,SqlValue[] bindings,SqlRow? outer)
    {
        var rows=AccessRows(access,bindings,outer,outer);
        if(!access.Search)Count(StatementStatus.FullScanSteps,rows.Count);
        return rows;
    }
    private SqlRow? ReloadRow(ResolvedTable target, SqlRow queued, string? alias)
    {
        if (target.View is not null) return queued;
        if (!target.Table.WithoutRowid)
        {
            var found = target.Schema.Tree.SeekTable(target.Table.RootPage, queued.RowId);
            return found is { } row ? SqlRow.Single(target.Table, row.RowId, DecodeRow(target.Table, row.Record, row.RowId, target.Schema.Tree.Encoding), alias) : null;
        }
        var pk = new SqlValue[target.Table.PrimaryKey!.Columns.Count];
        for (int i = 0; i < pk.Length; i++) pk[i] = queued.Values[target.Table.RequireColumn(target.Table.PrimaryKey.Columns[i].ColumnName!)];
        byte[]? record = target.Schema.Tree.SeekIndex(target.Table.RootPage, pk, TableFields(target.Table));
        return record is null ? null : SqlRow.Single(target.Table, 0, DecodeRow(target.Table, record, 0, target.Schema.Tree.Encoding), alias);
    }
    // delete.c/update.c retain rowids in a RowSet and composite primary keys in
    // an ephemeral index. Keep one representation per queue: shadow-table
    // range deletion must not pay for two unused references on every rowid.
    private sealed class MutationRows
    {
        private readonly ResolvedTable _target;
        private readonly List<long>? _rowids;
        private readonly List<SqlValue[]>? _primary;
        private readonly List<SqlRow>? _views;
        internal MutationRows(ResolvedTable target,int capacity)
        {
            _target=target;
            if(target.View is not null)_views=new(capacity);
            else if(target.Table.WithoutRowid)_primary=new(capacity);
            else _rowids=new(capacity);
        }
        internal int Count=>_rowids?.Count??_primary?.Count??_views!.Count;
        internal void Add(SqlRow row)
        {
            if(_rowids is not null)_rowids.Add(row.RowId);
            else if(_primary is not null)_primary.Add(RowIdentity(_target.Table,row));
            // UPDATE FROM assignments are already captured separately. OLD
            // belongs to the target view only; retaining joined source parts
            // makes an otherwise valid old.column lookup ambiguous.
            else _views!.Add(row.Parts.Length==1?row:new SqlRow([row.Parts[0]]));
        }
        internal SqlRow? Reload(Database database,int at,string? alias)
        {
            if(_views is not null)return _views[at];
            var table=_target.Table;var tree=_target.Schema.Tree;var encoding=tree.Encoding;
            if(_rowids is not null)
            {
                var found=tree.SeekTable(table.RootPage,_rowids[at]);
                return found is { } row?SqlRow.Single(table,row.RowId,database.DecodeRow(table,row.Record,row.RowId,encoding),alias):null;
            }
            byte[]? record=tree.SeekIndex(table.RootPage,_primary![at],TableFields(table));
            return record is null?null:SqlRow.Single(table,0,database.DecodeRow(table,record,0,encoding),alias);
        }
    }
    private bool RemoveOne(ResolvedTable table, SqlRow row, bool fireTriggers, bool updateHook = true, bool ignoreForeignKeyMismatch = false)
    {
        ulong image=table.Schema.Pager.ImageVersion;
        if (fireTriggers) FireTriggers(table, TriggerEvent.Delete, TriggerTiming.Before, row, null, null);
        if (table.View is not null) { FireTriggers(table, TriggerEvent.Delete, TriggerTiming.InsteadOf, row, null, null); return true; }
        var stored=image==table.Schema.Pager.ImageVersion?row:ReloadMutationRow(table,row);
        // delete.c rechecks the key after BEFORE triggers. A deleted/renamed
        // row contributes neither an outer change nor an AFTER trigger.
        if(stored is null)return false;
        if (HasIgnoredForeignParents || _foreignAuthorizationState is not null) RecordIgnoredForeignDelete(table, stored);
        DeleteRow(table, stored); if(updateHook)NotifyUpdate(UpdateOperation.Delete,table,row.RowId); Cascade(table, row, null, ignoreForeignKeyMismatch);
        if (fireTriggers) FireTriggers(table, TriggerEvent.Delete, TriggerTiming.After, row, null, null);
        return true;
    }
    private void ResolveReplacement(ResolvedTable target, SqlRow current, SqlRow? except, ConflictAction? overrideConflict)
    {
        TableDefinition table = target.Table;
        void RemoveConflict(SqlRow other,bool pinCursor=false)
        {
            // insert.c pins an UPDATE's table cursor while replacement DELETE
            // triggers run. A nested writer must abort instead of invalidating
            // the outer update's row/index records (conflict3-13.1/13.2).
            var previous=_replacementPin;
            if(pinCursor && except is not null && RecursiveTriggers &&
                (BoundTriggers(target,TriggerEvent.Delete,TriggerTiming.Before).Length!=0 || BoundTriggers(target,TriggerEvent.Delete,TriggerTiming.After).Length!=0))
                _replacementPin=new(target.Schema,table.Name,TriggerDepth,previous);
            try{RemoveOne(target,other,RecursiveTriggers,false);}
            finally{_replacementPin=previous;}
        }
        ConflictAction rowidAction = overrideConflict ?? (table.RowidAlias >= 0 ? table.PrimaryKey?.Conflict : null) ?? ConflictAction.Abort;
        SqlRow? RowidConflict()
        {
            if (table.WithoutRowid || except?.RowId == current.RowId) return null;
            var found = target.Schema.Tree.SeekTable(table.RootPage, current.RowId);
            return found is { } row ? SqlRow.Single(table, row.RowId,
                DecodeRow(table, row.Record, row.RowId, target.Schema.Tree.Encoding)) : null;
        }

        // Only a schema-level IPK REPLACE with a different override is
        // deferred (insert.c ipkTop). Explicit INSERT OR REPLACE checks rowid
        // first; a trigger-created collision must reach the final ABORT check.
        bool rowidLast=rowidAction==ConflictAction.Replace && overrideConflict!=ConflictAction.Replace;
        if(!rowidLast && RowidConflict() is { } initialRowidConflict)
        {
            if(rowidAction!=ConflictAction.Replace)ThrowUnique(table,null,rowidAction);
            RemoveConflict(initialRowidConflict);
        }

        // build.c puts newer indexes first, moving REPLACE constraints behind
        // other constraints. insert.c checks each once and postpones IPK REPLACE
        // until last. A trigger can create a conflict with an earlier check.
        var indexes = target.Schema.Catalog.Indexes.Values
            .Where(index => index.Unique && SchemaNames.Equal(index.TableName, table.Name)).Reverse().ToArray();
        if (table.WithoutRowid)
        {
            var primary = new IndexDefinition { Name = "PRIMARY KEY", TableName = table.Name, PrimaryKey = true,
                Unique = true, RootPage = table.RootPage, Terms = table.PrimaryKey!.Columns, Conflict = table.PrimaryKey.Conflict };
            indexes = [.. indexes, primary];
        }
        for (int pass = 0; pass < 2; pass++)
            foreach (var index in indexes)
            {
                if ((index.Conflict == ConflictAction.Replace ? 1 : 0) != pass) continue;
                var other = FindIndexConflict(target, current, except, index, null);
                if (other is null) continue;
                ConflictAction action = overrideConflict ?? index.Conflict;
                if (action != ConflictAction.Replace) ThrowUnique(table, index, action);
                RemoveConflict(other,pinCursor:true);
            }
        if (rowidLast && RowidConflict() is { } rowidConflict)
            RemoveConflict(rowidConflict);

        // sqlite3GenerateConstraintChecks rechecks with OE_Abort after replace
        // triggers/FK actions. Repeatedly replacing fresh conflicts can loop
        // forever and incorrectly retain earlier rows of a FAIL statement.
        if (FindConflict(target, current, except, out var failed) is not null)
            ThrowUnique(table, failed, ConflictAction.Abort);
    }
    private SqlRow? ReloadMutationRow(ResolvedTable target,SqlRow original)
    {
        var table=target.Table;var tree=target.Schema.Tree;
        if(!table.WithoutRowid)
        {
            var found=tree.SeekTable(table.RootPage,original.RowId);
            return found is { } row?SqlRow.Single(table,row.RowId,DecodeRow(table,row.Record,row.RowId,tree.Encoding)):null;
        }
        var key=RowIdentity(table,original);
        var record=tree.SeekIndex(table.RootPage,key,TableFields(table));
        return record is null?null:SqlRow.Single(table,0,DecodeRow(table,record,0,tree.Encoding));
    }
    private sealed record ReplacementPin(DatabaseSchema Schema,string Table,int Depth,ReplacementPin? Previous);
    private ReplacementPin? _replacementPin;
    private void CheckReplacementPin(DatabaseSchema schema,string table)
    {
        for(var pin=_replacementPin;pin is not null;pin=pin.Previous)
            if(TriggerDepth>pin.Depth && ReferenceEquals(schema,pin.Schema) && SchemaNames.Equal(table,pin.Table))
                throw new EngineException(ResultCode.ConstraintPinned,"constraint failed");
    }
    private SqlRow? FindConflict(ResolvedTable target, SqlRow current, SqlRow? except, out IndexDefinition? failed, UpsertPlan? clause = null,string[]? updatedColumns=null)
    {
        TableDefinition table = target.Table; failed = null;
        if (!table.WithoutRowid && (except is null || except.RowId != current.RowId)
            && (clause is null || clause.Target.Length == 0 || clause.Target.Length == 1 && clause.Target[0].ColumnName is string column && IsRowid(table, column)))
        {
            var existing = target.Schema.Tree.SeekTable(table.RootPage, current.RowId);
            if (existing is { } found && (except is null || except.RowId != found.RowId))
                return SqlRow.Single(table, found.RowId, DecodeRow(table, found.Record, found.RowId, target.Schema.Tree.Encoding));
        }
        if (table.WithoutRowid)
        {
            var primary = new IndexDefinition { Name = "PRIMARY KEY", TableName = table.Name, PrimaryKey = true, Unique = true, RootPage = table.RootPage, Terms = table.PrimaryKey!.Columns, Conflict = table.PrimaryKey.Conflict };
            var row = FindIndexConflict(target, current, except, primary, clause);
            if (row is not null) { failed = primary; return row; }
        }
        foreach (IndexDefinition index in target.Schema.Catalog.Indexes.Values)
        {
            if (!index.Unique || !SchemaNames.Equal(index.TableName, table.Name)) continue;
            if(updatedColumns is not null && !IndexAffectedByUpdate(index,table,updatedColumns))continue;
            var row = FindIndexConflict(target, current, except, index, clause);
            if (row is not null) { failed = index; return row; }
        }
        return null;
    }
    private SqlRow? FindIndexConflict(ResolvedTable target, SqlRow current, SqlRow? except, IndexDefinition index, UpsertPlan? clause)
    {
        TableDefinition table = target.Table;
        if (clause is not null && clause.Target.Length != 0 && !SqlSemanticValidator.MatchesTarget(clause, index, table)) return null;
        if (index.WhereSql is not null && ExpressionRuntime.Truth(EvalSql(index.WhereSql, current, [],pure:true)) != true) return null;
        IndexStorageLayout layout = IndexLayout(index, table);
        var prefix = new SqlValue[index.Terms.Count]; bool hasNull = false;
        for (int i = 0; i < prefix.Length; i++)
        {
            prefix[i] = layout.Columns[i] >= 0 ? current.Values[layout.Columns[i]] : EvalSql(index.Terms[i].ExpressionSql, current, [],pure:true);
            hasNull |= prefix[i].Type == StorageClass.Null;
        }
        if (hasNull) return null;
        bool primary = table.WithoutRowid && index.PrimaryKey;
        byte[]? record = target.Schema.Tree.SeekIndex(index.RootPage, prefix, primary ? TableFields(table) : IndexFields(index, table));
        if (record is null) return null;
        SqlRow row;
        if (primary) row = SqlRow.Single(table, 0, DecodeRow(table, record, 0, target.Schema.Tree.Encoding));
        else
        {
            SqlValue[] key = RecordCodec.Decode(record, target.Schema.Tree.Encoding);
            if (!table.WithoutRowid)
            {
                long id = key[^1].Integer;
                var found = target.Schema.Tree.SeekTable(table.RootPage, id)
                    ?? throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
                row = SqlRow.Single(table, id, DecodeRow(table, found.Record, id, target.Schema.Tree.Encoding));
            }
            else
            {
                int suffix = index.Terms.Count;
                var pk = new SqlValue[table.PrimaryKey!.Columns.Count];
                for (int i = 0; i < pk.Length; i++)
                {
                    IndexTerm term = table.PrimaryKey.Columns[i]; int at = -1;
                    for (int n = 0; n < index.Terms.Count; n++)
                    {
                        IndexTerm candidate = index.Terms[n];
                        if (candidate.ColumnName is not null && SchemaNames.Equal(candidate.ColumnName, term.ColumnName!) && SchemaNames.Equal(candidate.Collation, term.Collation))
                        { at = n; break; }
                    }
                    pk[i] = key[at >= 0 ? at : suffix++];
                }
                byte[] stored = target.Schema.Tree.SeekIndex(table.RootPage, pk, TableFields(table))
                    // upsert.c verifies the WITHOUT ROWID primary key with
                    // OP_Found and aborts with this explicit corruption error.
                    ?? throw new EngineException(ResultCode.Corrupt, "corrupt database");
                row = SqlRow.Single(table, 0, DecodeRow(table, stored, 0, target.Schema.Tree.Encoding));
            }
        }
        if (except is not null && (table.WithoutRowid ? SamePrimaryKey(table, row, except) : except.RowId == row.RowId)) return null;
        return row;
    }
    private bool SamePrimaryKey(TableDefinition table, SqlRow left, SqlRow right)
        => RowConstraints.KeyEquals(left.Values, right.Values, table.PrimaryKey!.Columns, table, RowEvaluator(table, 0, []), true);
    private static void ThrowUnique(TableDefinition table, IndexDefinition? index, ConflictAction action)
        => RowConstraints.Throw(index is null ? table.RowidAlias < 0 ? ResultCode.ConstraintRowid : ResultCode.ConstraintPrimaryKey : index.PrimaryKey ? ResultCode.ConstraintPrimaryKey : ResultCode.ConstraintUnique,
            "UNIQUE constraint failed: " + (index is not null && index.Terms.Any(t=>t.ColumnName is null)?"index '"+index.Name+"'":
                string.Join(", ", index?.Terms.Select(t => table.Name + "." + t.ColumnName) ?? [table.Name + "." + (table.RowidAlias >= 0 ? table.Columns[table.RowidAlias].Name : "rowid")])), action);
    internal static bool IsRowid(TableDefinition table, string name) => !table.WithoutRowid &&
        (table.RowidAlias >= 0 && SchemaNames.Equal(name, table.Columns[table.RowidAlias].Name) || table.FindColumn(name) < 0 && (SchemaNames.Equal(name, "rowid") || SchemaNames.Equal(name, "_rowid_") || SchemaNames.Equal(name, "oid")));
    private static long Rowid(SqlValue value)
    {
        SqlValue number = value.ApplyAffinity(Affinity.Numeric);
        if (number.Type != StorageClass.Integer) throw new EngineException(ResultCode.Mismatch, "datatype mismatch");
        return number.Integer;
    }
    private long NextRowid(ResolvedTable table)
    {
        long maximum = table.Schema.Tree.LastRowId(table.Table.RootPage) ?? 0;
        if (table.Table.AutoIncrement) maximum = Math.Max(0, maximum);
        if (table.Table.AutoIncrement)
            foreach (SqlRow row in ReadSequence(table,RequireSequenceTable(table))) if (SchemaNames.Equal(row.Values[0].GetText(), table.Table.Name)) maximum = Math.Max(maximum, row.Values[1].ToInteger());
        if (maximum != long.MaxValue) return maximum + 1;
        if (table.Table.AutoIncrement) throw new EngineException(ResultCode.Full, "database or disk is full");
        return RandomRowid(table);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private long RandomRowid(ResolvedTable table)
    {
        // vdbe.c/OP_NewRowid masks to 62 random bits, adds one, and
        // permits 100 attempts. Keep entropy and retry state off the common
        // monotonically increasing allocation path; use the selected VFS.
        var vfs=Options.Vfs??PlatformVfs.Default;
        Span<byte> bytes=stackalloc byte[8];
        for(int i=0;i<100;i++)
        {
            vfs.FillRandom(bytes);
            long candidate=(BinaryPrimitives.ReadInt64LittleEndian(bytes)&(long.MaxValue>>1))+1;
            if(table.Schema.Tree.SeekTable(table.Table.RootPage,candidate) is null)return candidate;
        }
        throw new EngineException(ResultCode.Full, "database or disk is full");
    }
    internal TableDefinition RequireSequenceTable(ResolvedTable table)
    {
        // insert.c/autoIncBegin checks metadata before generating any writes.
        if(!table.Schema.Catalog.Tables.TryGetValue("sqlite_sequence",out var sequence) ||
            sequence.WithoutRowid || sequence.Columns.Count!=2)
            throw new EngineException(ResultCode.CorruptSequence,"database disk image is malformed");
        return sequence;
    }
    private List<SqlRow> ReadSequence(ResolvedTable table,TableDefinition sequence)
    {
        try{return ReadRows(new(table.Schema,sequence));}
        catch(EngineException error) when(error.PrimaryCode==ResultCode.Corrupt)
        {throw new EngineException(error.Code,"database disk image is malformed",error);}
    }
    private void UpdateSequence(ResolvedTable table, long rowid)
    {
        var sequence=RequireSequenceTable(table);
        var target = new ResolvedTable(table.Schema, sequence); var rows = ReadSequence(table,sequence);
        SqlRow? row = rows.FirstOrDefault(r => SchemaNames.Equal(r.Values[0].GetText(), table.Table.Name));
        if (row is not null && row.Values[1].ToInteger() >= rowid) return;
        long key = row?.RowId ?? (rows.Count == 0 ? 1 : rows.Max(r => r.RowId) + 1);
        WriteRow(target, SqlRow.Single(sequence, key, [SqlValue.FromText(table.Table.Name), SqlValue.FromInteger(rowid)]));
    }
    // OP_Program checks active frames only when recursive firing is disabled.
    // Keep one entry per invocation, including repeated recursive identities.
    private readonly List<string> _activeTriggers = [];
    private bool IsTriggerActive(string identity)
    {
        for (int i = _activeTriggers.Count - 1; i >= 0; i--)
            if (SchemaNames.Equal(_activeTriggers[i], identity)) return true;
        return false;
    }
    internal sealed class TriggerStatement
    {
        internal ParsedSqlStatement? Parsed;
        internal SqlCommand? Command;
        internal long SchemaVersion = -1, LimitsRevision = -1;
        internal long AuthorizationGeneration=-1;
        internal bool ForeignKeys;
        internal PrepareOptions Options;
        internal Stack<InsertRegisters>? InsertFrames;
        internal bool DeferredInsertFrames;
        internal ConditionalWeakTable<SqlProgram,TriggerStatement>? VirtualOwners;
    }
    private ConditionalWeakTable<TriggerDefinition, TriggerStatement[]>? _triggerPrograms;
    private long _triggerAuthorizationGeneration;
    internal sealed class BoundTrigger(DatabaseSchema schema, TriggerDefinition trigger, string identity)
    {
        internal readonly DatabaseSchema Schema = schema;
        internal readonly TriggerDefinition Trigger = trigger;
        internal readonly string Identity = identity;
        internal TriggerStatement[]? Programs;
        internal TriggerStatement? WhenProgram;
    }
    internal sealed class TriggerBindings(SchemaCatalog catalog, DatabaseSchema? temp)
    {
        internal readonly SchemaCatalog Catalog = catalog;
        internal readonly DatabaseSchema? Temp = temp;
        internal readonly SchemaCatalog? TempCatalog = temp?.Catalog;
        internal readonly BoundTrigger[]?[] Sets = new BoundTrigger[9][];
    }
    private BoundTrigger[] BoundTriggers(ResolvedTable table, TriggerEvent kind, TriggerTiming timing)
    {
        DatabaseSchema? temp = null;
        if (table.Schema.Name != "temp") Schemas.TryGetValue("temp", out temp);
        TriggerBindings? binding = table.Triggers;
        if (binding is null || !ReferenceEquals(binding.Catalog, table.Schema.Catalog) ||
            !ReferenceEquals(binding.Temp, temp) || !ReferenceEquals(binding.TempCatalog, temp?.Catalog))
            table.Triggers = binding = new(table.Schema.Catalog, temp);
        int slot = (int)kind * 3 + (int)timing;
        if (binding.Sets[slot] is { } cached) return cached;
        List<BoundTrigger>? triggers = null;
        if (temp is not null) CollectTriggers(temp, table, kind, timing, ref triggers);
        if (TriggersEnabled || table.Schema.Name == "temp")
        {
            int start = triggers?.Count ?? 0;
            CollectTriggers(table.Schema, table, kind, timing, ref triggers);
            // trigger.c prepends local triggers as schema rows are loaded.
            // External TEMP triggers keep their separate precedence/order.
            if (triggers is not null) triggers.Reverse(start, triggers.Count - start);
        }
        return binding.Sets[slot] = triggers?.ToArray() ?? [];
    }
    private void FireTriggers(ResolvedTable table, TriggerEvent kind, TriggerTiming timing, SqlRow? old, SqlRow? current, string[]? columns)
    {
        BoundTrigger[] triggers = BoundTriggers(table, kind, timing);
        // Capture the complete matching trigger set before any trigger runs, as
        // trigger execution may modify schema state or recursively invoke DML.
        foreach (BoundTrigger bound in triggers)
        {
            DatabaseSchema triggerSchema = bound.Schema; TriggerDefinition trigger = bound.Trigger; string identity = bound.Identity;
            if (!RecursiveTriggers && IsTriggerActive(identity)) continue;
            if (columns is not null && trigger.UpdateColumns.Count != 0 && !TriggerColumnsOverlap(columns, trigger.UpdateColumns)) continue;
            if (!CanEnterTrigger()) throw new EngineException(ResultCode.Error, "triggers nested too deep");
            SqlRow? previousOld = TriggerOld, previousNew = TriggerNew; string? previousSchema = TriggerSchema; long changes = Changes, rowid = LastInsertRowId;
            var previousBinding=TriggerBinding;TriggerBinding=(table.Table,kind);
            string? previousAuthorization=AuthorizationContext,previousAuthorizationSchema=TriggerAuthorizationSchema;
            AuthorizationContext=trigger.Name;TriggerAuthorizationSchema=table.Schema.Name;
            TriggerOld = old; TriggerNew = current; TriggerSchema = triggerSchema.Name == "temp" ? null : triggerSchema.Name; TriggerDepth++; _activeTriggers.Add(identity);
            try
            {
                if(TraceEnabled)Trace(TraceEvents.Statement,CurrentStatement,sql:"-- TRIGGER "+trigger.Name);
                if(trigger.WhenSql is not null)
                {
                    var parts=new RowPart[(old is null?0:1)+(current is null?0:1)];int part=0;
                    if(old is not null)parts[part++]=old.Parts[0] with {Alias="old"};
                    if(current is not null)parts[part]=current.Parts[0] with {Alias="new"};
                    if(ExpressionRuntime.Truth(EvalSql(trigger.WhenSql,new SqlRow(parts),[]))!=true)continue;
                }
                _triggerPrograms ??= new();
                var programs = bound.Programs ??= _triggerPrograms.GetValue(trigger, static key => NewTriggerStatements(key.Statements.Count));
                if (programs.Length != trigger.Statements.Count)
                {
                    _triggerPrograms.Remove(trigger);
                    programs = NewTriggerStatements(trigger.Statements.Count);
                    _triggerPrograms.Add(trigger, programs);
                    bound.Programs = programs;
                }
                for (int position = 0; position < programs.Length; position++)
                {
                    string sql = trigger.Statements[position];
                    Tick();
                    if(TraceEnabled)Trace(TraceEvents.Statement,CurrentStatement,sql:"-- "+sql.Trim().TrimEnd(';'));
                    // trigger.c getRowTrigger retains a compiled SubProgram.
                    // Active invocations own separate register frames; recursive
                    // calls can reuse only frames returned by completed calls.
                    // Authorization is retained for this outer DML execution.
                    TriggerStatement cached = PrepareTriggerStatement(programs[position], sql);
                    if(cached.DeferredInsertFrames)
                    {
                        // Preflight compilation has no OLD/NEW row. Like
                        // OP_Program, acquire the execution frame when firing,
                        // with this trigger's pseudo-row layout, then reuse it.
                        var frame=InsertRegisters.TryCreate(this,(InsertCommand)cached.Command!);
                        cached.DeferredInsertFrames=false;
                        if(frame is not null){cached.InsertFrames=new();cached.InsertFrames.Push(frame);}
                    }
                    if (cached.InsertFrames is not { } frames) ExecuteCommand(cached.Command!, []);
                    else
                    {
                        InsertRegisters frame = frames.TryPop(out var available) ? available : InsertRegisters.TryCreate(this, (InsertCommand)cached.Command!)!;
                        try { ExecuteCommand(cached.Command!, [], frame); }
                        finally { frame.Clear(); frames.Push(frame); }
                    }
                }
            }
            finally { AuthorizationContext=previousAuthorization;TriggerAuthorizationSchema=previousAuthorizationSchema;TriggerDepth--; _activeTriggers.RemoveAt(_activeTriggers.Count - 1); TriggerOld = previousOld; TriggerNew = previousNew; TriggerSchema = previousSchema; TriggerBinding=previousBinding; Changes = changes; LastInsertRowId = rowid; }
        }
    }
    private TriggerStatement PrepareTriggerStatement(TriggerStatement cached, string sql)
    {
        var template=cached;
        if(template.VirtualOwners is { } owners && CurrentStatement is { } statement)
            cached=owners.GetValue(statement.Program,static _=>new());
        // Trigger bodies bind at Step in this API. Retain the owning
        // statement's prepare policy instead of the restored ambient default.
        var options = CurrentStatement?.Options ?? PreparationOptions;
        if (cached.Parsed is null || cached.Parsed.Sql != sql || cached.LimitsRevision != Limits.Revision)
        { cached.Parsed = SqlParser.ParseForExecution(sql, Limits); cached.Command = null; }
        if (cached.Command is null || cached.SchemaVersion != SchemaVersion || cached.LimitsRevision != Limits.Revision
            || cached.ForeignKeys != ForeignKeys || cached.Options != options || Authorizer is not null && cached.AuthorizationGeneration!=_triggerAuthorizationGeneration)
        {
            var previousOptions = PreparationOptions;
            long virtualGeneration=_applicationVirtualPlanGeneration;
            try { PreparationOptions = options; cached.Command = SqlCompiler.Compile(this, cached.Parsed).Command; }
            finally { PreparationOptions = previousOptions; }
            cached.SchemaVersion = SchemaVersion; cached.LimitsRevision = Limits.Revision; cached.ForeignKeys = ForeignKeys;
            cached.Options = options;
            cached.AuthorizationGeneration=_triggerAuthorizationGeneration;
            cached.InsertFrames = null;
            cached.DeferredInsertFrames=cached.Command is InsertCommand {Rows:{Count:1} rows} &&
                rows[0].Any(expression=>expression is not (LiteralExpression or ParameterExpression));
            if (!cached.DeferredInsertFrames && cached.Command is InsertCommand insert && InsertRegisters.TryCreate(this, insert) is { } frame)
            { cached.InsertFrames = new(); cached.InsertFrames.Push(frame); }
            // trigger.c owns observable xBestIndex callbacks in the outer
            // program. Preserve each prepared owner's plan across resets and
            // interleaving; ordinary trigger programs keep their shared cache.
            if(virtualGeneration!=_applicationVirtualPlanGeneration && template.VirtualOwners is null && CurrentStatement is { } owner)
            {
                template.VirtualOwners=new();
                template.VirtualOwners.Add(owner.Program,cached);
            }
        }
        return cached;
    }
    private HashSet<string>? _compilingTriggers;
    internal void PrepareDmlTriggers(ResolvedTable table, TriggerEvent kind, string[]? columns = null)
    {
        if(table.Schema.Catalog.Triggers.Count==0 && (!Schemas.TryGetValue("temp",out var temp) || temp.Catalog.Triggers.Count==0))return;
        for(int timing=0;timing<3;timing++)
        foreach(var bound in BoundTriggers(table,kind,(TriggerTiming)timing))
        {
            var trigger=bound.Trigger;
            if(columns is not null && trigger.UpdateColumns.Count!=0 && !TriggerColumnsOverlap(columns,trigger.UpdateColumns))continue;
            if(!(_compilingTriggers??=new(SchemaNames.Comparer)).Add(bound.Identity))continue;
            if(!CanEnterTrigger())
            {
                _compilingTriggers.Remove(bound.Identity);
                throw new EngineException(ResultCode.Error,"triggers nested too deep");
            }
            string? previousSchema=TriggerSchema;TriggerSchema=bound.Schema.Name=="temp"?null:bound.Schema.Name;TriggerDepth++;
            string? previousAuthorization=AuthorizationContext;AuthorizationContext=trigger.Name;
            string? previousAuthorizationSchema=TriggerAuthorizationSchema;TriggerAuthorizationSchema=table.Schema.Name;
            var previousBinding=TriggerBinding;TriggerBinding=(table.Table,kind);
            try
            {
                // trigger.c resolves WHEN alongside the trigger subprogram,
                // before any outer row or change counter can be modified.
                if(trigger.WhenSql is { } when)
                    PrepareTriggerStatement(bound.WhenProgram??=new(),bound.WhenProgram.Parsed?.Sql??"SELECT "+when);
                _triggerPrograms??=new();
                var programs=bound.Programs??=_triggerPrograms.GetValue(trigger,static key=>NewTriggerStatements(key.Statements.Count));
                for(int i=0;i<programs.Length;i++)
                {
                    var prepared=PrepareTriggerStatement(programs[i],trigger.Statements[i]);
                    // trigger.c compiles the complete reachable subprogram
                    // chain before the outer INSERT can change a row/counter.
                    // The active set terminates recursive trigger cycles.
                    var nested=prepared.Command!;
                    while(nested is WithCommand with)nested=with.Command;
                    if(nested is InsertCommand {Binding:{ } insert})PrepareDmlTriggers(insert.Target,TriggerEvent.Insert);
                    else if(nested is UpdateCommand {Binding:{ } update})PrepareDmlTriggers(update.Target,TriggerEvent.Update,update.Names);
                    else if(nested is DeleteCommand delete)PrepareDmlTriggers(ResolveTable(delete.Table),TriggerEvent.Delete);
                }
            }
            finally{AuthorizationContext=previousAuthorization;TriggerAuthorizationSchema=previousAuthorizationSchema;TriggerDepth--;TriggerSchema=previousSchema;TriggerBinding=previousBinding;_compilingTriggers.Remove(bound.Identity);}
        }
    }
    private static TriggerStatement[] NewTriggerStatements(int count)
    {
        var statements = new TriggerStatement[count];
        for (int i = 0; i < statements.Length; i++) statements[i] = new();
        return statements;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanEnterTrigger() => TriggerDepth < Limits[LimitCategory.TriggerDepth] &&
        // SQLite OP_Program uses heap frames. Our nested DML currently uses
        // managed stack frames, so reserve enough stack to report a SQL error
        // and unwind the statement. Ordinary shallow triggers avoid the probe.
        (TriggerDepth < 16 || RuntimeHelpers.TryEnsureSufficientExecutionStack());
    private static void CollectTriggers(DatabaseSchema schema, ResolvedTable table, TriggerEvent kind, TriggerTiming timing,
        ref List<BoundTrigger>? triggers)
    {
        foreach (TriggerDefinition trigger in schema.Catalog.Triggers.Values)
            if (!trigger.Detached && SchemaNames.Equal(trigger.TableName, table.Table.Name)
                // trigger.c ignores a persisted target qualifier when loading
                // non-TEMP triggers: an attached file may reopen as main.
                && SchemaNames.Equal(schema.Name=="temp"?trigger.TableSchema??schema.Name:schema.Name, table.Schema.Name) && trigger.Event == kind && trigger.Timing == timing)
                (triggers ??= []).Add(new(schema, trigger, schema.Name + "." + trigger.Name));
    }
    private static bool TriggerColumnsOverlap(string[] changed, IReadOnlyList<string> requested)
    {
        for (int i = 0; i < changed.Length; i++)
            for (int n = 0; n < requested.Count; n++)
                if (SchemaNames.Equal(changed[i], requested[n])) return true;
        return false;
    }
    private void Cascade(ResolvedTable parent, SqlRow old, SqlRow? current, bool ignoreForeignKeyMismatch = false, string[]? updated = null)
    {
        if (!ForeignKeys) return;
        long changes = Changes, pending = _pendingChanges;
        try
        {
        foreach (var binding in BindForeignChildren(parent, ignoreForeignKeyMismatch))
        {
            TableDefinition child = binding.Child; ForeignKeyDefinition foreign = binding.Key;
            if (updated is not null && !ForeignParentKeyModified(parent.Table, foreign, updated)) continue;
            if (current is not null && RowConstraints.ForeignKeyMatches(child, ParentAsChild(child, foreign, parent.Table, old.Values), foreign, parent.Table, current.Values)) continue;
            ForeignKeyAction selectedAction = current is null ? foreign.OnDelete : foreign.OnUpdate;
            // fkey.c executes one trigger subprogram for each action, even
            // when its child scan is empty. OP_Init traces that invocation
            // using the owning statement; NO ACTION has no subprogram.
            if(TraceEnabled && selectedAction!=ForeignKeyAction.NoAction &&
                (selectedAction!=ForeignKeyAction.Restrict || !DeferForeignKeys))
                Trace(TraceEvents.Statement,CurrentStatement);
            foreach (SqlRow row in ForeignChildRows(parent, binding, old, selectedAction == ForeignKeyAction.Restrict && !DeferForeignKeys))
            {
                if (RowConstraints.ForeignKeyIsNull(child, row.Values, foreign) || !ForeignChildMatches(child, row.Values, foreign, parent.Table, old.Values)) continue;
                ForeignKeyAction action = current is null ? foreign.OnDelete : foreign.OnUpdate;
                // fkey.c suppresses RESTRICT triggers while defer_foreign_keys is set.
                if (action == ForeignKeyAction.Restrict && DeferForeignKeys) action = ForeignKeyAction.NoAction;
                if (action == ForeignKeyAction.Restrict) throw new EngineException(ResultCode.ConstraintTrigger, "FOREIGN KEY constraint failed");
                if (action == ForeignKeyAction.NoAction)
                {
                    ActiveWriteScope?.RecordForeignKeyRow(new(parent.Schema, child), row, foreign);
                    continue;
                }
                if (!CanEnterTrigger()) throw new EngineException(ResultCode.Error, "triggers nested too deep");
                TriggerDepth++;
                try
                {
                    var target = new ResolvedTable(parent.Schema, child);
                    if (action == ForeignKeyAction.Cascade && current is null) { if(RemoveOne(target, row, true))TotalChanges++; }
                    else
                    {
                        var values = row.Values.ToArray();
                        for (int i = 0; i < foreign.Columns.Count; i++)
                        {
                            if (_activeForeignAuthorization?.IgnoresActionColumn(foreign, foreign.Columns[i]) == true) continue;
                            int column = child.RequireColumn(foreign.Columns[i]);
                            values[column] = action == ForeignKeyAction.Cascade
                                ? current!.Values[parent.Table.RequireColumn(foreign.ParentColumns.Count != 0 ? foreign.ParentColumns[i] : parent.Table.PrimaryKey!.Columns[i].ColumnName!)]
                                : action == ForeignKeyAction.SetNull || child.Columns[column].DefaultExpressionSql is null
                                    ? SqlValue.Null : ForeignActionDefault(child.Columns[column]);
                        }
                        UpdateOne(target, row, row.RowId, values, ConflictAction.Abort, foreign.Columns.ToArray(), []);
                    }
                }
                finally { TriggerDepth--; }
            }
        }
        }
        finally { TotalChanges += _pendingChanges - pending; _pendingChanges = pending; Changes = changes; }
    }
    private SqlValue ForeignActionDefault(ColumnDefinition column)
    {
        // fkey.c copies the default into an action trigger, whose name
        // resolution does apply IS TRUE/FALSE truth conversion. Default
        // identifiers are constants, never columns from the child row.
        string sql = column.DefaultIsParenthesized ? column.DefaultSql! : column.DefaultExpressionSql!;
        return EvalSql(sql, null, []);
    }
    private static SqlValue[] ParentAsChild(TableDefinition child, ForeignKeyDefinition foreign, TableDefinition parent, SqlValue[] parentRow)
    {
        var row = new SqlValue[child.Columns.Count];
        for (int i = 0; i < foreign.Columns.Count; i++)
        {
            string column = foreign.ParentColumns.Count != 0 ? foreign.ParentColumns[i] : parent.PrimaryKey!.Columns[i].ColumnName!;
            row[child.RequireColumn(foreign.Columns[i])] = parentRow[parent.RequireColumn(column)];
        }
        return row;
    }
}
