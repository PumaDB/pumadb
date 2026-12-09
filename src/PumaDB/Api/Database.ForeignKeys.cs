using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

internal readonly record struct ForeignKeyRowChange(ResolvedTable Table, SqlRow Row, ForeignKeyDefinition? Key, ulong Image, bool IgnoreParent = false);

public sealed partial class Database
{
    internal bool ValidateInsertForeignKeySchema(ResolvedTable target, InsertCommand insert)
    {
        if (!ForeignKeys || target.View is not null || SchemaNameValidation) return false;
        // fkey.c skips incoming immediate keys only for a single-row insert
        // without a multi-write program. Deferred parents still need binding.
        bool multiWrite = insert.Select is not null || insert.Rows is { Count: > 1 } ||
            insert.Returning.Length != 0 || TriggerDepth != 0 ||
            BoundTriggers(target, TriggerEvent.Insert, TriggerTiming.Before).Length != 0 ||
            BoundTriggers(target, TriggerEvent.Insert, TriggerTiming.After).Length != 0;
        if (!multiWrite)
        {
            bool rowidSupplied = insert.Columns is null ? !insert.DefaultValues && target.Table.RowidAlias >= 0
                : insert.Columns.Any(name => IsRowid(target.Table, name));
            multiWrite = rowidSupplied && (insert.OverrideConflict ? insert.Conflict == ConflictAction.Replace
                : target.Table.PrimaryKey?.Conflict == ConflictAction.Replace);
            if (!multiWrite)
                foreach (var index in target.Schema.Catalog.Indexes.Values)
                    if (index.Unique && SchemaNames.Equal(index.TableName, target.Table.Name) &&
                        (insert.OverrideConflict ? insert.Conflict == ConflictAction.Replace : index.Conflict == ConflictAction.Replace))
                    { multiWrite = true; break; }
        }
        bool replace = multiWrite && InsertMayReplace(target, insert);
        ValidateForeignKeySchema(target, multiWrite, replace ? TriggerEvent.Delete : null);
        return multiWrite;
    }

    internal static bool InsertMayReplace(ResolvedTable target, InsertCommand insert)
    {
        if (insert.OverrideConflict) return insert.Conflict == ConflictAction.Replace;
        if (target.Table.PrimaryKey?.Conflict == ConflictAction.Replace) return true;
        foreach (var index in target.Schema.Catalog.Indexes.Values)
            if (index.Unique && SchemaNames.Equal(index.TableName, target.Table.Name) && index.Conflict == ConflictAction.Replace) return true;
        return false;
    }

    internal void ValidateUpdateForeignKeySchema(ResolvedTable target,
        Dictionary<string, SqlExpression> assignments, ConflictAction? conflict)
    {
        if (!ForeignKeys || target.View is not null || SchemaNameValidation) return;
        string[] assigned = assignments.Keys.ToArray();
        bool rowid = assigned.Any(name => IsRowid(target.Table, name));
        bool replace = rowid && (conflict ?? target.Table.PrimaryKey?.Conflict) == ConflictAction.Replace;
        if (!replace)
            foreach (var index in target.Schema.Catalog.Indexes.Values)
                if (index.Unique && SchemaNames.Equal(index.TableName, target.Table.Name) &&
                    (conflict ?? index.Conflict) == ConflictAction.Replace &&
                    (rowid || index.Terms.Any(term => term.ColumnName is { } name
                        ? ForeignKeyColumnModified(target.Table, name, assigned)
                        : ExpressionModified(ParsedExpression(term.ExpressionSql))) ||
                        index.WhereSql is { } where && ExpressionModified(ParsedExpression(where))))
                { replace = true; break; }
        // A possible REPLACE also compiles a DELETE of the conflicting row.
        // Otherwise fkey.c only binds keys touched by the SET list.
        if (replace) { ValidateForeignKeySchema(target, true, TriggerEvent.Delete); }
        bool needsOldKeys = false;
        foreach (var key in target.Table.ForeignKeys)
            if (ForeignChildKeyModified(target.Table, key, assigned))
            {
                needsOldKeys = true;
                _ = BindForeignParent(target.Schema, target.Table, key);
            }
        foreach (var child in target.Schema.Catalog.Tables.Values)
        foreach (var key in child.ForeignKeys)
            if (SchemaNames.Equal(key.ParentTable, target.Table.Name) && ForeignParentKeyModified(target.Table, key, assigned))
            {
                needsOldKeys = true;
                ValidateForeignKeyTarget(target.Schema, child, key, target.Table);
                ValidateForeignKeyAction(target.Schema, child, key, TriggerEvent.Update);
            }
        // update.c asks sqlite3FkOldmask for the old image whenever any FK
        // participates. That helper binds every incoming parent index, even
        // one whose named columns are not being assigned by this UPDATE.
        if (needsOldKeys)
            foreach (var child in target.Schema.Catalog.Tables.Values)
            foreach (var key in child.ForeignKeys)
                if (SchemaNames.Equal(key.ParentTable, target.Table.Name))
                    ValidateForeignKeyTarget(target.Schema, child, key, target.Table);

        bool ExpressionModified(SqlExpression expression)
        {
            if (expression is NameExpression name && ForeignKeyColumnModified(target.Table, name.Parts[^1], assigned)) return true;
            foreach (var child in QueryChildren(expression)) if (ExpressionModified(child)) return true;
            return false;
        }
    }

