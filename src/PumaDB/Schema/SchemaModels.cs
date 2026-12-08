using System.Text;
using System.Runtime.InteropServices;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Schema;

public enum ConflictAction { Abort, Rollback, Fail, Ignore, Replace }
public enum ForeignKeyAction { NoAction, Restrict, SetNull, SetDefault, Cascade }
public enum TriggerTiming { Before, After, InsteadOf }
public enum TriggerEvent { Insert, Update, Delete }

public sealed record IndexTerm(string ExpressionSql, string? ColumnName = null,
    bool Descending = false, string Collation = "BINARY", bool ExplicitCollation = false)
{
    internal BuiltinCollation? BoundCollation;
    internal BuiltinCollation ResolvedCollation => BoundCollation ?? RowConstraints.Collation(Collation);
}
public sealed record UniqueConstraint(IReadOnlyList<IndexTerm> Columns,
    ConflictAction Conflict = ConflictAction.Abort, string? Name = null)
{
    internal bool ExplicitConflict { get; init; }
}
public sealed record CheckConstraint(string ExpressionSql, string? Name = null);
public sealed record ForeignKeyDefinition(IReadOnlyList<string> Columns, string ParentTable,
    IReadOnlyList<string> ParentColumns, ForeignKeyAction OnDelete = ForeignKeyAction.NoAction,
    ForeignKeyAction OnUpdate = ForeignKeyAction.NoAction, bool Deferred = false, string? Name = null);

public sealed class ColumnDefinition
{
    private string declaredType = "";
    private Affinity affinity = Affinity.Blob;
    public required string Name { get; init; }
    public string DeclaredType
    {
        get => declaredType;
        init
        {
            declaredType = value; affinity = SqliteAffinity.FromDeclaration(Encoding.UTF8.GetBytes(value));
            IsAnyType = SchemaNames.Equal(value, "ANY");
            StrictStorageMask = IsAnyType ? byte.MaxValue : SchemaNames.Equal(value, "INT") || SchemaNames.Equal(value, "INTEGER")
                ? (byte)(1 << (int)StorageClass.Integer) : SchemaNames.Equal(value, "REAL")
                ? (byte)((1 << (int)StorageClass.Integer) | (1 << (int)StorageClass.Real)) : SchemaNames.Equal(value, "TEXT")
                ? (byte)(1 << (int)StorageClass.Text) : SchemaNames.Equal(value, "BLOB") ? (byte)(1 << (int)StorageClass.Blob) : (byte)0;
        }
    }
    public Affinity Affinity => affinity;
    // sqlite3SubqueryColumnTypes preserves SQLITE_AFF_NONE for expressions
    // in views/derived tables. An ordinary untyped stored column uses BLOB.
    internal bool NoExpressionAffinity;
    internal Affinity? ExpressionAffinity => NoExpressionAffinity?null:affinity;
    internal bool IsAnyType { get; private init; }
    internal byte StrictStorageMask { get; private init; }
    public bool NotNull { get; internal set; }
    public ConflictAction NotNullConflict { get; internal set; }
    public string? DefaultSql { get; internal set; }
    public string? DefaultExpressionSql { get; internal set; }
    public bool DefaultIsParenthesized { get; internal set; }
    public string? GeneratedSql { get; internal set; }
    public bool Stored { get; internal set; }
    public string Collation { get; internal set; } = "BINARY";
    internal BuiltinCollation? BoundCollation;
    internal BuiltinCollation ResolvedCollation => BoundCollation ?? RowConstraints.Collation(Collation);
    public int PrimaryKeyPosition { get; internal set; }
    internal bool VirtualHidden;
    internal void RemoveVirtualHiddenTypeModifier()
    {
        // vtab.c removes only the first space-delimited HIDDEN word after
        // declaration parsing. Preserve the original type spelling/affinity.
        for (int start = 0; start <= declaredType.Length - 6; start++)
        {
            if ((start != 0 && declaredType[start - 1] != ' ') ||
                !declaredType.AsSpan(start, 6).Equals("hidden", StringComparison.OrdinalIgnoreCase) ||
                (start + 6 != declaredType.Length && declaredType[start + 6] != ' ')) continue;
            int length = start + 6 == declaredType.Length ? 6 : 7;
            declaredType = declaredType.Remove(start, length);
            if (start == declaredType.Length && start > 0) declaredType = declaredType[..^1];
            VirtualHidden = true;
            return;
        }
    }
    public bool Hidden => GeneratedSql != null || VirtualHidden;
}

