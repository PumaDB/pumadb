using System.Text;
using System.Runtime.InteropServices;
using PumaDB.Values;

namespace PumaDB.Sql;

public sealed record SqlColumnSymbol(string Schema, string Table, string? Alias, string Name, int Ordinal,
    Affinity Affinity = Affinity.Blob, BuiltinCollation Collation = BuiltinCollation.Binary, bool Hidden = false, bool QualifiedOnly = false)
{
    internal SqlExpression? Binding { get; init; }
    internal SqlExpression? UnqualifiedBinding { get; init; }
    internal SqlColumnLabels? Labels { get; init; }
    internal string? AlternativeQualifier => Labels?.AlternativeQualifier;
    // The exported label may be disambiguated by a nested FROM result, while
    // Name must retain the origin name for USING and qualified resolution.
    internal string? OutputName => Labels?.OutputName;
    internal PumaDB.Schema.TableDefinition? Definition { get; init; }
    internal bool NoExpressionAffinity { get; init; }
    internal Affinity? ExpressionAffinity => NoExpressionAffinity?null:Affinity;
}
internal sealed record SqlColumnLabels(string? AlternativeQualifier,string? OutputName)
{
    internal static SqlColumnLabels? Create(string? qualifier,string? outputName)
        =>qualifier is null && outputName is null?null:new(qualifier,outputName);
}
public readonly record struct ResolvedSqlName(SqlColumnSymbol Column, int CorrelationDepth);