    private HashSet<(TableDefinition Table, ForeignKeyDefinition Key, TriggerEvent Event)>? _bindingForeignActions;
    private void ValidateForeignKeyAction(DatabaseSchema schema, TableDefinition child, ForeignKeyDefinition key, TriggerEvent kind)
    {
        ForeignKeyAction action = kind == TriggerEvent.Delete ? key.OnDelete : key.OnUpdate;
        if (action is ForeignKeyAction.NoAction or ForeignKeyAction.Restrict) return;
        var identity = (child, key, kind);
        if (!(_bindingForeignActions ??= []).Add(identity)) return;
        try
        {
            // fkey.c compiles action subprograms even when the parent table is
            // empty. Their malformed child references must fail before DML.
            var target = new ResolvedTable(schema, child);
            if (kind == TriggerEvent.Delete && action == ForeignKeyAction.Cascade)
                ValidateForeignKeySchema(target, true, TriggerEvent.Delete);
            else
            {
                var assignments = new Dictionary<string, SqlExpression>(SchemaNames.Comparer);
                foreach (string column in key.Columns) assignments.Add(column, new LiteralExpression(SqlValue.Null));
                ValidateUpdateForeignKeySchema(target, assignments, ConflictAction.Abort);
            }
        }
        finally { _bindingForeignActions.Remove(identity); }
    }

    private static bool ForeignKeyColumnModified(TableDefinition table, string name, IReadOnlyList<string> assigned)
    {
        int ordinal = table.FindColumn(name);
        if (ordinal < 0) return false;
        if (table.Columns[ordinal].GeneratedSql is not null) return true;
        foreach (string column in assigned)
            if (SchemaNames.Equal(name, column) || ordinal == table.RowidAlias && IsRowid(table, column)) return true;
        return false;
    }

    private static bool ForeignChildKeyModified(TableDefinition table, ForeignKeyDefinition key, IReadOnlyList<string> assigned)
    {
        foreach (string name in key.Columns) if (ForeignKeyColumnModified(table, name, assigned)) return true;
        return false;
    }

    private static bool ForeignParentKeyModified(TableDefinition table, ForeignKeyDefinition key, IReadOnlyList<string> assigned)
    {
        if (key.ParentColumns.Count != 0)
        {
            foreach (string name in key.ParentColumns) if (ForeignKeyColumnModified(table, name, assigned)) return true;
        }
        else if (table.PrimaryKey is { } primary)
            foreach (var term in primary.Columns)
                if (term.ColumnName is { } name && ForeignKeyColumnModified(table, name, assigned)) return true;
        return false;
    }

