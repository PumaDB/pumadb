using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Schema;

/// <summary>Shared row construction and integrity semantics used by INSERT, UPDATE, ALTER and maintenance.</summary>
public static class RowConstraints
{
    public const string ConflictActionDataKey = "PumaDB.ConflictAction";

    // insert.c/update.c emit affinity and constraint operations at prepare time.
    // Prepared rowid writes have already checked the rowid; generated columns
    // receive affinity when their expressions are evaluated.
    internal static (int Column, Affinity Affinity)[] BindAffinities(TableDefinition table)
    {
        List<(int, Affinity)> result = [];
        ReadOnlySpan<ColumnDefinition> columns = table.ColumnSpan;
        for (int i = 0; i < columns.Length; i++)
            if (i != table.RowidAlias && columns[i].GeneratedSql is null && columns[i].Affinity != Affinity.Blob &&
                !(table.Strict && columns[i].IsAnyType)) result.Add((i, columns[i].Affinity));
        return result.ToArray();
    }
    internal static void ApplyAffinities((int Column, Affinity Affinity)[] columns, SqlValue[] row)
    {
        foreach (var column in columns) SqlValue.ApplyAffinity(ref row[column.Column], column.Affinity);
    }

    public static SqlValue[] Create(TableDefinition table, IReadOnlyDictionary<string, SqlValue> supplied,
        Func<string, SqlValue[], SqlValue> evaluate)
    {
        var row = new SqlValue[table.Columns.Count]; var present = new bool[row.Length];
        foreach ((string name, SqlValue value) in supplied)
        {
            int i = table.RequireColumn(name);
            if (table.Columns[i].GeneratedSql != null) throw new EngineException(ResultCode.Error, $"cannot INSERT into generated column \"{name}\"");
            row[i] = value.OwnedCopy(); present[i] = true;
        }
        for (int i = 0; i < row.Length; i++)
            if (!present[i] && table.Columns[i].DefaultExpressionSql is string expression) row[i] = evaluate(expression, row);
        ApplyAffinities(table, row); ComputeGenerated(table, row, evaluate); return row;
    }

    // The INSERT statement resolves its column list once. Negative ordinals are
    // rowid pseudo-columns or ignored duplicates; the presence mask is immutable.
    internal static SqlValue[] Create(TableDefinition table, ReadOnlySpan<int> columns, ReadOnlySpan<bool> present,
        ReadOnlySpan<SqlValue> supplied, Func<string, SqlValue[], SqlValue> evaluate)
    {
        var row = new SqlValue[table.Columns.Count];
        for (int i = 0; i < supplied.Length; i++)
            if (columns[i] >= 0) row[columns[i]] = supplied[i].OwnedCopy();
        for (int i = 0; i < row.Length; i++)
            if (!present[i] && table.Columns[i].DefaultExpressionSql is string expression) row[i] = evaluate(expression, row);
        // INSERT computes generated columns after assigning the INTEGER PRIMARY
        // KEY. Evaluating here would compute each expression twice, first with NULL.
        ApplyAffinities(table, row); return row;
    }

    public static void ApplyAffinities(TableDefinition table, SqlValue[] row)
    {
        ReadOnlySpan<ColumnDefinition> columns = table.ColumnSpan;
        if (row.Length != columns.Length) throw new ArgumentException("Row column count differs from the table.", nameof(row));
        for (int i = 0; i < row.Length; i++)
        {
            ColumnDefinition column = columns[i];
            if (!(table.Strict && column.IsAnyType)) SqlValue.ApplyAffinity(ref row[i], column.Affinity);
        }
    }

    public static void ComputeGenerated(TableDefinition table, SqlValue[] row, Func<string, SqlValue[], SqlValue> evaluate, bool includeStored = true)
        => ComputeGenerated(table, row, evaluate, includeStored, null);

    internal static void ComputeGenerated(TableDefinition table, SqlValue[] row,
        Func<string, SqlValue[], SqlValue> evaluate, bool includeStored, bool[]? required)
    {
        int[] order = GeneratedOrder(table);
        ReadOnlySpan<ColumnDefinition> columns = table.ColumnSpan;
        // sqlite3ComputeGeneratedColumns emits OP_TypeCheck for regular inputs
        // before evaluating generated expressions, even before NOT NULL IGNORE.
        if (includeStored && table.Strict && order.Length != 0)
            for (int i = 0; i < columns.Length; i++)
                if (columns[i].GeneratedSql is null && row[i].Type != StorageClass.Null &&
                    (columns[i].StrictStorageMask & (1 << (int)row[i].Type)) == 0)
                    ThrowDatatype(table, i, row[i].Type);
        foreach (int i in order)
        {
            ColumnDefinition column = columns[i];
            if (!includeStored && column.Stored || required is not null && !required[i]) continue;
            row[i] = evaluate(column.GeneratedSql!, row);
            if (!(table.Strict && column.IsAnyType)) SqlValue.ApplyAffinity(ref row[i], column.Affinity);
        }
    }