/// <summary>SQL schema metadata; the root-page binding belongs to the catalog snapshot.</summary>
public sealed class TableDefinition
{
    private int[]? storageOrder;
    private bool[]? storedRealAffinities;
    private bool storedRealAffinitiesBound;
    internal bool[]? StoredRealAffinities
    {
        get
        {
            if (!storedRealAffinitiesBound)
            {
                ReadOnlySpan<ColumnDefinition> columns = ColumnSpan;
                for (int i = 0; i < columns.Length; i++)
                    if (columns[i].Affinity == Affinity.Real && (columns[i].GeneratedSql is null || columns[i].Stored))
                        (storedRealAffinities ??= new bool[columns.Length])[i] = true;
                storedRealAffinitiesBound = true;
            }
            return storedRealAffinities;
        }
    }
    internal int[]? GeneratedEvaluationOrder;
    internal bool TemporarySchema;
    internal bool HasConflictingIndexRoots;
    internal int[][]? CheckColumnDependencies;
    internal (string Name, int Arity)[][]? CheckFunctions;
    internal Dictionary<string,PumaDB.Vm.RowWriteExpressions.BoundExpression?>? CheckProgramTemplates;
    internal KeyField[]? StorageKeyFields;
    public required string Name { get; init; }
    public string? SchemaName { get; init; }
    public required string Sql { get; init; }
    public uint RootPage { get; set; }
    public required IReadOnlyList<ColumnDefinition> Columns { get; init; }
    // Parsed catalogs own a List; synthesized tables commonly own an array.
    // Row execution can traverse either contiguous representation without an
    // IReadOnlyList dispatch for every column. Custom metadata remains valid.
    internal ReadOnlySpan<ColumnDefinition> ColumnSpan => Columns switch
    {
        List<ColumnDefinition> list => CollectionsMarshal.AsSpan(list),
        ColumnDefinition[] array => array,
        _ => Columns.ToArray()
    };
    internal IndexDefinition? PlannerPrimaryIndex;
    public UniqueConstraint? PrimaryKey { get; init; }
    public IReadOnlyList<UniqueConstraint> UniqueConstraints { get; init; } = [];
    public IReadOnlyList<UniqueConstraint> IndexConstraints { get; init; } = [];
    public IReadOnlyList<CheckConstraint> Checks { get; init; } = [];
    public IReadOnlyList<ForeignKeyDefinition> ForeignKeys { get; init; } = [];
    public bool Strict { get; init; }
    public bool WithoutRowid { get; init; }
    public bool AutoIncrement { get; init; }
    public int RowidAlias { get; init; } = -1;
    public int StoredColumnCount => Columns.Count(c => c.GeneratedSql == null || c.Stored);
    /// <summary>WITHOUT ROWID records put the primary key first, followed by remaining stored columns.</summary>
    public int[] StorageOrder => storageOrder ??= WithoutRowid
        ? PrimaryKey!.Columns.Select(c=>RequireColumn(c.ColumnName!))
            .Concat(Columns.Select((c, i) => (c, i)).Where(x => x.c.PrimaryKeyPosition == 0 && (x.c.GeneratedSql == null || x.c.Stored)).Select(x => x.i)).ToArray()
        : Columns.Select((c, i) => (c, i)).Where(x => x.c.GeneratedSql == null || x.c.Stored).Select(x => x.i).ToArray();
    public static TableDefinition Parse(string sql) => SchemaParser.ParseTable(sql);
    public int FindColumn(string name)
    {
        for (int i = 0; i < Columns.Count; i++) if (SchemaNames.Equal(Columns[i].Name, name)) return i;
        return -1;
    }
    public int RequireColumn(string name)
    {
        int i = FindColumn(name);
        return i >= 0 ? i : throw new EngineException(ResultCode.Error, $"table {Name} has no column named {name}");
    }
}