    internal sealed record ForeignParentBinding(SchemaCatalog Catalog, TableDefinition Child, ResolvedTable Parent,
        int[] ChildColumns, bool Rowid, ForeignKeyDefinition Key)
    {
        internal uint Root;
        internal KeyField[]? Fields;
        internal (int Child, Affinity Affinity)[]? Inputs;
    }
    private readonly ConditionalWeakTable<ForeignKeyDefinition, ForeignParentBinding> _foreignParents = new();
    private ForeignParentBinding BindForeignParent(DatabaseSchema schema, TableDefinition child, ForeignKeyDefinition key, bool missingIsViolation = false)
    {
        if (_foreignParents.TryGetValue(key, out var bound) && ReferenceEquals(bound.Catalog, schema.Catalog) && ReferenceEquals(bound.Child, child)) return bound;
        // A schema change invalidates the cached binding. Only runtime
        // validation treats an absent, previously valid parent as empty.
        if (missingIsViolation && !schema.Catalog.Tables.ContainsKey(key.ParentTable)) ForeignKeyFailure();
        ResolvedTable parent = ResolveTable(new(schema.Name, key.ParentTable));
        ValidateForeignKeyTarget(schema, child, key, parent.Table);
        bool rowid = key.Columns.Count == 1 && parent.Table.RowidAlias >= 0 &&
            (key.ParentColumns.Count == 0 || SchemaNames.Equal(key.ParentColumns[0], parent.Table.Columns[parent.Table.RowidAlias].Name));
        bound = new(schema.Catalog, child, parent, key.Columns.Select(child.RequireColumn).ToArray(), rowid, key);
        if (!rowid)
        {
            IReadOnlyList<IndexTerm>? terms = null;
            if (parent.Table.WithoutRowid && MatchesParentKey(parent.Table.PrimaryKey!.Columns, parent.Table, key, primaryKey: true))
            { terms = parent.Table.PrimaryKey.Columns; bound.Root = parent.Table.RootPage; bound.Fields = TableFields(parent.Table); }
            else foreach (var index in schema.Catalog.Indexes.Values)
                if (index.Unique && index.WhereSql is null && SchemaNames.Equal(index.TableName, parent.Table.Name) && MatchesParentKey(index.Terms, parent.Table, key, index.PrimaryKey))
                { terms = index.Terms; bound.Root = index.RootPage; bound.Fields = IndexFields(index, parent.Table); break; }
            if (terms is not null)
            {
                bound.Inputs = new (int, Affinity)[terms.Count];
                for (int i = 0; i < terms.Count; i++)
                {
                    string name = terms[i].ColumnName!;
                    int childColumn = child.RequireColumn(key.Columns[ChildKeyOrdinal(key, name, i)]);
                    bound.Inputs[i] = (childColumn, parent.Table.Columns[parent.Table.RequireColumn(name)].Affinity);
                }
            }
        }
        _foreignParents.Remove(key); _foreignParents.Add(key, bound); return bound;
    }
    private void ValidateSingleInsertForeignKeys(InsertRegisters registers, SqlValue[] row)
    {
        if (!ForeignKeys || DeferForeignKeys) return;
        ResolvedTable target = registers.Binding.Target;
        if (target.Table.ForeignKeys.Count == 0) return;
        // fkey.c fkLookupParent raises an immediate error before the insertion
        // for a single-row, non-trigger program with no statement transaction.
        // Deferred and self-referential keys retain the generic completion path.
        ForeignParentBinding[]? parents = registers.ForeignParents;
        if (parents is null || !ReferenceEquals(parents[0].Catalog, target.Schema.Catalog))
        {
            parents = new ForeignParentBinding[target.Table.ForeignKeys.Count];
            for (int i = 0; i < parents.Length; i++)
                parents[i] = BindForeignParent(target.Schema, target.Table, target.Table.ForeignKeys[i]);
            registers.ForeignParents = parents;
        }
        foreach (var parent in parents) if (!BoundParentExists(parent, parent.Key, row, IsForeignParentIgnored(parent.Key))) ForeignKeyFailure();
    }
    private bool BoundParentExists(ForeignParentBinding bound, ForeignKeyDefinition key, SqlValue[] row, bool ignore = false)
    {
        foreach (int column in bound.ChildColumns) if (row[column].Type == StorageClass.Null) return true;
        if (ignore) return false;
        if (!bound.Rowid)
        {
            if (bound.Inputs is not { } inputs) return ForeignKeyParentExists(bound.Child, row, key, bound.Parent);
            var prefix = new SqlValue[inputs.Length];
            for (int i = 0; i < prefix.Length; i++) prefix[i] = row[inputs[i].Child].ApplyAffinity(inputs[i].Affinity);
            var tree = bound.Parent.Schema.Tree;
            var encoding = tree.Encoding;
            var cursor = tree.CreateIndexReadCursor(bound.Root, bound.Fields!);
            // OP_Found needs existence, not an owned copy of the parent record.
            return cursor.Seek(prefix) && BtreeRecordComparer.CompareValidatedValues(cursor.CurrentRecord(), prefix, bound.Fields, encoding, prefixOnly: true) == 0;
        }
        SqlValue value = row[bound.ChildColumns[0]].ApplyAffinity(Affinity.Integer);
        return value.Type == StorageClass.Integer && bound.Parent.Schema.Tree.ContainsTableRow(bound.Parent.Table.RootPage, value.Integer);
    }

