using PumaDB.Api;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Vm;

// update.c ONEPASS_SINGLE: keep the old row, all simultaneous RHS results,
// and index keys in statement registers. Finish SQL errors before any write.
internal sealed class UpdateRegisters(UpdateBinding binding, ProjectionProgram assignments,
    WriteIndexRegisters[] previousIndexes, WriteIndexRegisters[] indexes, ConflictAction? conflict, RowWriteExpressions? expressions)
{
    internal UpdateBinding Binding => binding;
    internal bool HasGenerated { get; } = binding.Target.Table.Columns.Any(static c => c.GeneratedSql is not null);
    internal (int Column, Affinity Affinity)[] Affinities { get; } = RowConstraints.BindAffinities(binding.Target.Table);
    internal RowWriteExpressions? Expressions => expressions;
    internal RowValidationProgram? Validation { get; } = RowValidationProgram.Create(binding.Target.Table, expressions, conflict, binding.Checks);
    internal ProjectionProgram Assignments => assignments;
    internal SqlValue[] Row { get; } = new SqlValue[binding.Target.Table.Columns.Count];
    internal WriteIndexRegisters[] PreviousIndexes => previousIndexes;
    internal WriteIndexRegisters[] Indexes => indexes;
    internal byte[]? RecordBuffer;
    private byte[]? _previousRecord;
    private int _previousRecordLength;
    internal ReadOnlySpan<byte> PreviousRecord => _previousRecord.AsSpan(0, _previousRecordLength);
    internal void RememberRecord(ReadOnlySpan<byte> record)
    {
        if (_previousRecord is null || _previousRecord.Length < record.Length)
            _previousRecord = new byte[Math.Max(64, record.Length)];
        record.CopyTo(_previousRecord); _previousRecordLength = record.Length;
    }
    internal void Clear()
    {
        assignments.Clear(); expressions?.Clear(); SqlValue.ClearRegisters(Row);
        foreach (var index in previousIndexes) index.Clear();
        foreach (var index in indexes) index.Clear();
        if (RecordBuffer is { Length: > 65536 }) RecordBuffer = null;
        _previousRecordLength = 0;
        if (_previousRecord is { Length: > 65536 }) _previousRecord = null;
    }
    internal static UpdateRegisters? TryCreate(Database database, UpdateCommand command)
    {
        if (command.Binding is not { RowidKey: not null, Tuples: false } binding ||
            command.Returning.Length != 0 || command.Conflict == ConflictAction.Replace || database.HasProgress) return null;
        TableDefinition table = binding.Target.Table;
        if (table.RootPage == 1 || table.WithoutRowid || table.AutoIncrement || binding.Target.Virtual is not null || binding.Target.View is not null ||
            table.ForeignKeys.Count != 0 || table.PrimaryKey?.Conflict == ConflictAction.Replace) return null;
        bool generated = table.Columns.Any(static c => c.GeneratedSql is not null);
        bool hasExpressions = table.Checks.Count != 0 || generated || table.Columns.Any(static c => c.DefaultExpressionSql is not null);
        if(database.HasApplicationCollations && hasExpressions)return null;
        foreach (var child in binding.Target.Schema.Catalog.Tables.Values)
            foreach (var key in child.ForeignKeys) if (SchemaNames.Equal(key.ParentTable, table.Name)) return null;
        foreach (var schema in database.Schemas.Values)
            foreach (var trigger in schema.Catalog.Triggers.Values)
                if (trigger.Event == TriggerEvent.Update && SchemaNames.Equal(trigger.TableName, table.Name) &&
                    SchemaNames.Equal(trigger.TableSchema ?? schema.Name, binding.Target.Schema.Name)) return null;
        ProjectionProgram? assignments = ProjectionProgram.TryCreate(binding.Expressions, table,encoding:database.ConnectionEncoding);
        if (assignments is null) return null;
        WriteIndexRegisters[]? indexes = WriteIndexRegisters.TryCreate(binding.Target, generated ? null : binding.Columns, allowExpressions: !database.HasApplicationCollations);
        if (indexes is null) return null;
        RowWriteExpressions? expressions = hasExpressions ? RowWriteExpressions.TryCreate(table,binding.Checks,cacheChecks:true,encoding:database.ConnectionEncoding) : null;
        if (hasExpressions && expressions is null) return null;
        var previous=new WriteIndexRegisters[indexes.Length];
        for(int i=0;i<previous.Length;i++)previous[i]=indexes[i].PreviousFrame();
        return new(binding, assignments, previous, indexes,
            command.OverrideConflict ? command.Conflict : null, expressions);
    }
}
