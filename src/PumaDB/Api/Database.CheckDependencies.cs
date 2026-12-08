using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Api;

public sealed partial class Database
{
    private void ValidateCheckFunctions(TableDefinition table, bool[]? checks = null)
    {
        if (IgnoreCheckConstraints || SchemaNameValidation || table.Checks.Count == 0) return;
        // insert.c generates only CHECKs affected by this write. Retain the
        // syntax facts on the schema, but resolve registrations on every bind.
        // Reading a table with an unavailable CHECK function remains valid.
        if (table.CheckFunctions is null)
        {
            var functions = new (string Name, int Arity)[table.Checks.Count][];
            for (int i = 0; i < functions.Length; i++)
            {
                List<(string, int)>? calls = null;
                void Visit(SqlExpression expression)
                {
                    if (expression is InExpression { Values.Count: 0, Query: null }) return;
                    if (expression is CallExpression call)
                        (calls ??= []).Add((call.Name, call.Arguments is [NameExpression { Parts: ["*"] }] ? 0 : call.Arguments.Count));
                    if (expression is LikeExpression like)
                        (calls ??= []).Add((like.Operator, like.Escape is null ? 2 : 3));
                    foreach (var child in QueryChildren(expression)) Visit(child);
                }
                Visit(ParsedExpression(table.Checks[i].ExpressionSql, predicate: true));
                functions[i] = calls?.ToArray() ?? [];
            }
            table.CheckFunctions = functions;
        }
        for (int i = 0; i < table.CheckFunctions.Length; i++)
            if (checks is null || checks[i])
                foreach (var call in table.CheckFunctions[i])
                {
                    if (FunctionInfo(call.Name, call.Arity) is not { Scalar: true })
                        throw new EngineException(ResultCode.Error, "unknown function: " + call.Name + "()");
                    if (!table.TemporarySchema && FindFunction(call.Name, call.Arity) is { } function &&
                        ((function.Flags & FunctionFlags.DirectOnly) != 0 || !TrustedSchema && (function.Flags & FunctionFlags.Innocuous) == 0))
                        throw new EngineException(ResultCode.Error, "unsafe use of " + call.Name + "()");
                }
    }

    private static SqlExpression SimplifyCheckPredicate(SqlExpression expression)
    {
        // expr.c/sqlite3ExprSimplifiedAndOr runs in the conditional code
        // generator. Do not fold scalar arguments or CASE result values here.
        if (expression is BinaryExpression { Operator: "AND" or "OR" } binary)
        {
            var left = SimplifyCheckPredicate(binary.Left);
            var right = SimplifyCheckPredicate(binary.Right);
            static bool Is(SqlExpression value, bool truth) => value is LiteralExpression { Value.Type: StorageClass.Integer } literal &&
                (literal.Value.Integer != 0) == truth;
            if (Is(left, true) || Is(right, false)) return binary.Operator == "AND" ? right : left;
            if (Is(right, true) || Is(left, false)) return binary.Operator == "AND" ? left : right;
            return ReferenceEquals(left, binary.Left) && ReferenceEquals(right, binary.Right) ? binary : binary with { Left = left, Right = right };
        }
        if (expression is UnaryExpression { Operator: "NOT" } unary)
        {
            var operand = SimplifyCheckPredicate(unary.Operand);
            return ReferenceEquals(operand, unary.Operand) ? unary : unary with { Operand = operand };
        }
        return expression;
    }

    // insert.c sqlite3ExprReferencesUpdatedColumn and the supplied alternative's
    // ColumnDependencies: syntactic SET membership, never old/new value equality.
    // Schema facts contain ordinals only; callback identities/values are not cached.
    private bool[]? BindUpdateChecks(TableDefinition table, int[] assigned)
    {
        if (table.Checks.Count == 0) return null;
        int Identity(int column) => column < 0 ? table.RowidAlias >= 0 ? table.RowidAlias : table.Columns.Count : column;
        if (table.CheckColumnDependencies is null)
        {
            var dependencies = new int[table.Checks.Count][];
            for (int i = 0; i < dependencies.Length; i++)
            {
                HashSet<int> referenced = [];
                void Visit(SqlExpression expression)
                {
                    if (expression is NameExpression name)
                    {
                        string text = name.Parts[^1];
                        int column = table.FindColumn(text);
                        if (column < 0 && IsRowid(table,text)) column = Identity(-1);
                        if (column >= 0 && referenced.Add(column) && column < table.Columns.Count &&
                            table.Columns[column].GeneratedSql is string generated) Visit(ParsedExpression(generated));
                    }
                    foreach (var child in QueryChildren(expression)) Visit(child);
                }
                Visit(ParsedExpression(table.Checks[i].ExpressionSql));
                dependencies[i] = referenced.ToArray();
            }
            table.CheckColumnDependencies = dependencies;
        }
        bool[] checks = new bool[table.Checks.Count];
        for (int i = 0; i < checks.Length; i++)
            foreach (int column in assigned)
                if (Array.IndexOf(table.CheckColumnDependencies[i],Identity(column)) >= 0) { checks[i] = true; break; }
        return checks;
    }
}
