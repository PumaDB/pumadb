using PumaDB.Schema;

namespace PumaDB.Api;

public sealed partial class Database
{
    private void DetachTemporaryTriggers(DatabaseSchema detached)
    {
        // attach.c/detachTempTriggers retains the trigger registration and
        // moves its target schema to TEMP. It remains droppable until an
        // actual schema reload reparses its now-orphaned declaration.
        if (!Schemas.TryGetValue("temp", out var temporary)) return;
        foreach (var (name, trigger) in temporary.Catalog.Triggers.ToArray())
            if (trigger.TableSchema is { } target && SchemaNames.Equal(target, detached.Name))
                temporary.Catalog.Triggers[name] = trigger with { TableSchema = "temp", Detached = true };
    }

    internal void BindTemporaryTriggers(DatabaseSchema temporary, SchemaCatalog? previous)
    {
        // init.c preserves orphan TEMP schema rows, but does not register them
        // as executable triggers. Bind the target separately from stored SQL:
        // an implicit database qualifier must not rewrite sqlite_temp_schema.
        foreach (var (name, trigger) in temporary.Catalog.Triggers.ToArray())
        {
            // OP_ParseSchema adds a new TEMP table without detaching an
            // existing trigger from main. Preserve that resolved identity
            // while the original target and declaration still exist.
            DatabaseSchema? target = null;
            if (trigger.TableSchema is null && previous?.Triggers.TryGetValue(name, out var bound) == true &&
                !bound.Detached &&
                bound.TableSchema is { } boundSchema && SchemaNames.Equal(bound.TableName, trigger.TableName) &&
                previous.Entries.First(e => e.Type=="trigger" && SchemaNames.Equal(e.Name,name)).Sql ==
                temporary.Catalog.Entries.First(e => e.Type=="trigger" && SchemaNames.Equal(e.Name,name)).Sql &&
                Schemas.TryGetValue(boundSchema, out var existing) && existing.Catalog is not null &&
                (existing.Catalog.Tables.ContainsKey(trigger.TableName) || existing.Catalog.Views.ContainsKey(trigger.TableName)))
                target = existing;
            target ??= SchemaSearch().FirstOrDefault(schema => schema.Catalog is not null &&
                (trigger.TableSchema is null || SchemaNames.Equal(trigger.TableSchema, schema.Name)) &&
                (schema.Catalog.Tables.ContainsKey(trigger.TableName) || schema.Catalog.Views.ContainsKey(trigger.TableName)));
            if (target is null) temporary.Catalog.Triggers.Remove(name);
            else temporary.Catalog.Triggers[name] = trigger with { TableSchema = target.Name };
        }
    }
}
