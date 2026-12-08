using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // expr.c checks the CollSeq when emitting comparison/key operations, even
    // for empty inputs. This cold path runs only while a schema has an absent
    // application collation; ordinary built-in preparation does not walk twice.
    internal void ValidateRequiredCollations(SqlCommand command)
    {
        switch (command)
        {
            case SelectCommand select:
                Query(select.Plan);
                break;
            case InsertCommand insert:
                Write(ResolveTable(insert.Table));
                if (insert.Select is { } input) Query(input);
                if (insert.Rows is { } rows) foreach (var row in rows) foreach (var value in row) Expression(value);
                foreach (var value in insert.Returning) Expression(value);
                break;
            case UpdateCommand update:
                Write(ResolveTable(update.Table), update.Assignments.Keys.ToArray());
                foreach (var value in update.Assignments.Values) Expression(value);
                Expression(update.Where);
                foreach (var value in update.Returning) Expression(value);
                if (update.FromPlan is { } from) Query(from);
                break;
            case DeleteCommand delete:
                var target = ResolveTable(delete.Table);
                // delete.c's truncate operation does not compare any keys.
                if (!CanClearDelete(delete, target)) Write(target);
                Expression(delete.Where);
                foreach (var value in delete.Returning) Expression(value);
                break;
        }
        void Key(SqlExpression value) => RequireCollation(ExpressionRuntime.CollationOf(value, null));
        void Pair(SqlExpression left, SqlExpression right)
        {
            if (left is RowExpression lhs && right is RowExpression rhs && lhs.Values.Count == rhs.Values.Count)
            {
                for (int i = 0; i < lhs.Values.Count; i++) Pair(lhs.Values[i], rhs.Values[i]);
            }
            else RequireCollation(ExpressionRuntime.ComparisonCollation(left, right, null));
        }
        void Query(SelectPlan query)
        {
            foreach (var value in query.Columns) Expression(value);
            foreach (var value in query.GroupBy) { Expression(value); Key(value); }
            foreach (var term in query.Order)
            {
                Expression(term.Expression);
                if (query.Compounds.Length != 0 && term.Expression is LiteralExpression { Value.Type: StorageClass.Integer } ordinal)
                    Key(query.Columns[(int)ordinal.Value.Integer - 1]);
                else Key(term.Expression);
            }
            if (query.Distinct || query.Compounds.Any(t => t.Operator != "UNION ALL"))
                foreach (var value in query.Columns) Key(value);
            Expression(query.Where); Expression(query.Having);
            foreach (var source in query.Sources)
            {
                Expression(source.On);
                if (source.Query is { } nested) Query(nested);
            }
            foreach (var term in query.Compounds) Query(term.Query);
        }
        void Expression(SqlExpression? value)
        {
            switch (value)
            {
                case null: return;
                case BinaryExpression { Operator: "=" or "==" or "!=" or "<>" or "<" or "<=" or ">" or ">=" or "IS" or "IS NOT" } binary:
                    Pair(binary.Left, binary.Right); break;
                case BetweenExpression between:
                    Pair(between.Operand, between.Lower); Pair(between.Operand, between.Upper); break;
                case InExpression included:
                    Key(included.Operand); break;
                case CaseExpression { Operand: { } operand } choice:
                    foreach (var arm in choice.Arms) Pair(operand, arm.When); break;
                case CallExpression call:
                    if (call.Distinct)
                        foreach (var argument in call.Arguments) Key(argument);
                    // expr.c requests a CollSeq only for the built-in's
                    // SQLITE_FUNC_NEEDCOLL flag, not application replacements.
                    if (call is {Function:null,VirtualFunction:null} && call.Arguments.Count != 0 && (call.Name.Equals("min", StringComparison.OrdinalIgnoreCase) ||
                        call.Name.Equals("max", StringComparison.OrdinalIgnoreCase) || call.Name.Equals("nullif", StringComparison.OrdinalIgnoreCase)))
                        RequireCollation(ExpressionRuntime.FunctionComparisonCollation(call.Arguments,null));
                    if (call.AggregateOrder is { } order)
                        foreach (var term in order) Key(term.Expression);
                    if (call.WindowSpec is { } window)
                    {
                        foreach (var partition in window.Partition) Key(partition);
                        foreach (var term in window.Order) Key(term.Expression);
                    }
                    break;
                case SubqueryExpression { PreparedQuery: { } nested }:
                    Query(nested); break;
            }
            foreach (var child in QueryChildren(value)) Expression(child);
        }
        void Write(ResolvedTable target, string[]? assigned = null)
        {
            foreach (var index in target.Schema.Catalog.Indexes.Values)
                if (SchemaNames.Equal(index.TableName, target.Table.Name) &&
                    (assigned is null || IndexAffectedByUpdate(index, target.Table, assigned)))
                    foreach (var term in index.Terms) RequireCollation(term.ResolvedCollation);
            if (target.Table.WithoutRowid && target.Table.PrimaryKey is { } primary)
                foreach (var term in primary.Columns) RequireCollation(term.ResolvedCollation);
        }
    }

    internal void ValidateIntegrityCollations(PragmaCommand pragma)
    {
        // pragma.c resolves comparators before the checking VM is active, so
        // a collation-needed handler may safely install the missing callback.
        if (!HasUnresolvedCollations || !SchemaNames.Equal(pragma.Name.Name, "integrity_check")) return;
        string schemaName = pragma.Name.Schema ?? "main";
        // An unopened TEMP database has no indexes requiring a callback.
        if (SchemaNames.Equal(schemaName,"temp") && !Schemas.ContainsKey("temp")) return;
        var schema = Schema(schemaName);
        schema.Refresh();
        string? onlyTable = pragma.Value switch
        {
            NameExpression identifier => identifier.Parts[^1],
            LiteralExpression {Value.Type:StorageClass.Text} literal => literal.Value.GetText(),
            _ => null
        };
        foreach (var index in schema.Catalog.Indexes.Values)
        {
            // pragma.c skips unrelated tables before obtaining their KeyInfo.
            if (onlyTable is not null && !SchemaNames.Equal(index.TableName,onlyTable)) continue;
            foreach (var term in index.Terms) RequireCollation(term.ResolvedCollation);
        }
    }
}