/// <summary>Lexical query scope. Local ambiguity is an error; unmatched names search enclosing SELECTs.</summary>
public sealed class SqlNameScope(SqlNameScope? parent = null)
{
    // resolve.c keeps lexical metadata on NameContext. This state has the
    // same lifetime as its scope; weak handles and identity hashes add no safety.
    internal PumaDB.Vm.SqlSemanticValidator.ScopeState? SemanticState;
    internal bool HasFunctions;
    internal bool HasNonScalarFunctions, RequiresRowValidation, SelectExpanded, HasSubqueries;
    internal bool BindingSensitive;
    internal bool AliasWindowRestricted, AliasAggregateRestricted;
    internal int CorrelationDepth;
    internal List<CallExpression>? OwnedAggregates;
    internal bool AllowsOuterAggregate=true;
    private SqlColumnSymbol[] shared = [];
    private List<SqlColumnSymbol>? columns;
    public SqlNameScope? Parent { get; } = parent;
    public IReadOnlyList<SqlColumnSymbol> Columns => columns is not null ? columns : shared;
    public void Add(SqlColumnSymbol column) => (columns ??= new(shared)).Add(column);
    internal void QualifyOnly(string alias, string name)
    {
        columns ??= new(shared);
        for (int i = 0; i < columns.Count; i++)
            if ((Equal(columns[i].Alias ?? columns[i].Table, alias) || columns[i].Binding is NameExpression b && Equal(b.Parts[^2],alias)) && Equal(columns[i].Name, name))
                columns[i] = columns[i] with { QualifiedOnly = true };
    }
    internal void AddRange(SqlColumnSymbol[] symbols)
    {
        if (columns is null && shared.Length == 0) shared = symbols;
        else (columns ??= new(shared)).AddRange(symbols);
    }
    public ResolvedSqlName Resolve(NameExpression name)
        => TryResolve(name, out var resolved) ? resolved : throw new SqlParseException(name.MissingColumnMessage,-1);
    internal bool TryResolve(NameExpression name, out ResolvedSqlName resolved)
    {
        string? single = name.SingleName;
        int parts = single is null ? name.Parts.Count : 1;
        if (parts is < 1 or > 3) throw new SqlParseException("invalid qualified name",-1);
        // resolve.c keeps zCol/zTab/zDb once per lookup. Parts is a public
        // IReadOnlyList: do not redispatch its count/indexer for every column.
        string columnName = single ?? name.Parts[parts - 1];
        string? qualifier = parts >= 2 ? name.Parts[parts - 2] : null;
        string? schemaName = parts == 3 ? name.Parts[0] : null;
        int depth=0;
        for (SqlNameScope? scope=this;scope is not null;scope=scope.Parent,depth++)
        {
            SqlColumnSymbol? found=null, implicitRowid=null;
            bool ambiguousRowid=false;
            ReadOnlySpan<SqlColumnSymbol> candidates = scope.columns is null ? scope.shared : CollectionsMarshal.AsSpan(scope.columns);
            foreach(var column in candidates)
            {
                bool alternative=qualifier is not null && column.AlternativeQualifier is not null && Equal(qualifier,column.AlternativeQualifier);
                // A nested FROM exports private references as well as public
                // names. Hiding a duplicate USING name must not hide an
                // already-owned reference used to build a later join term.
                // Public SQL cannot address those generated columnN slots.
                bool internalBinding=qualifier is not null && column.AlternativeQualifier is not null &&
                    (ReferenceEquals(name,column.Binding) || ReferenceEquals(name,column.UnqualifiedBinding));
                if ((parts == 1 || alternative) && column.QualifiedOnly && !internalBinding) continue;
                bool bound=qualifier is not null && (column.AlternativeQualifier is null || internalBinding) &&
                    (column.Binding is NameExpression binding && Equal(columnName,binding.Parts[^1]) && Equal(qualifier,binding.Parts[^2]) ||
                    column.UnqualifiedBinding is NameExpression unqualified && Equal(columnName,unqualified.Parts[^1]) && Equal(qualifier,unqualified.Parts[^2]));
                if (!bound && !Equal(columnName,column.Name)) continue;
                if (qualifier is not null && !bound && !alternative && !Equal(qualifier,column.Alias ?? column.Table)) continue;
                if (schemaName is not null && !Equal(schemaName,column.Schema)) continue;
                // resolve.c searches declared columns before its implicit
                // rowid fallback, including across a parenthesized join.
                if(column.Hidden && column.Ordinal<0)
                {ambiguousRowid|=implicitRowid is not null;implicitRowid=column;continue;}
                if(found is not null)
                {
                    found=ResolveUsingMatch(scope,name,columnName,found,column);
                    continue;
                }
                found=column;
            }
            if(found is null && ambiguousRowid)throw new SqlParseException("ambiguous column name: "+string.Join('.',name.Parts),-1);
            found??=implicitRowid;
            if(found is not null) { resolved = new(found,depth); return true; }
        }
        resolved = default; return false;
    }
    private static SqlColumnSymbol ResolveUsingMatch(SqlNameScope scope,NameExpression name,string columnName,
        SqlColumnSymbol found,SqlColumnSymbol column)
    {
        // resolve.c/lookupName merges USING matches even when repeated
        // qualifiers match. Keep this uncommon ambiguity handling out of
        // the ordinary resolver's loop and register state.
        if(column.QualifiedOnly && column.Binding is NameExpression usingColumn &&
            scope.SemanticState?.JoinColumns is { } joined && joined.TryGetValue(columnName,out var key) &&
            key.QualifiedSources is { } sources && sources.TryGetValue(usingColumn.Parts[^2],out var join))
        {
            if(join=="RIGHT")return column;
            if(join=="FULL")return found with {Binding=new CallExpression("coalesce",
                [found.Binding??new NameExpression([found.Alias??found.Table,found.Name]),usingColumn]){JoinCoalesce=true}};
            return found;
        }
        throw new SqlParseException("ambiguous column name: "+string.Join('.',name.Parts),-1);
    }
    public SqlExpressionMetadata Describe(SqlExpression expression)
    {
        switch (expression)
        {
            case NameExpression name:
                if(TryResolve(name,out var resolved))return From(resolved);
                if(name.BoundColumn is { } triggerColumn && name.Parts.Count==2 &&
                    (Equal(name.Parts[0],"old") || Equal(name.Parts[0],"new")))
                    return new(triggerColumn.ExpressionAffinity,triggerColumn.Collation,false,1);
                // Unresolved TRUE/FALSE are literals, including when a CTE
                // derives column metadata from their projection.
                if(name.Parts.Count==1 && !name.IsQuoted && (Equal(name.Parts[0],"true") || Equal(name.Parts[0],"false")))
                    return new(null,BuiltinCollation.Binary,false,0);
                throw new SqlParseException(name.MissingColumnMessage,-1);
            case SubqueryExpression {ResultMetadata: {Length: >0} metadata}:
                return new(metadata[0].Affinity,BuiltinCollation.Binary,false,0);
            case CallExpression {JoinCoalesce:true} joined:
                return Describe(joined.Arguments[0]);
            case CastExpression cast:
                var affinity = SqliteAffinity.FromDeclaration(Encoding.UTF8.GetBytes(cast.TypeName));
                var castOperand = Describe(cast.Operand);
                return new(affinity, castOperand.Collation, false, castOperand.CorrelationDepth);
            case CollateExpression collate:
                var collatedOperand = Describe(collate.Operand);
                return new(collatedOperand.Affinity, collate.ResolvedCollation, !collate.Implicit, collatedOperand.CorrelationDepth);
            case UnaryExpression { Operator: "+" } unary:
                var unaryOperand = Describe(unary.Operand);
                return new(null, unaryOperand.Collation, unaryOperand.ExplicitCollation, unaryOperand.CorrelationDepth);
            default:
                return new(null, BuiltinCollation.Binary, false, 0);
        }
    }
    private static SqlExpressionMetadata From(ResolvedSqlName name) => new(name.Column.ExpressionAffinity,name.Column.Collation,false,name.CorrelationDepth);
    private static BuiltinCollation Collation(string name) => name.ToUpperInvariant() switch
    { "BINARY"=>BuiltinCollation.Binary,"NOCASE"=>BuiltinCollation.NoCase,"RTRIM"=>BuiltinCollation.RTrim,_=>throw new SqlParseException("no such collation sequence: "+name,-1) };
    private static bool Equal(string a,string b)
    {
        if(a.Length!=b.Length) return false;
        // Common names keep their schema spelling. Compare the whole span
        // before per-character ASCII folding; Unicode folding stays excluded.
        if(a.AsSpan().SequenceEqual(b)) return true;
        for(int i=0;i<a.Length;i++) { char x=a[i],y=b[i]; if(x is >= 'A' and <= 'Z') x=(char)(x+32); if(y is >= 'A' and <= 'Z') y=(char)(y+32); if(x!=y) return false; }
        return true;
    }
}
public readonly record struct SqlExpressionMetadata(Affinity? Affinity, BuiltinCollation Collation, bool ExplicitCollation, int CorrelationDepth);
