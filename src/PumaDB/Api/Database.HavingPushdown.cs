using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SelectPlan PushHavingGroupFilters(SelectPlan plan)
    {
        // select.c/havingToWhere and expr.c/IsConstantOrGroupBy filter whole
        // BINARY groups before aggregation. Keep global aggregates, outer
        // aggregate references and volatile expressions on their original path.
        if (plan.Having is null || plan.GroupBy.Length == 0 || plan.CorrelationDepth != 0) return plan;

        bool ConstantForGroup(SqlExpression expression)
        {
            foreach (var key in plan.GroupBy)
                if (ExpressionRuntime.CollationOf(key, null) == BuiltinCollation.Binary &&
                    SameAggregateExpression(StripCollation(expression), StripCollation(key), plan) &&
                    !UnsafeRewrite(key)) return true;
            if (expression is LiteralExpression or ParameterExpression) return true;
            if (expression is NameExpression or SubqueryExpression or ExistsExpression or InExpression { Query: not null } or RaiseExpression)
                return false;
            if (expression is CallExpression call && (call.IsWindow || call.VirtualFunction is not null ||
                call.FunctionInfo is not { Scalar: true, Deterministic: true })) return false;
            if (expression is LikeExpression { VirtualFunction: not null }) return false;
            foreach (var child in QueryChildren(expression)) if (!ConstantForGroup(child)) return false;
            return true;
        }

        SqlExpression? moved = null, retained = null;
        foreach (var term in Conjuncts(plan.Having))
        {
            if (term is not LiteralExpression { Value.Type: StorageClass.Integer, Value.Integer: 0 } && ConstantForGroup(term))
                moved = AndExpression(moved, term);
            else retained = AndExpression(retained, term);
        }
        return moved is null ? plan : plan with
        {
            Where = AndExpression(plan.Where, moved), Having = retained, AccessPaths = null, BindingState = null
        };
    }
}
