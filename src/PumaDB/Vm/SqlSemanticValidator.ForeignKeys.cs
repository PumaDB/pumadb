using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Schema;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    private static void BindForeignKeyAuthorization(Database db, SqlCommand command, ResolvedTable table,
        TriggerEvent kind, IEnumerable<string>? assigned, bool multiWrite = true)
    {
        if (db.Authorizer is null || !db.ForeignKeys || db.SchemaNameValidation || table.View is not null || table.Virtual is not null) return;
        BindForeignKeyAuthorizationCore(db, command, table, kind, assigned, multiWrite);
    }

    // Keep the recursive bookkeeping off preparations without an authorizer.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BindForeignKeyAuthorizationCore(Database db, SqlCommand command, ResolvedTable table,
        TriggerEvent kind, IEnumerable<string>? assigned, bool multiWrite)
    {
        Database.ForeignAuthorization? policy = null;
        HashSet<(ForeignKeyDefinition, TriggerEvent)>? visiting = null;
        Visit(table, kind, assigned, multiWrite);
        if (command is InsertCommand insert)
        {
            if (Database.InsertMayReplace(table, insert)) Visit(table, TriggerEvent.Delete, null, true);
            for (var upsert = insert.Upsert; upsert is not null; upsert = upsert.Next)
                if (!upsert.Nothing) Visit(table, TriggerEvent.Update, upsert.Assignments.Keys, true);
        }
        if (policy is not null) db.RegisterForeignAuthorization(command, policy);

        void Visit(ResolvedTable target, TriggerEvent operation, IEnumerable<string>? columns, bool multiple)
        {
            var changes = columns is null ? null : new HashSet<string>(columns, SchemaNames.Comparer);
            bool Affected(TableDefinition definition, IEnumerable<string> names)
            {
                if (changes is null) return true;
                foreach (string name in names)
                {
                    int column = definition.FindColumn(name);
                    if (column < 0) continue;
                    if (changes.Contains(name) || definition.Columns[column].GeneratedSql is not null) return true;
                    if (column == definition.RowidAlias && changes.Any(n => Database.IsRowid(definition, n))) return true;
                }
                return false;
            }
            foreach (var key in target.Table.ForeignKeys)
            {
                if (!Affected(target.Table, key.Columns)) continue;
                var parent = db.ResolveTable(new(target.Schema.Name, key.ParentTable));
                foreach (string column in ParentColumns(parent.Table, key))
                    if (Authorize(db, "READ", parent.Table.Name, column, parent.Schema.Name) == AuthorizationResult.Ignore)
                        (policy ??= new()).IgnoredParents.Add(key);
            }
            foreach (var child in target.Schema.Catalog.Tables.Values)
            foreach (var key in child.ForeignKeys)
            {
                if (!SchemaNames.Equal(key.ParentTable, target.Table.Name) || !Affected(target.Table, ParentColumns(target.Table, key))) continue;
                if (operation == TriggerEvent.Insert && !multiple && !key.Deferred && !db.DeferForeignKeys) continue;
                foreach (string column in key.Columns) Authorize(db, "READ", child.Name, column, target.Schema.Name);
                if (operation == TriggerEvent.Insert) continue;
                var action = operation == TriggerEvent.Delete ? key.OnDelete : key.OnUpdate;
                if (action is ForeignKeyAction.NoAction or ForeignKeyAction.Restrict || !(visiting ??= []).Add((key, operation))) continue;
                try
                {
                    // Action programs read the old/new parent key and mutate
                    // the child even when their runtime scan finds no rows.
                    foreach (string column in ParentColumns(target.Table, key)) Authorize(db, "READ", target.Table.Name, column, target.Schema.Name);
                    bool deleting = operation == TriggerEvent.Delete && action == ForeignKeyAction.Cascade;
                    if (deleting) Authorize(db, "DELETE", child.Name, null, target.Schema.Name);
                    else foreach (string column in key.Columns)
                        if (Authorize(db, "UPDATE", child.Name, column, target.Schema.Name) == AuthorizationResult.Ignore)
                            (policy ??= new()).IgnoreActionColumn(key, column);
                    Visit(new(target.Schema, child), deleting ? TriggerEvent.Delete : TriggerEvent.Update,
                        deleting ? null : key.Columns, true);
                }
                finally { visiting.Remove((key, operation)); }
            }
        }

        static IEnumerable<string> ParentColumns(TableDefinition parent, ForeignKeyDefinition key) =>
            key.ParentColumns.Count != 0 ? key.ParentColumns : parent.PrimaryKey?.Columns.Select(c => c.ColumnName!) ?? [];
    }
}
