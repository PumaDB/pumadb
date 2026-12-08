using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Vm;

// insert.c emits only applicable NOT NULL, type and CHECK operations. Bind
// ordinals and expression programs once; row execution need not rescan schema
// flags or look up SQL strings. The general RowConstraints path remains for
// unsupported expressions and commands with different row lifetimes.
internal sealed class RowValidationProgram
{
    private readonly record struct ColumnCheck(int Column, byte AllowedTypes, ConflictAction Conflict);
    private readonly record struct Replacement(int Column, RowWriteExpressions.BoundExpression Expression, Affinity Affinity);
    private readonly record struct Check(CheckConstraint Definition, RowWriteExpressions.BoundExpression Expression);
    private readonly TableDefinition _table;
    private readonly RowWriteExpressions? _expressions;
    private readonly ColumnCheck[] _columns;
    private readonly Replacement[] _replacements;
    private readonly Check[] _checks;
    private readonly ConflictAction _checkConflict;

    private RowValidationProgram(TableDefinition table, RowWriteExpressions? expressions, ColumnCheck[] columns,
        Replacement[] replacements, Check[] checks, ConflictAction checkConflict)
    { _table = table; _expressions = expressions; _columns = columns; _replacements = replacements; _checks = checks; _checkConflict = checkConflict; }

    internal void Validate(SqlValue[] row,bool ignoreChecks=false)
    {
        bool replaced = false;
        foreach (var replacement in _replacements)
            if (row[replacement.Column].Type == StorageClass.Null)
            {
                row[replacement.Column] = replacement.Expression.Evaluate(row, _expressions!.Rowid).ApplyAffinity(replacement.Affinity);
                replaced |= row[replacement.Column].Type != StorageClass.Null;
            }
        if (replaced) _expressions!.ComputeGenerated(row);
        foreach (var check in _columns)
        {
            StorageClass type = row[check.Column].Type;
            if ((check.AllowedTypes & (1 << (int)type)) != 0) continue;
            ColumnDefinition column = _table.Columns[check.Column];
            if (type == StorageClass.Null)
                RowConstraints.Throw(ResultCode.ConstraintNotNull, $"NOT NULL constraint failed: {_table.Name}.{column.Name}", check.Conflict);
            RowConstraints.ThrowDatatype(_table, check.Column, type);
        }
        if(ignoreChecks)return;
        foreach (var check in _checks)
        {
            WorkDiagnostics.Count(WorkCounter.ChecksEvaluated);
            SqlValue value = check.Expression.Evaluate(row, _expressions!.Rowid);
            if (value.Type != StorageClass.Null && value.ToReal() == 0)
                RowConstraints.Throw(ResultCode.ConstraintCheck, $"CHECK constraint failed: {check.Definition.Name ?? check.Definition.ExpressionSql}", _checkConflict);
        }
    }

    internal static RowValidationProgram? Create(TableDefinition table, RowWriteExpressions? expressions, ConflictAction? conflict, bool[]? checkMask=null)
    {
        List<ColumnCheck> columns = [];
        List<Replacement> replacements = [];
        for (int i = 0; i < table.Columns.Count; i++)
        {
            // Prepared INSERT/UPDATE has assigned and checked the rowid already.
            if (i == table.RowidAlias) continue;
            ColumnDefinition column = table.Columns[i];
            byte allowed = (byte)((table.Strict ? column.StrictStorageMask : 0x1e) | 1);
            if (column.NotNull) allowed &= 0xfe;
            ConflictAction action = conflict ?? column.NotNullConflict;
            if (allowed != 0x1f && allowed != byte.MaxValue) columns.Add(new(i, allowed, action));
            if (column.NotNull && action == ConflictAction.Replace && column.DefaultExpressionSql is string sql)
                replacements.Add(new(i, expressions!.Bind(sql), column.Affinity));
        }
        int count=checkMask is null?table.Checks.Count:checkMask.Count(static selected=>selected);
        Check[] checks=count==0?[]:new Check[count];
        for (int i=0,at=0; i<table.Checks.Count; i++)
            if (checkMask is null || checkMask[i]) checks[at++]=new(table.Checks[i],expressions!.Bind(table.Checks[i].ExpressionSql));
        return columns.Count == 0 && checks.Length == 0 && replacements.Count == 0 ? null :
            new(table, expressions, columns.ToArray(), replacements.ToArray(), checks, conflict ?? ConflictAction.Abort);
    }
}
