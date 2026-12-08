using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal void ValidateWindowAggregateInputs(SelectPlan plan)
    {
        // window.c lifts aggregate expressions into nested SELECT inputs, but
        // deliberately does not lift aggregates inside scalar subqueries. An
        // outer aggregate there must reach the innermost window's input; an
        // intervening window rewrite otherwise leaves it without an AggInfo.
        // This compatibility check runs only for queries owning outer aggregates.
        List<WindowSpec> groups = [];
        foreach (var expression in plan.Columns) Collect(expression);
        foreach (var term in plan.Order) Collect(term.Expression);
        if (groups.Count == 0) return;
        foreach (var expression in plan.Columns) Validate(expression, false, 0);
        foreach (var term in plan.Order) Validate(term.Expression, false, 0);

        void Collect(SqlExpression expression)
        {
            if (expression is CallExpression { IsWindow: true } call)
            {
                var spec = EffectiveFrame(call);
                if (!groups.Any(previous => SameWindowFrame(previous, spec, plan))) groups.Add(spec);
                return;
            }
            foreach (var child in SqlSemanticValidator.Children(expression)) Collect(child);
        }
        void Validate(SqlExpression expression, bool input, int depth)
        {
            if (expression is CallExpression call)
            {
                if (depth == 0 && call.IsWindow)
                {
                    input = SameWindowFrame(EffectiveFrame(call), groups[^1], plan);
                    foreach (var child in SqlSemanticValidator.Children(call)) Validate(child, input, depth);
                    foreach (var part in call.WindowSpec!.Partition) Validate(part, input, depth);
                    foreach (var term in call.WindowSpec.Order) Validate(term.Expression, input, depth);
                    return;
                }
                if (!call.IsWindow && call.FunctionInfo is { Scalar: false } && call.AggregateOwnerDepth == depth)
                {
                    if (depth != 0 && !input) throw new EngineException(ResultCode.Error, "misuse of aggregate: " + call.Name + "()");
                    return; // Native lifts a direct aggregate as one complete expression.
                }
            }
            if (expression is SubqueryExpression { PreparedQuery: { } query })
            {
                Query(query, depth + 1);
                return;
            }
            if (expression is ExistsExpression exists) Validate(exists.Query, input, depth);
            if (expression is InExpression { Query: { } included }) Validate(included, input, depth);
            foreach (var child in SqlSemanticValidator.Children(expression)) Validate(child, input, depth);

            void Query(SelectPlan query, int nested)
            {
                foreach (var column in query.Columns) Validate(column, input, nested);
                if (query.Where is { } where) Validate(where, input, nested);
                if (query.Having is { } having) Validate(having, input, nested);
                foreach (var term in query.Order) Validate(term.Expression, input, nested);
                foreach (var group in query.GroupBy) Validate(group, input, nested);
                foreach (var compound in query.Compounds) Query(compound.Query, nested);
                foreach (var source in query.Sources)
                {
                    if (source.On is { } on) Validate(on, input, nested);
                    if (source.Query is { } subquery) Query(subquery, nested + 1);
                }
            }
        }
    }

    private bool SameWindowFrame(WindowSpec a, WindowSpec b, SelectPlan plan)
    {
        if(a.Frame!=b.Frame || a.Start.Direction!=b.Start.Direction || a.End.Direction!=b.End.Direction ||
            a.Exclude!=b.Exclude || a.ExplicitExclude!=b.ExplicitExclude ||
            !SameAggregateExpression(a.Start.Offset,b.Start.Offset,plan) || !SameAggregateExpression(a.End.Offset,b.End.Offset,plan) ||
            !SameAggregateArguments(a.Partition,b.Partition,plan) || a.Order.Length!=b.Order.Length)return false;
        for(int i=0;i<a.Order.Length;i++)
            if(a.Order[i].Descending!=b.Order[i].Descending ||
                (a.Order[i].NullsFirst??!a.Order[i].Descending)!=(b.Order[i].NullsFirst??!b.Order[i].Descending) ||
                !SameAggregateExpression(a.Order[i].Expression,b.Order[i].Expression,plan))return false;
        return true;
    }

    private static WindowSpec EffectiveFrame(CallExpression call)
    {
        var spec = call.WindowSpec!;
        if (call.Function is not null) return spec;
        (string Frame, int Start, int End)? bounds = call.Name.ToLowerInvariant() switch
        {
            "row_number" or "lag" => ("ROWS", -2, 0),
            "rank" or "dense_rank" => ("RANGE", -2, 0),
            "percent_rank" => ("GROUPS", 0, 2),
            "cume_dist" => ("GROUPS", 1, 2),
            "ntile" => ("ROWS", 0, 2),
            "lead" => ("ROWS", -2, 2),
            _ => null
        };
        return bounds is not { } b ? spec : spec with
        {
            Frame = b.Frame, Start = new(b.Start, b.Start == 1 ? new LiteralExpression(SqlValue.FromInteger(1)) : null),
            End = new(b.End), Exclude = "NO OTHERS", ExplicitExclude = false
        };
    }
}