    internal static int[] GeneratedOrder(TableDefinition table) => table.GeneratedEvaluationOrder ??= BuildGeneratedOrder(table);

    internal static void ThrowDatatype(TableDefinition table, int ordinal, StorageClass type)
    {
        ColumnDefinition column = table.Columns[ordinal];
        Throw(ResultCode.ConstraintDatatype, $"cannot store {(type==StorageClass.Integer?"INT":type.ToString().ToUpperInvariant())} value in {column.DeclaredType} column {table.Name}.{column.Name}");
    }

    private static int[] BuildGeneratedOrder(TableDefinition table)
    {
        if (!table.Columns.Any(c => c.GeneratedSql != null)) return [];
        var dependencies=new int[table.Columns.Count][];var ready=new bool[table.Columns.Count];
        var order=new List<int>();int pending=0;
        for(int i=0;i<table.Columns.Count;i++)
        {
            string? expression = table.Columns[i].GeneratedSql;
            if(expression is null){ready[i]=true;continue;}
            var tokens=SqlParser.ParseForExecution("SELECT "+expression).Tokens;int position=1;
            var required=new HashSet<int>();Collect(ExpressionParser.Parse(tokens,ref position));
            dependencies[i]=required.ToArray();pending++;
            void Collect(SqlExpression value)
            {
                if(value is NameExpression name && table.FindColumn(name.Parts[^1]) is int column && column>=0)required.Add(column);
                foreach(var child in SqlSemanticValidator.Children(value))Collect(child);
            }
        }
        // insert.c computes available columns in declaration order, repeating
        // until every dependency is ready. The last unresolved column names
        // the cycle; this check must run during preparation, even for no rows.
        while(pending!=0)
        {
            bool progress=false;int last=-1;
            for(int i=0;i<ready.Length;i++)
            {
                if(ready[i])continue;
                if(dependencies[i].Any(d=>!ready[d])){last=i;continue;}
                ready[i]=true;order.Add(i);pending--;progress=true;
            }
            if(!progress)throw new EngineException(ResultCode.Error,$"generated column loop on \"{table.Columns[last].Name}\"");
        }
        return order.ToArray();
    }

    public static void Validate(TableDefinition table, SqlValue[] row, Func<string, SqlValue[], SqlValue> evaluate,
        bool ignoreChecks = false, ConflictAction? overrideConflict = null,Func<string,SqlValue[],SqlValue>? evaluatePure=null, bool[]? checkMask=null,
        Func<string,SqlValue[],SqlValue>? evaluateCheck=null)
    {
        bool replaced = false;
        ReadOnlySpan<ColumnDefinition> columns = table.ColumnSpan;
        for (int i = 0; i < row.Length; i++)
        {
            ColumnDefinition column = columns[i];
            if (row[i].Type == StorageClass.Null && column.NotNull && column.DefaultExpressionSql != null
                && (overrideConflict ?? column.NotNullConflict) == ConflictAction.Replace)
            { row[i] = evaluate(column.DefaultExpressionSql, row).ApplyAffinity(column.Affinity); replaced |= row[i].Type != StorageClass.Null; }
        }
        if (replaced) ComputeGenerated(table, row, evaluatePure??evaluate);
        for (int i = 0; i < row.Length; i++)
        {
            ColumnDefinition column = columns[i]; SqlValue value = row[i];
            if (value.Type == StorageClass.Null)
            {
                if (column.NotNull && i != table.RowidAlias)
                {
                    ConflictAction conflict = overrideConflict ?? column.NotNullConflict;
                    Throw(ResultCode.ConstraintNotNull, $"NOT NULL constraint failed: {table.Name}.{column.Name}", conflict);
                }
                continue;
            }
            if (table.Strict && (column.StrictStorageMask & (1 << (int)value.Type)) == 0)
                ThrowDatatype(table, i, value.Type);
        }
        if (ignoreChecks) return;
        for (int i = 0; i < table.Checks.Count; i++)
        {
            if (checkMask is not null && !checkMask[i]) continue;
            WorkDiagnostics.Count(WorkCounter.ChecksEvaluated);
            CheckConstraint check = table.Checks[i];
            SqlValue value = (evaluateCheck??evaluatePure??evaluate)(check.ExpressionSql, row);
            if (value.Type != StorageClass.Null && value.ToReal() == 0)
                Throw(ResultCode.ConstraintCheck, $"CHECK constraint failed: {check.Name ?? check.ExpressionSql}", overrideConflict ?? ConflictAction.Abort);
        }
    }

    public static bool KeyEquals(SqlValue[] left, SqlValue[] right, IReadOnlyList<IndexTerm> terms,
        TableDefinition table, Func<string, SqlValue[], SqlValue> evaluate, bool nullsEqual = false)
    {
        foreach (IndexTerm term in terms)
        {
            int column = term.ColumnName == null ? -1 : table.FindColumn(term.ColumnName);
            SqlValue a = column >= 0 ? left[column] : evaluate(term.ExpressionSql, left);
            SqlValue b = column >= 0 ? right[column] : evaluate(term.ExpressionSql, right);
            if (!nullsEqual && (a.Type == StorageClass.Null || b.Type == StorageClass.Null)) return false;
            if (SqlValue.Compare(a, b, term.ResolvedCollation) != 0) return false;
        }
        return true;
    }

