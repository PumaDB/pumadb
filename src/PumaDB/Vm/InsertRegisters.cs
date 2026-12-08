using PumaDB.Api;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

// A single VALUES row can live in VM cells, as in SQLite's INSERT program.
// The generic path retains trigger/RETURNING/expression row lifetimes.
internal sealed class InsertRegisters(InsertBinding binding, SqlExpression[] expressions,
    RowWriteExpressions? rowExpressions, WriteIndexRegisters[] indexes, int triggerTimings, TriggerInputRegisters? input, ConflictAction? conflict)
{
    internal bool HasTriggers => triggerTimings != 0;
    internal bool HasBeforeTriggers => (triggerTimings & (1 << (int)TriggerTiming.Before)) != 0;
    internal bool HasAfterTriggers => (triggerTimings & (1 << (int)TriggerTiming.After)) != 0;
    internal bool ReplaceRowid => conflict == ConflictAction.Replace;
    internal InsertBinding Binding => binding;
    internal RowWriteExpressions? Expressions => rowExpressions;
    internal WriteIndexRegisters[] Indexes => indexes;
    internal (int Column, Affinity Affinity)[] Affinities { get; } = RowConstraints.BindAffinities(binding.Target.Table);
    internal RowValidationProgram? Validation { get; } = RowValidationProgram.Create(binding.Target.Table, rowExpressions, conflict);
    private readonly (int Column, RowWriteExpressions.BoundExpression Expression)[] _defaults = BindDefaults(binding, rowExpressions);
    internal byte[]? RecordBuffer;
    internal Database.ForeignParentBinding[]? ForeignParents;
    internal SqlValue[] Row { get; } = new SqlValue[binding.Target.Table.Columns.Count];
    private RowPart? _triggerPart;
    private SqlRow? _triggerRow;
    internal SqlRow TriggerRow(long rowid)
    {
        if (_triggerPart is null)
        {
            _triggerPart = new(binding.Target.Table, binding.Target.Table.Name, rowid, Row);
            _triggerRow = new([_triggerPart]);
        }
        _triggerPart.RowId = rowid;
        return _triggerRow!;
    }
    internal SqlValue Load(Database database, SqlValue[] parameters)
    {
        rowExpressions?.Start(parameters);
        ReadOnlySpan<SqlValue> supplied = input is null ? default : input.Load(database, parameters);
        SqlValue rowid = SqlValue.Null;
        for (int i = 0; i < expressions.Length; i++)
        {
            SqlValue value = input is not null ? supplied[i] : expressions[i] is LiteralExpression literal ? literal.Value :
                expressions[i] is ParameterExpression p && (uint)(p.Index - 1) < (uint)parameters.Length ? parameters[p.Index - 1] : SqlValue.Null;
            int column = binding.Columns[i];
            if (column == -1) rowid = value;
            else if (column >= 0) Row[column] = value;
        }
        foreach (var item in _defaults) Row[item.Column] = item.Expression.Evaluate(Row, rowExpressions!.Rowid);
        return rowid;
    }
    private static (int, RowWriteExpressions.BoundExpression)[] BindDefaults(InsertBinding binding, RowWriteExpressions? expressions)
    {
        if (!binding.HasMissingDefaults) return [];
        List<(int, RowWriteExpressions.BoundExpression)> defaults = [];
        for (int i = 0; i < binding.Supplied.Length; i++)
            if (!binding.Supplied[i] && binding.Target.Table.Columns[i].DefaultExpressionSql is string sql)
                defaults.Add((i, expressions!.Bind(sql)));
        return defaults.ToArray();
    }
    internal void Clear()
    {
        SqlValue.ClearRegisters(Row); rowExpressions?.Clear(); input?.Clear();
        if (_triggerPart is not null) _triggerPart.RowId = 0;
        foreach (var index in indexes) index.Clear();
        if (RecordBuffer is { Length: > 65536 }) RecordBuffer = null;
    }
    internal static InsertRegisters? TryCreate(Database database, InsertCommand command)
    {
        if (command.Binding is not { } bound || command.Rows is not { Count: 1 } rows || command.DefaultValues ||
            command.Returning.Length != 0 || command.Upsert is not null ||
            database.HasProgress) return null;
        TableDefinition table = bound.Target.Table;
        if (bound.Target.Virtual is not null || bound.Target.View is not null || table.RootPage == 1 || table.WithoutRowid || table.AutoIncrement ||
            table.PrimaryKey?.Conflict == ConflictAction.Replace) return null;
        foreach (var foreign in table.ForeignKeys)
            if (foreign.Deferred || SchemaNames.Equal(foreign.ParentTable, table.Name)) return null;
        TriggerInputRegisters? input = null;
        if (rows[0].Any(expression => expression is not (LiteralExpression or ParameterExpression)))
        { input = TriggerInputRegisters.TryCreate(database, rows[0]); if (input is null) return null; }
        RowWriteExpressions? rowExpressions = bound.HasExpressions ? RowWriteExpressions.TryCreate(table,encoding:database.ConnectionEncoding) : null;
        if (bound.HasExpressions && rowExpressions is null) return null;
        WriteIndexRegisters[]? indexes = WriteIndexRegisters.TryCreate(bound.Target);
        if (indexes is null) return null;
        if(command.Conflict==ConflictAction.Replace)
        {
            // sqlite3GenerateConstraintChecks(OE_Replace) leaves an existing
            // row for OP_Insert to overwrite when no delete side effects are
            // needed. Keep all dependent schemas on the general path, even
            // when their current trigger/FK settings happen to be disabled.
            if(!command.OverrideConflict || indexes.Length!=0 || table.ForeignKeys.Count!=0)return null;
            foreach(var schema in database.Schemas.Values)
            {
                foreach(var trigger in schema.Catalog.Triggers.Values)
                    if(SchemaNames.Equal(trigger.TableName,table.Name) && SchemaNames.Equal(trigger.TableSchema??schema.Name,bound.Target.Schema.Name))return null;
                foreach(var child in schema.Catalog.Tables.Values)
                    foreach(var foreign in child.ForeignKeys)if(SchemaNames.Equal(foreign.ParentTable,table.Name))return null;
            }
        }
        int triggerTimings = 0;
        foreach (var schema in database.Schemas.Values)
            foreach (var trigger in schema.Catalog.Triggers.Values)
                if ((database.TriggersEnabled || schema.Name=="temp") && trigger.Event == TriggerEvent.Insert && SchemaNames.Equal(trigger.TableName, table.Name) &&
                    SchemaNames.Equal(trigger.TableSchema ?? schema.Name, bound.Target.Schema.Name)) triggerTimings |= 1 << (int)trigger.Timing;
        return new(bound, rows[0], rowExpressions, indexes, triggerTimings, input, command.OverrideConflict ? command.Conflict : null);
    }
}
