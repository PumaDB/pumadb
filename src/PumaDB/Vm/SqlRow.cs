using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Vm;

internal sealed record RowPart(TableDefinition Table, string Alias, long RowId, SqlValue[] Values)
{
    // Private prepared trigger frames and proven non-retaining query consumers
    // update this field. Published rows and recursive frames keep ownership.
    public long RowId { get; set; } = RowId;
    internal bool QualifiedOnly { get; init; }
    internal bool NullExtended { get; set; }
    internal PumaDB.Api.Database.LiveRowRead? LiveRead;
}
// One concrete vector per existing frame avoids interface dispatch on every
// column and boxed enumerators during packing. Published rows still own cells;
// preparation copies the short prefix vectors used to bind correlated inputs.
internal sealed class SqlRow(RowPart[] parts, SqlRow? outer = null)
{
    internal RowPart[] Parts => parts;
    internal SqlRow? Outer => outer;
    internal SqlValue[]? Projected;
    internal string[]? ProjectedNames;
    internal IReadOnlyList<SqlRow>? Group;
    internal Dictionary<PumaDB.Sql.SqlExpression,SqlValue>? AggregateValues;
    internal SmallReferenceSet<PumaDB.Sql.SqlExpression>? OmittedExpressions;
    internal WindowValues? WindowValues;
    internal long RowId => parts.Length == 0 ? 0 : parts[0].RowId;
    internal SqlValue[] Values => parts.Length == 0 ? [] : parts[0].Values;
    internal SqlValue Resolve(IReadOnlyList<string> names)
    {
        string name = names[^1]; string? qualifier = names.Count > 1 ? names[^2] : null;
        SqlValue value = default; bool found = false;
        for (int partIndex = 0; partIndex < parts.Length; partIndex++)
        {
            RowPart part = parts[partIndex];
            if (qualifier is null && part.QualifiedOnly) continue;
            if (qualifier is not null && !SchemaNames.Equal(qualifier, part.Alias)) continue;
            int column = part.Table.FindColumn(name);
            bool rowid = column < 0 && !part.Table.WithoutRowid && (SchemaNames.Equal(name, "rowid") || SchemaNames.Equal(name, "_rowid_") || SchemaNames.Equal(name, "oid"));
            if (column < 0 && !rowid) continue;
            if (found) throw new EngineException(ResultCode.Error, "ambiguous column name: " + string.Join('.', names));
            part.LiveRead?.ReadColumn(part,column);
            value = rowid ? part.NullExtended ? SqlValue.Null : SqlValue.FromInteger(part.RowId) : part.Values[column]; found = true;
        }
        if (found) return value;
        if (qualifier is null && ProjectedNames is not null && Projected is not null)
            for (int i = 0; i < ProjectedNames.Length; i++) if (SchemaNames.Equal(ProjectedNames[i], name)) return Projected[i];
        if (outer is not null) return outer.Resolve(names);
        throw new EngineException(ResultCode.Error, "no such column: " + string.Join('.', names));
    }
    private static readonly ColumnDefinition ImplicitRowidColumn=new(){Name="rowid",DeclaredType="INTEGER"};
    internal Affinity? GetAffinity(IReadOnlyList<string> names)=>Definition(names)?.ExpressionAffinity;
    internal BuiltinCollation GetCollation(IReadOnlyList<string> names) => Definition(names)?.ResolvedCollation ?? BuiltinCollation.Binary;
    private ColumnDefinition? Definition(IReadOnlyList<string> names)
    {
        for (int partIndex = 0; partIndex < parts.Length; partIndex++)
        {
            RowPart part = parts[partIndex];
            if (names.Count > 1 && !SchemaNames.Equal(names[^2], part.Alias)) continue;
            string name=names[^1];int index = part.Table.FindColumn(name); if (index >= 0) return part.Table.Columns[index];
            if(!part.Table.WithoutRowid && (SchemaNames.Equal(name,"rowid") || SchemaNames.Equal(name,"_rowid_") || SchemaNames.Equal(name,"oid")))return ImplicitRowidColumn;
        }
        return outer?.Definition(names);
    }
    internal static SqlRow Single(TableDefinition table, long rowid, SqlValue[] values, string? alias = null, SqlRow? outer = null)
        => new([new(table, alias ?? table.Name, rowid, values)], outer);
}
