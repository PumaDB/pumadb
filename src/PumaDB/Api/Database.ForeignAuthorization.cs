using System.Runtime.CompilerServices;
using PumaDB.Schema;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed class ForeignAuthorization
    {
        internal readonly HashSet<ForeignKeyDefinition> IgnoredParents = [];
        private Dictionary<ForeignKeyDefinition, HashSet<string>>? _ignoredActionColumns;
        internal void IgnoreActionColumn(ForeignKeyDefinition key, string column)
        {
            _ignoredActionColumns ??= [];
            if (!_ignoredActionColumns.TryGetValue(key, out var columns))
                _ignoredActionColumns.Add(key, columns = new(SchemaNames.Comparer));
            columns.Add(column);
        }
        internal bool IgnoresActionColumn(ForeignKeyDefinition key, string column) =>
            _ignoredActionColumns?.TryGetValue(key, out var columns) == true && columns.Contains(column);
    }

    private ConditionalWeakTable<SqlCommand, ForeignAuthorization>? _foreignAuthorizations;
    private ForeignAuthorization? _activeForeignAuthorization;
    internal void RegisterForeignAuthorization(SqlCommand command, ForeignAuthorization policy) =>
        (_foreignAuthorizations ??= new()).Add(command, policy);
    internal bool HasIgnoredForeignParents => _activeForeignAuthorization is { IgnoredParents.Count: > 0 };
    internal bool IsForeignParentIgnored(ForeignKeyDefinition key) => _activeForeignAuthorization?.IgnoredParents.Contains(key) == true;

    // SQLite's deferred counter may differ from the physical FK violations
    // after an authorizer masks a parent lookup. Keep only that difference;
    // ordinary connections retain their existing validation and allocation path.
    private sealed class ForeignAuthorizationState
    {
        internal (long Declared, long Immediate) Delta;
        internal readonly Dictionary<StatementScope, (long Declared, long Immediate)> Statements = [];
        internal readonly List<(long Declared, long Immediate)> Savepoints = [];
        internal void Adjust(bool declared, long amount)
        {
            if (declared) Delta.Declared += amount;
            else Delta.Immediate += amount;
        }
    }
    private ForeignAuthorizationState? _foreignAuthorizationState;
    private ForeignAuthorizationState ForeignAuthorizationMutation()
    {
        if (_foreignAuthorizationState is null)
        {
            _foreignAuthorizationState = new();
            for (int i = 0; i < Savepoints.Count; i++) _foreignAuthorizationState.Savepoints.Add(default);
        }
        if (ActiveWriteScope is { } scope)
            _foreignAuthorizationState.Statements.TryAdd(scope, _foreignAuthorizationState.Delta);
        return _foreignAuthorizationState;
    }

    internal void RecordIgnoredForeignInsert(ResolvedTable table, SqlRow row, ForeignKeyDefinition key)
    {
        if (!ForeignKeys || !(key.Deferred || DeferForeignKeys) || RowConstraints.ForeignKeyIsNull(table.Table, row.Values, key)) return;
        var parent = BindForeignParent(table.Schema, table.Table, key);
        if (BoundParentExists(parent, key, row.Values)) ForeignAuthorizationMutation().Adjust(key.Deferred, 1);
    }

    private void RecordIgnoredForeignDelete(ResolvedTable table, SqlRow row, IReadOnlyList<string>? assigned = null)
    {
        if (!ForeignKeys) return;
        foreach (var key in table.Table.ForeignKeys)
        {
            if (!(key.Deferred || DeferForeignKeys) ||
                assigned is not null && !ForeignChildKeyModified(table.Table, key, assigned) ||
                RowConstraints.ForeignKeyIsNull(table.Table, row.Values, key)) continue;
            bool ignored = IsForeignParentIgnored(key);
            bool exists = BoundParentExists(BindForeignParent(table.Schema, table.Table, key), key, row.Values);
            if (!ignored && exists) continue;
            var state = ForeignAuthorizationMutation();
            bool counted = CountPhysicalDeferredForeignKeys(key.Deferred) + (key.Deferred ? state.Delta.Declared : state.Delta.Immediate) != 0 ||
                key.Deferred && DeferForeignKeys && CountPhysicalDeferredForeignKeys(false) + state.Delta.Immediate != 0;
            // OP_FkIfZero suppresses a decrement when the counter is zero.
            state.Adjust(key.Deferred, (counted ? -1 : 0) - (exists ? 0 : -1));
        }
    }

    private void RecordAuthorizedForeignParentInsert(ResolvedTable target, SqlRow current, SqlRow? old = null)
    {
        if (!ForeignKeys) return;
        foreach (var child in target.Schema.Catalog.Tables.Values)
        foreach (var key in child.ForeignKeys)
        {
            if (!(key.Deferred || DeferForeignKeys) || !SchemaNames.Equal(key.ParentTable, target.Table.Name)) continue;
            // fkScanChildren tests the counter once before its entire child
            // loop. Old violations ignored by defer_foreign_keys=OFF must not
            // make a repair subtract from a counter that is already zero.
            var state = ForeignAuthorizationMutation();
            long counter = CountPhysicalDeferredForeignKeys(key.Deferred) +
                (key.Deferred ? state.Delta.Declared : state.Delta.Immediate);
            long repairs = 0;
            foreach (var row in ReadRows(new(target.Schema, child)))
            {
                if (RowConstraints.ForeignKeyIsNull(child, row.Values, key)) continue;
                bool wasParent = old is not null && ForeignChildMatches(child, row.Values, key, target.Table, old.Values);
                bool isParent = ForeignChildMatches(child, row.Values, key, target.Table, current.Values);
                if (wasParent && !isParent) counter++;
                if (isParent && !wasParent && !BoundParentExists(BindForeignParent(target.Schema, child, key), key, row.Values)) repairs++;
            }
            bool otherDebt = key.Deferred && DeferForeignKeys && CountPhysicalDeferredForeignKeys(false) + state.Delta.Immediate != 0;
            if (counter == 0 && !otherDebt && repairs != 0) state.Adjust(key.Deferred, repairs);
        }
    }

    private long CountPhysicalDeferredForeignKeys(bool declared)
    {
        long count = 0;
        foreach (var schema in Schemas.Values)
        foreach (var table in schema.Catalog.Tables.Values)
        foreach (var key in table.ForeignKeys)
        {
            if (key.Deferred != declared) continue;
            foreach (var row in ReadRows(new(schema, table)))
            {
                if (RowConstraints.ForeignKeyIsNull(table, row.Values, key)) continue;
                if (!schema.Catalog.Tables.ContainsKey(key.ParentTable) ||
                    !BoundParentExists(BindForeignParent(schema, table, key), key, row.Values)) count++;
            }
        }
        return count;
    }

    private bool HasAuthorizedDeferredForeignKeyViolation() =>
        CountPhysicalDeferredForeignKeys(true) + _foreignAuthorizationState!.Delta.Declared > 0 ||
        DeferForeignKeys && CountPhysicalDeferredForeignKeys(false) + _foreignAuthorizationState.Delta.Immediate > 0;

    internal void CompleteForeignAuthorization(StatementScope scope)
        => _foreignAuthorizationState?.Statements.Remove(scope);
    internal void AbortForeignAuthorization(StatementScope scope)
    {
        if (_foreignAuthorizationState is { } state && state.Statements.Remove(scope, out var delta)) state.Delta = delta;
    }
    private void SaveForeignAuthorization() => _foreignAuthorizationState?.Savepoints.Add(_foreignAuthorizationState.Delta);
    private void RollbackForeignAuthorization(int position)
    {
        if (_foreignAuthorizationState is not { } state) return;
        state.Delta = state.Savepoints[position];
        state.Savepoints.RemoveRange(position + 1, state.Savepoints.Count - position - 1);
        state.Statements.Clear();
    }
    private void ReleaseForeignAuthorization(int position)
    {
        if (_foreignAuthorizationState is { } state) state.Savepoints.RemoveRange(position, state.Savepoints.Count - position);
    }

    private void ClearDeferredForeignAuthorization()
    {
        // pragma.c clears both counters, even for a declared deferred key.
        if (!ForeignKeys) return;
        long declared = CountPhysicalDeferredForeignKeys(true), immediate = CountPhysicalDeferredForeignKeys(false);
        if (_foreignAuthorizationState is not null || declared != 0 || immediate != 0)
            ForeignAuthorizationMutation().Delta = (-declared, -immediate);
    }

    private void EndForeignAuthorizationTransaction()
    {
        if (_foreignAuthorizationState is not { } state) return;
        // A successful OFF/COMMIT may deliberately leave physical violations.
        // The next transaction starts with zero counters, not that old debt.
        long declared = CountPhysicalDeferredForeignKeys(true), immediate = CountPhysicalDeferredForeignKeys(false);
        if (declared == 0 && immediate == 0) _foreignAuthorizationState = null;
        else
        {
            state.Delta = (-declared, -immediate);
            state.Statements.Clear();
            state.Savepoints.Clear();
        }
    }
}