public sealed class IndexDefinition
{
    internal IndexStorageLayout? StorageLayout;
    internal PumaDB.Vm.WriteIndexRegisters.Templates? WritePrograms;
    public required string Name { get; init; }
    public string? SchemaName { get; init; }
    public required string TableName { get; init; }
    public string? Sql { get; init; }
    public uint RootPage { get; set; }
    public bool Unique { get; init; }
    public bool PrimaryKey { get; init; }
    public required IReadOnlyList<IndexTerm> Terms { get; set; }
    public string? WhereSql { get; init; }
    public ConflictAction Conflict { get; init; }
    public static IndexDefinition Parse(string sql) => SchemaParser.ParseIndex(sql);
}

internal sealed record IndexStorageLayout(TableDefinition Table, IReadOnlyList<IndexTerm> Terms,
    int[] Columns, int[] Suffix, KeyField[] Fields, int[] RecordColumns)
{
    internal bool[]? ReferencedColumns;
    internal IReadOnlyList<IndexTerm> SearchTerms { get; init; } = Terms;
    internal int[] RealColumns { get; init; } = [];
    internal void CompactReals(Span<SqlValue> values)
    {
        foreach (int ordinal in RealColumns) values[ordinal] = RecordCodec.CompactReal(values[ordinal]);
    }
}

public sealed record ViewDefinition(string Name, string Sql, string SelectSql, IReadOnlyList<string> Columns)
{
    // Table.nCol in SQLite records successful column resolution for this
    // catalog generation. Executable bindings still belong to each statement.
    internal bool ColumnsResolved;
    public static ViewDefinition Parse(string sql) => SchemaParser.ParseView(sql);
}

public sealed record TriggerDefinition(string Name, string TableName, string Sql, TriggerTiming Timing,
    TriggerEvent Event, IReadOnlyList<string> UpdateColumns, string? WhenSql, IReadOnlyList<string> Statements)
{
    public string? TableSchema { get; init; }
    // DETACH retains the name for DROP but removes the executable table link.
    internal bool Detached { get; init; }
    public static TriggerDefinition Parse(string sql) => SchemaParser.ParseTrigger(sql);
}

/// <summary>SQLite folds only ASCII identifier characters, regardless of the current culture.</summary>
public static class SchemaNames
{
    public static IEqualityComparer<string> Comparer { get; } = new AsciiComparer();
    public static bool Equal(string a, string b) => Comparer.Equals(a, b);
    public static string Quote(string name) => "\"" + name.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    private sealed class AsciiComparer : IEqualityComparer<string>
    {
        public bool Equals(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return true;
            if (x == null || y == null || x.Length != y.Length) return false;
            if (x.AsSpan().SequenceEqual(y)) return true;
            for (int i = 0; i < x.Length; i++) if (Fold(x[i]) != Fold(y[i])) return false;
            return true;
        }
        public int GetHashCode(string obj)
        {
            // Hash a whole span with the runtime's randomized implementation,
            // rather than mixing one HashCode item per UTF-16 code unit. Unicode
            // case variants may share a bucket, but Equals deliberately retains
            // SQLite's ASCII-only identifier comparison.
            return string.GetHashCode(obj.AsSpan(), StringComparison.OrdinalIgnoreCase);
        }
        private static char Fold(char c) => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
    }
}