    private void ValidateSingleGenericInsertForeignKeys(ResolvedTable target, SqlValue[] row)
    {
        // fkey.c/fkLookupParent recognizes the new row as its own parent before
        // insertion. An immediate single-row failure must not change rowid.
        foreach (var key in target.Table.ForeignKeys)
        {
            if (key.Deferred || RowConstraints.ForeignKeyIsNull(target.Table, row, key)) continue;
            var parent = BindForeignParent(target.Schema, target.Table, key);
            bool ignored = IsForeignParentIgnored(key);
            if (!ignored && ReferenceEquals(parent.Parent.Table, target.Table) &&
                RowConstraints.ForeignKeyMatches(target.Table, row, key, target.Table, row)) continue;
            if (!BoundParentExists(parent, key, row, ignored)) ForeignKeyFailure();
        }
    }
    private void RecordUpdatedForeignKeys(ResolvedTable target, SqlRow row, IReadOnlyList<string> assigned)
    {
        if (!ForeignKeys) return;
        foreach (ForeignKeyDefinition key in target.Table.ForeignKeys)
        {
            if (ForeignChildKeyModified(target.Table, key, assigned)) ActiveWriteScope?.RecordForeignKeyRow(target, row, key);
        }
    }

    // fkey.c fkLookupParent/fkScanChildren check the affected keys. Keep those
    // checks at statement completion here, so forward self-references and AFTER
    // triggers observe the final image. RETURNING statements can overlap, so
    // reload an affected row whenever its pager image has changed since capture.
    internal void ValidateChangedForeignKeys(List<ForeignKeyRowChange>? changes, bool includeDeferred)
    {
        if (!ForeignKeys) return;
        bool authorizedDeferred = includeDeferred && _foreignAuthorizationState is not null;
        if (authorizedDeferred && HasAuthorizedDeferredForeignKeyViolation()) ForeignKeyFailure();
        if (changes is null) return;
        foreach (ForeignKeyRowChange change in changes)
        {
            SqlRow? row = change.Image == change.Table.Schema.Pager.ImageVersion ? change.Row : ReloadRow(change.Table, change.Row, null);
            if (row is null) continue;
            if (change.Key is { } specific) Validate(specific);
            else foreach (ForeignKeyDefinition key in change.Table.Table.ForeignKeys) Validate(key);

            void Validate(ForeignKeyDefinition key)
            {
                if ((key.Deferred || DeferForeignKeys) && (!includeDeferred || authorizedDeferred)) return;
                if (!_foreignParents.TryGetValue(key, out var bound) ||
                    !ReferenceEquals(bound.Catalog, change.Table.Schema.Catalog) || !ReferenceEquals(bound.Child, change.Table.Table))
                {
                    // Rebinding after DROP must first accept NULL child keys.
                    // Valid cached bindings keep their ordinal-based NULL test.
                    if (RowConstraints.ForeignKeyIsNull(change.Table.Table, row.Values, key)) return;
                    bound = BindForeignParent(change.Table.Schema, change.Table.Table, key, missingIsViolation: true);
                }
                if (!BoundParentExists(bound, key, row.Values, change.IgnoreParent)) ForeignKeyFailure();
            }
        }
    }

