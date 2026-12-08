using PumaDB.Values;

namespace PumaDB.Sql;

public abstract record SqlExpression;
public sealed record LiteralExpression(SqlValue Value) : SqlExpression;
public sealed record NameExpression : SqlExpression, IReadOnlyList<string>
{
    // Expr stores an unqualified identifier token directly. Keep that owned
    // case in this node instead of allocating a separate one-element array.
    // Public caller-supplied lists retain their normal observable behavior.
    private readonly object _parts;
    public NameExpression(IReadOnlyList<string> Parts) => _parts = Parts;
    private NameExpression(string name) => _parts = name;
    internal static NameExpression FromSingle(string name) => new(name);
    // resolve.c keeps EP_Quoted/EP_DblQuoted until lookup fails. Store that
    // rare syntax fact with the quoted spelling, without enlarging every
    // ordinary identifier node or retaining its source SQL/token.
    private sealed class QuotedName(string value, bool doubleQuoted) : IReadOnlyList<string>
    {
        internal string Value => value;
        internal bool DoubleQuoted => doubleQuoted;
        public override string ToString() => value;
        public int Count => 1;
        public string this[int index] => index == 0 ? value : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<string> GetEnumerator() { yield return value; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
    internal static NameExpression FromQuoted(string name, bool doubleQuoted) => new(new QuotedName(name, doubleQuoted));
    internal bool IsQuoted => _parts is QuotedName;
    internal string MissingColumnMessage => _parts is QuotedName {DoubleQuoted:true} quoted
        ? "no such column: \"" + quoted.Value + "\" - should this be a string literal in single-quotes?"
        : "no such column: " + string.Join('.', Parts);
    // Filled by name resolution before a program is published, like Expr's
    // resolved column metadata in SQLite. Rebinding replaces this schema fact.
    internal SqlColumnSymbol? BoundColumn {get;set;}
    internal int ColumnIn(PumaDB.Schema.TableDefinition table)
        =>BoundColumn is { } column && ReferenceEquals(column.Definition,table)?column.Ordinal:table.FindColumn(Parts[^1]);
    internal string? SingleName => _parts as string ?? (_parts as QuotedName)?.Value;
    public IReadOnlyList<string> Parts
    {
        get => _parts is string ? this : (IReadOnlyList<string>)_parts;
        init => _parts = value;
    }
    public void Deconstruct(out IReadOnlyList<string> Parts) => Parts = this.Parts;
    int IReadOnlyCollection<string>.Count => _parts is string ? 1 : ((IReadOnlyList<string>)_parts).Count;
    string IReadOnlyList<string>.this[int index] => _parts is string single
        ? index == 0 ? single : throw new ArgumentOutOfRangeException(nameof(index))
        : ((IReadOnlyList<string>)_parts)[index];
    IEnumerator<string> IEnumerable<string>.GetEnumerator() => _parts is string single
        ? Enumerable.Repeat(single, 1).GetEnumerator() : ((IEnumerable<string>)_parts).GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => ((IEnumerable<string>)this).GetEnumerator();
    protected override bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Parts = "); builder.Append(_parts); return true;
    }
}
public sealed record ParameterExpression(int Index) : SqlExpression;
public sealed record UnaryExpression(string Operator, SqlExpression Operand) : SqlExpression;
public record BinaryExpression(string Operator, SqlExpression Left, SqlExpression Right) : SqlExpression;
internal sealed record JoinEqualityExpression(SqlExpression Left, SqlExpression Right) : BinaryExpression("=", Left, Right);
public sealed record CallExpression(string Name, IReadOnlyList<SqlExpression> Arguments, bool Distinct = false) : SqlExpression
{
    public IReadOnlyList<SqlToken> OrderBy { get; init; } = Array.Empty<SqlToken>();
    public SqlExpression? Filter { get; init; }
    public IReadOnlyList<SqlToken> Window { get; init; } = Array.Empty<SqlToken>();
    public bool IsWindow { get; init; }
    public bool NamedWindowReference { get; init; }
    internal PumaDB.Vm.WindowSpec? WindowSpec { get; init; }
    internal PumaDB.Vm.OrderTerm[]? AggregateOrder { get; init; }
    // Filled only during binding, before the prepared program is published.
    internal int AggregateOwnerDepth { get; set; }
    internal bool ConstantFunction { get; init; }
    // resolve.c marks FULL JOIN's synthesized coalesce with SQLITE_AFF_DEFER.
    internal bool JoinCoalesce { get; init; }
    internal PumaDB.Api.VirtualTableFunction? VirtualFunction { get; init; }
    internal PumaDB.Api.FunctionDefinition? Function { get; init; }
    // resolve.c classifies a call while resolving its function. Later planner
    // and aggregate passes reuse that fact. Rebinding overwrites it; custom
    // functions still take precedence and unbound syntax keeps catalog lookup.
    internal SqlFunctionCatalog.Function? ResolvedFunctionInfo;
    internal SqlFunctionCatalog.Function? FunctionInfo => Function is { } f ? new(f.Arity, f.Scalar is not null, f.Deterministic) : ResolvedFunctionInfo ?? SqlFunctionCatalog.Resolve(Name, Arguments.Count);
}
public sealed record CastExpression(SqlExpression Operand, string TypeName) : SqlExpression;
public sealed record RowExpression(IReadOnlyList<SqlExpression> Values) : SqlExpression;
public sealed record RowValueElementExpression(SqlExpression Operand, int Index, int Count) : SqlExpression;
public sealed record CaseArm(SqlExpression When, SqlExpression Then);
public sealed record CaseExpression(SqlExpression? Operand, IReadOnlyList<CaseArm> Arms, SqlExpression? Else) : SqlExpression;
public sealed record InExpression(SqlExpression Operand, IReadOnlyList<SqlExpression> Values, bool Negated = false, SubqueryExpression? Query = null) : SqlExpression;
public sealed record BetweenExpression(SqlExpression Operand, SqlExpression Lower, SqlExpression Upper, bool Negated = false) : SqlExpression;
public sealed record CollateExpression(SqlExpression Operand, string Collation) : SqlExpression
{
    internal bool Implicit { get; init; }
    internal BuiltinCollation? BoundCollation { get; set; }
    internal BuiltinCollation ResolvedCollation => BoundCollation ?? PumaDB.Schema.RowConstraints.Collation(Collation);
}
public sealed record LikeExpression(string Operator, SqlExpression Operand, SqlExpression Pattern, SqlExpression? Escape = null, bool Negated = false) : SqlExpression
{
    internal PumaDB.Api.VirtualTableFunction? VirtualFunction { get; init; }
}
public sealed record SubqueryExpression(IReadOnlyList<SqlToken> Tokens) : SqlExpression
{
    internal SqlExpressionMetadata[]? ResultMetadata;
    // Expr.x.pSelect owns the resolved child in SQLite. This child has the
    // expression's lifetime; a process-wide weak map adds a lookup per row.
    internal PumaDB.Vm.SelectPlan? PreparedQuery;
    // SELECT expands stars before resolve.c checks comparison widths. DML
    // resolves its expressions first, so retain the width seen at that stage.
    internal int ResolutionWidth;
}
internal sealed record QueryColumnExpression(SqlExpressionMetadata Metadata, bool CarriesCollation = true) : SqlExpression;
// Private execution register for an expression already stored by an index.
// Original syntax supplies affinity/collation; SQL metadata is not rewritten.
internal sealed record IndexedValueExpression(SqlExpression Original, PumaDB.Schema.TableDefinition Table, string Alias, int Ordinal) : SqlExpression;
// update.c's TK_ROW carries a target's internal identity even when every SQL
// rowid spelling is shadowed. Only the UPDATE FROM input projection creates it.
internal sealed record MutationRowidExpression(PumaDB.Schema.TableDefinition Table, string Alias) : SqlExpression;
public sealed record ExistsExpression(SubqueryExpression Query) : SqlExpression;
public sealed record RaiseExpression(string Action, SqlExpression? Message = null) : SqlExpression;
