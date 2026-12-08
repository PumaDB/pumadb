using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed record ForeignChildBinding(TableDefinition Child, ForeignKeyDefinition Key, IndexDefinition? Index,
        int[]? ParentColumns, bool Primary);
    internal sealed record ForeignChildBindings(SchemaCatalog Catalog, ForeignChildBinding[] Children);

    private static bool ForeignChildMatches(TableDefinition child, SqlValue[] row, ForeignKeyDefinition key, TableDefinition parent, SqlValue[] old)
    {
        // fkScanChildren/fkActionTrigger compare two column expressions. This
        // differs from fkLookupParent's explicit parent-affinity coercion (in
        // particular TEXT parent versus an integer stored in a BLOB child).
        for (int i = 0; i < key.Columns.Count; i++)
        {
            int c = child.RequireColumn(key.Columns[i]);
            int p = parent.RequireColumn(key.ParentColumns.Count == 0 ? parent.PrimaryKey!.Columns[i].ColumnName! : key.ParentColumns[i]);
            SqlValue left = old[p], right = row[c];
            ExpressionRuntime.ApplyComparisonAffinity(ref left, ref right, parent.Columns[p].Affinity, child.Columns[c].Affinity);
            if (SqlValue.Compare(left, right, parent.Columns[p].ResolvedCollation) != 0) return false;
        }
        return true;
    }

    // fkey.c sqlite3FkReferences keeps parent adjacency; fkScanChildren uses a
    // compatible child index. Cache only schema facts, never values or cursors.
    private ForeignChildBinding[] BindForeignChildren(ResolvedTable parent, bool ignoreMismatch = false)
    {
        if (!ignoreMismatch && parent.ForeignChildren is { } cached && ReferenceEquals(cached.Catalog, parent.Schema.Catalog)) return cached.Children;
        List<ForeignChildBinding> children = [];
        foreach (var child in parent.Schema.Catalog.Tables.Values)
        foreach (var key in child.ForeignKeys)
        {
            if (!SchemaNames.Equal(key.ParentTable, parent.Table.Name)) continue;
            // sqlite3FkDropTable ignores malformed constraints only in its
            // implicit DELETE. Ordinary DML retains schema validation.
            if (ignoreMismatch && !ForeignKeyTargetIsValid(parent.Schema, key, parent.Table)) continue;
            IndexDefinition? selected = null; int[]? columns = null; bool primary = false;
            // Callback comparisons and differing affinities retain the general
            // scan. An indexed child lookup must use the parent's semantics.
            if (!HasApplicationCollations)
            {
                if (child.WithoutRowid && Qualifies(child.PrimaryKey!.Columns, out columns)) primary = true;
                else foreach (var index in parent.Schema.Catalog.Indexes.Values)
                    if (index.WhereSql is null && SchemaNames.Equal(index.TableName, child.Name) && Qualifies(index.Terms, out columns))
                    { selected = index; break; }
            }
            children.Add(new(child, key, selected, columns, primary));

            bool Qualifies(IReadOnlyList<IndexTerm> terms, out int[]? parents)
            {
                parents = null;
                if (terms.Count < key.Columns.Count || key.Columns.Count > 64) return false;
                var ordinals = new int[key.Columns.Count]; ulong used = 0;
                for (int i = 0; i < ordinals.Length; i++)
                {
                    string? name = terms[i].ColumnName; int at = -1;
                    if (name is not null) for (int k = 0; k < key.Columns.Count; k++) if (SchemaNames.Equal(name, key.Columns[k])) { at = k; break; }
                    if (at < 0 || (used & (1UL << at)) != 0) return false;
                    used |= 1UL << at;
                    // Untouched invalid incoming keys can coexist with an
                    // UPDATE. Do not bind their missing columns speculatively.
                    if (key.ParentColumns.Count == 0 && (parent.Table.PrimaryKey is null || at >= parent.Table.PrimaryKey.Columns.Count)) return false;
                    int p = parent.Table.FindColumn(key.ParentColumns.Count == 0 ? parent.Table.PrimaryKey!.Columns[at].ColumnName! : key.ParentColumns[at]);
                    if (p < 0) return false;
                    var definition = parent.Table.Columns[p];
                    if (child.Columns[child.RequireColumn(name!)].Affinity != definition.Affinity || !SchemaNames.Equal(terms[i].Collation, definition.Collation)) return false;
                    ordinals[i] = p;
                }
                parents = ordinals; return true;
            }
        }
        var result = children.ToArray();
        if (!ignoreMismatch && result.Length <= 128) parent.ForeignChildren = new(parent.Schema.Catalog, result);
        return result;
    }

    private List<SqlRow> ForeignChildRows(ResolvedTable parent, ForeignChildBinding binding, SqlRow old, bool existenceOnly)
    {
        var target = new ResolvedTable(parent.Schema, binding.Child);
        if (HasApplicationCollations || binding.ParentColumns is not { } columns || !binding.Primary && binding.Index is null)
            return ReadRows(target);
        MarkSchemaRead(parent.Schema);
        var tree = parent.Schema.Tree; var table = binding.Child;
        var fields = binding.Primary ? TableFields(table) : IndexFields(binding.Index!, table);
        var prefix = new SqlValue[columns.Length];
        for (int i = 0; i < prefix.Length; i++)
        {
            prefix[i] = old.Values[columns[i]].ApplyAffinity(parent.Table.Columns[columns[i]].Affinity);
            if (prefix[i].Type == StorageClass.Null) return [];
        }
        uint root = binding.Primary ? table.RootPage : binding.Index!.RootPage;
        var cursor = tree.CreateIndexReadCursor(root, fields); var encoding = tree.Encoding;
        List<SqlRow> result = [];
        for (bool found = cursor.Seek(prefix); found; found = cursor.Next())
        {
            var record = cursor.CurrentRecord();
            if (BtreeRecordComparer.CompareValidatedValues(record, prefix, fields, encoding, prefixOnly: true) != 0) break;
            WorkDiagnostics.Count(WorkCounter.ForeignChildEntries);
            Tick();
            if (existenceOnly)
            {
                // A qualified prefix already proves RESTRICT. No payload or
                // shadow table lookup is needed for this existence consumer.
                throw new EngineException(ResultCode.ConstraintTrigger, "FOREIGN KEY constraint failed");
            }
            if (binding.Primary) result.Add(SqlRow.Single(table, 0, DecodeRow(table, record, 0, encoding)));
            else
            {
                var key = RecordCodec.Decode(record, encoding);
                if (!table.WithoutRowid)
                {
                    long id = key[^1].Integer;
                    var row = tree.SeekTable(table.RootPage, id) ?? throw new EngineException(ResultCode.CorruptIndex, "Index references a missing child row.");
                    result.Add(SqlRow.Single(table, id, DecodeRow(table, row.Record, id, encoding)));
                }
                else
                {
                    var layout = IndexLayout(binding.Index!, table);
                    var pk = new SqlValue[table.PrimaryKey!.Columns.Count];
                    for (int i = 0; i < pk.Length; i++) pk[i] = key[Array.IndexOf(layout.RecordColumns, table.RequireColumn(table.PrimaryKey.Columns[i].ColumnName!))];
                    byte[] row = tree.SeekIndex(table.RootPage, pk, TableFields(table)) ?? throw new EngineException(ResultCode.CorruptIndex, "Index references a missing child row.");
                    result.Add(SqlRow.Single(table, 0, DecodeRow(table, row, 0, encoding)));
                }
            }
        }
        // Close the read traversal before cascades alter any of its pages.
        return result;
    }
}