    private bool ForeignKeyParentExists(TableDefinition child, SqlValue[] row, ForeignKeyDefinition key, ResolvedTable parent)
    {
        TableDefinition table = parent.Table;
        if (key.Columns.Count == 1 && table.RowidAlias >= 0 &&
            (key.ParentColumns.Count == 0 || SchemaNames.Equal(key.ParentColumns[0], table.Columns[table.RowidAlias].Name)))
        {
            // Native OP_MustBeInt excludes rounded REAL endpoints; comparison
            // equality against a saturated integer is not sufficient.
            SqlValue value = row[child.RequireColumn(key.Columns[0])].ApplyAffinity(Affinity.Integer);
            return value.Type == StorageClass.Integer && parent.Schema.Tree.ContainsTableRow(table.RootPage, value.Integer);
        }
        if (table.WithoutRowid && MatchesParentKey(table.PrimaryKey!.Columns, table, key, primaryKey: true))
        {
            SqlValue[] prefix = ParentPrefix(table.PrimaryKey.Columns, child, row, table, key);
            return parent.Schema.Tree.SeekIndex(table.RootPage, prefix, TableFields(table)) is not null;
        }
        foreach (IndexDefinition index in parent.Schema.Catalog.Indexes.Values)
        {
            if (!index.Unique || index.WhereSql is not null || !SchemaNames.Equal(index.TableName, table.Name) ||
                !MatchesParentKey(index.Terms, table, key, index.PrimaryKey)) continue;
            SqlValue[] prefix = ParentPrefix(index.Terms, child, row, table, key);
            return parent.Schema.Tree.SeekIndex(index.RootPage, prefix, IndexFields(index, table)) is not null;
        }
        // Retain general semantics for any schema form the catalog accepts but
        // cannot represent as a named-column index prefix.
        foreach (SqlRow candidate in ReadRows(parent))
            if (RowConstraints.ForeignKeyMatches(child, row, key, table, candidate.Values)) return true;
        return false;
    }

    private static bool MatchesParentKey(IReadOnlyList<IndexTerm> terms, TableDefinition parent, ForeignKeyDefinition key, bool primaryKey)
    {
        if (terms.Count != key.Columns.Count) return false;
        if (key.ParentColumns.Count == 0) return primaryKey;
        for (int i = 0; i < terms.Count; i++)
        {
            IndexTerm term = terms[i];
            if (term.ColumnName is not string name || ChildKeyOrdinal(key, name, i) < 0) return false;
            if (!SchemaNames.Equal(term.Collation, parent.Columns[parent.RequireColumn(name)].Collation)) return false;
        }
        return true;
    }

    private static int ChildKeyOrdinal(ForeignKeyDefinition key, string parentColumn, int indexOrdinal)
    {
        // sqlite3FkLocateIndex maps an implicit primary key by position, even when a column occurs twice.
        if (key.ParentColumns.Count == 0) return indexOrdinal;
        for (int i = 0; i < key.ParentColumns.Count; i++)
            if (SchemaNames.Equal(key.ParentColumns[i], parentColumn)) return i;
        return -1;
    }

    private static SqlValue[] ParentPrefix(IReadOnlyList<IndexTerm> terms, TableDefinition child, SqlValue[] row,
        TableDefinition parent, ForeignKeyDefinition key)
    {
        var result = new SqlValue[terms.Count];
        for (int i = 0; i < result.Length; i++)
        {
            string name = terms[i].ColumnName!;
            int childOrdinal = child.RequireColumn(key.Columns[ChildKeyOrdinal(key, name, i)]);
            result[i] = row[childOrdinal].ApplyAffinity(parent.Columns[parent.RequireColumn(name)].Affinity);
        }
        return result;
    }
}
