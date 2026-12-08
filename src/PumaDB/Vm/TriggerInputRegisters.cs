using PumaDB.Api;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

internal sealed class TriggerInputRegisters(ProjectionProgram program, bool old)
{
    internal ReadOnlySpan<SqlValue> Load(Database database, SqlValue[] bindings)
    {
        SqlRow source = (old ? database.TriggerOld : database.TriggerNew)!;
        source.Values.CopyTo(program.Columns); program.SetRowid(source.RowId); program.Start(bindings);
        return program.EvaluateValues();
    }
    internal void Clear() => program.Clear();
    internal static TriggerInputRegisters? TryCreate(Database database, SqlExpression[] expressions)
    {
        if (database.TriggerDepth == 0) return null;
        bool? old = null;
        foreach (var expression in expressions) if (!Accept(expression)) return null;
        SqlRow? source = old == true ? database.TriggerOld : database.TriggerNew;
        if (source is null) return null;
        ProjectionProgram? program = ProjectionProgram.TryCreate(expressions, source.Parts[0].Table,encoding:database.ConnectionEncoding);
        return program is null ? null : new(program, old == true);

        bool Accept(SqlExpression expression)
        {
            if (expression is LiteralExpression or ParameterExpression) return true;
            if (expression is BinaryExpression { Operator: "+" or "-" or "*" or "/" or "%" } binary)
                return Accept(binary.Left) && Accept(binary.Right);
            if (expression is not NameExpression { Parts.Count: 2 } name) return false;
            bool useOld = SchemaNames.Equal(name.Parts[0], "old");
            if (!useOld && !SchemaNames.Equal(name.Parts[0], "new") || old.HasValue && old != useOld) return false;
            old = useOld; return true;
        }
    }
}