    public static bool ForeignKeyMatches(TableDefinition childTable, SqlValue[] child, ForeignKeyDefinition foreignKey,
        TableDefinition parentTable, SqlValue[] parent)
    {
        int parentCount = foreignKey.ParentColumns.Count != 0 ? foreignKey.ParentColumns.Count : parentTable.PrimaryKey?.Columns.Count ?? 0;
        if (parentCount != foreignKey.Columns.Count) throw new EngineException(ResultCode.Error, $"foreign key mismatch - \"{childTable.Name}\" referencing \"{parentTable.Name}\"");
        for (int i = 0; i < foreignKey.Columns.Count; i++)
        {
            SqlValue value = child[childTable.RequireColumn(foreignKey.Columns[i])];
            if (value.Type == StorageClass.Null) return true;
        }
        for (int i = 0; i < foreignKey.Columns.Count; i++)
        {
            string parentName = foreignKey.ParentColumns.Count != 0 ? foreignKey.ParentColumns[i] : parentTable.PrimaryKey!.Columns[i].ColumnName!;
            int parentColumn = parentTable.RequireColumn(parentName);
            ColumnDefinition definition = parentTable.Columns[parentColumn];
            SqlValue value = child[childTable.RequireColumn(foreignKey.Columns[i])].ApplyAffinity(definition.Affinity);
            if (SqlValue.Compare(value, parent[parentColumn], definition.ResolvedCollation) != 0) return false;
        }
        return true;
    }

    public static bool ForeignKeyIsNull(TableDefinition table, SqlValue[] row, ForeignKeyDefinition foreignKey)
    {
        for (int i = 0; i < foreignKey.Columns.Count; i++)
            if (row[table.RequireColumn(foreignKey.Columns[i])].Type == StorageClass.Null) return true;
        return false;
    }

    public static SqlValue[] ToStored(TableDefinition table, SqlValue[] row)
    {
        int[] order = table.StorageOrder; var result = new SqlValue[order.Length];
        for (int i = 0; i < order.Length; i++) result[i] = order[i] == table.RowidAlias ? SqlValue.Null : row[order[i]];
        return result;
    }

    public static SqlValue[] FromStored(TableDefinition table, ReadOnlySpan<SqlValue> stored, long rowid,
        Func<string, SqlValue[], SqlValue> evaluate)
        => FromStored(table, stored, rowid, evaluate, null);

    internal static SqlValue[] FromStored(TableDefinition table, ReadOnlySpan<SqlValue> stored, long rowid,
        Func<string, SqlValue[], SqlValue> evaluate, bool[]? required)
    {
        int[] order = table.StorageOrder; var row = new SqlValue[table.Columns.Count];
        int present = Math.Min(order.Length, stored.Length);
        for (int i = 0; i < present; i++) row[order[i]] = stored[i];
        for (int i = present; i < order.Length; i++)
        {
            int ordinal = order[i];
            ColumnDefinition column = table.Columns[ordinal];
            if (column.DefaultExpressionSql is not string expression) continue;
            row[ordinal] = evaluate(expression, row);
            // update.c/sqlite3ColumnDefault constructs OP_Column's fallback
            // with the column affinity. Existing stored fields must keep their
            // storage classes; STRICT ANY also preserves an unconverted default.
            if (!(table.Strict && column.IsAnyType)) SqlValue.ApplyAffinity(ref row[ordinal], column.Affinity);
        }
        for (int i = 0; i < row.Length; i++)
            if (row[i].Type == StorageClass.Integer && table.Columns[i].Affinity == Affinity.Real) row[i] = SqlValue.FromReal(row[i].Integer);
        if (table.RowidAlias >= 0) row[table.RowidAlias] = SqlValue.FromInteger(rowid);
        ComputeGenerated(table, row, evaluate, includeStored: false, required); return row;
    }

    public static BuiltinCollation Collation(string name)
    {
        if (SchemaNames.Equal(name, "BINARY")) return BuiltinCollation.Binary;
        if (SchemaNames.Equal(name, "NOCASE")) return BuiltinCollation.NoCase;
        if (SchemaNames.Equal(name, "RTRIM")) return BuiltinCollation.RTrim;
        throw new EngineException(ResultCode.ErrorMissingCollation, $"no such collation sequence: {name}");
    }
    public static ConflictAction GetConflictAction(EngineException exception) => exception.Data[ConflictActionDataKey] is ConflictAction action ? action : ConflictAction.Abort;
    public static void Throw(ResultCode code, string message, ConflictAction action = ConflictAction.Abort)
    {
        var exception = new EngineException(code, message); exception.Data[ConflictActionDataKey] = action; throw exception;
    }
}
