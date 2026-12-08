using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private IReadOnlyList<SqlValue[]> UpdateRegistered(UpdateCommand command, UpdateRegisters registers, SqlValue[] bindings)
    {
        UpdateBinding binding = registers.Binding; ResolvedTable target = binding.Target; TableDefinition table = target.Table;
        if(target.Schema.Pager.ReadOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        SqlValue key = ExpressionRuntime.Evaluate(this, binding.RowidKey!, null, bindings).ApplyAffinity(Affinity.Integer);
        MarkSchemaRead(target.Schema);
        if (key.Type != StorageClass.Integer) return [];
        var tree = target.Schema.Tree; long oldRowid = key.Integer;
        // Header access can recycle the table page in a one-page cache. Get
        // metadata before borrowing bytes, then consume them without pager I/O.
        TextEncoding encoding = tree.Encoding;
        if (!tree.TryBorrowTableRecord(table.RootPage, oldRowid, out ReadOnlySpan<byte> stored)) return [];
        registers.RememberRecord(stored);
        Span<SqlValue> original = registers.Assignments.Columns;
        if (registers.HasGenerated) DecodeRow(table, stored, oldRowid, encoding).CopyTo(original);
        else
        {
            int decoded = RecordCodec.DecodeInto(stored, original, encoding);
            if (decoded < original.Length) DecodeRow(table, stored, oldRowid, encoding).CopyTo(original);
        }
        ReadOnlySpan<ColumnDefinition> columns = table.ColumnSpan;
        for (int i = 0; i < original.Length; i++)
            if (columns[i].Affinity == Affinity.Real && original[i].Type == StorageClass.Integer)
                original[i] = SqlValue.FromReal(original[i].Integer);
        if (table.RowidAlias >= 0) original[table.RowidAlias] = SqlValue.FromInteger(oldRowid);
        registers.Assignments.Start(bindings); registers.Assignments.SetRowid(oldRowid);
        ReadOnlySpan<SqlValue> assigned = registers.Assignments.EvaluateValues();
        SqlValue[] row = registers.Row;
        original.CopyTo(row); long rowid = oldRowid;
        for (int i = 0; i < binding.Columns.Length; i++)
        {
            int column = binding.Columns[i];
            if (column < 0)
            { rowid = Rowid(assigned[i]); if (table.RowidAlias >= 0) row[table.RowidAlias] = SqlValue.FromInteger(rowid); }
            else row[column] = assigned[i];
        }
        RowConstraints.ApplyAffinities(registers.Affinities, row);
        if (table.RowidAlias >= 0) rowid = Rowid(row[table.RowidAlias]);
        if (registers.Expressions is { } expressions) { expressions.Start(bindings); expressions.Rowid = rowid; expressions.ComputeGenerated(row); }
        try { registers.Validation?.Validate(row, IgnoreCheckConstraints); }
        catch (EngineException error) when (RowConstraints.GetConflictAction(error) == ConflictAction.Ignore) { return []; }
        if (rowid != oldRowid && tree.ContainsTableRow(table.RootPage, rowid))
        {
            ConflictAction action = command.OverrideConflict ? command.Conflict : table.PrimaryKey?.Conflict ?? ConflictAction.Abort;
            if (action == ConflictAction.Ignore) return [];
            ThrowUnique(table, null, action);
        }
        int limit = Limits[LimitCategory.Length];
        foreach (var index in registers.Indexes)
        {
            index.Load(row, rowid, encoding, limit);
            if (!index.Included || !index.Index.Unique || index.HasNull()) continue;
            byte[]? conflict = tree.SeekIndex(index.Index.RootPage, index.Values.AsSpan(0, index.Index.Terms.Count), index.Fields);
            if (conflict is null || RecordCodec.Decode(conflict, encoding)[^1].Integer == oldRowid) continue;
            ConflictAction action = command.OverrideConflict ? command.Conflict : index.Index.Conflict;
            if (action == ConflictAction.Ignore) return [];
            ThrowUnique(table, index.Index, action);
        }
        ReadOnlySpan<byte> record = RecordCodec.EncodeStoredBuffer(row, table.StorageOrder, table.RowidAlias, encoding, limit, ref registers.RecordBuffer, table.StoredRealAffinities);
        bool sameRecord = rowid == oldRowid && registers.PreviousRecord.SequenceEqual(record);
        for (int i = 0; i < registers.PreviousIndexes.Length; i++)
        {
            var previous = registers.PreviousIndexes[i]; var current = registers.Indexes[i];
            previous.LoadValues(original, oldRowid);
            previous.Changed = current.Changed = !previous.SameValues(current);
        }
        EnlistWrite(target.Schema);
        for (int i = 0; i < registers.PreviousIndexes.Length; i++)
        {
            var previous = registers.PreviousIndexes[i]; var current = registers.Indexes[i];
            if (!previous.Changed) continue;
            if (previous.Included && current.Included && tree.TryReplaceEncodedIndex(previous.Index.RootPage, previous.Values, current.Record, current.Values, current.Fields))
                previous.Changed = current.Changed = false;
            else if (previous.Included && !tree.DeleteIndex(previous.Index.RootPage, previous.Values, previous.Fields))
                DeleteStaleIndexKey(target,previous.Index,previous.Values,previous.Fields);
        }
        bool replacedTable = false;
        if (oldRowid != rowid)
        {
            replacedTable = tree.TryReplaceTableRow(table.RootPage, oldRowid, rowid, record);
            if (!replacedTable) tree.DeleteTable(table.RootPage, oldRowid);
            MarkRowChanged(target.Schema, table.Name, oldRowid);
        }
        foreach (var index in registers.Indexes)
            if (index.Changed && index.Included) tree.InsertEncodedIndex(index.Index.RootPage, index.Record, index.Values, index.Fields);
        // btreeOverwriteContent also avoids rewriting identical bytes. Keep the
        // write transaction, blob invalidation and SQL change counters intact.
        if (!sameRecord && !replacedTable) tree.UpsertTable(table.RootPage, rowid, record);
        MarkRowChanged(target.Schema, table.Name, rowid);
        _pendingChanges++;NotifyUpdate(UpdateOperation.Update,target,rowid);
        return [];
    }
}
