using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SelectPlan FlattenLeftJoinProjection(SelectPlan plan)
    {
        // A single wrapper can project a reduced LEFT-join view directly.
        // Do not move its predicates across grouping, windows or row limits.
        if (!OptimizationEnabled(TestOptimizations.QueryFlattener) || plan.Sources.Length != 1 ||
            plan.Compounds.Length != 0 || plan.With.Length != 0 || plan.Aggregate || plan.GroupBy.Length != 0 ||
            plan.Having is not null || HasQueryWindows(plan) || plan.Sources[0].Query is not { } query ||
            query.Sources.Length < 2 || query.Compounds.Length != 0 || query.With.Length != 0 || query.Values is not null ||
            query.NestedFrom || query.Aggregate || query.Distinct || query.GroupBy.Length != 0 || query.Having is not null ||
            query.Order.Length != 0 || query.Limit is not null || query.Offset is not null || HasQueryWindows(query) ||
            !query.Sources.Any(s => s.Join == "LEFT") || query.Sources.Any(s => s.Join is "RIGHT" or "FULL") ||
            QueryExpressions(query).Any(UnsafeRewrite) || QueryExpressions(plan).Any(HasSubquery)) return plan;
        var source = plan.Sources[0];
        SqlExpression Replace(NameExpression name)
        {
            if (QuerySource(name, plan) != 0) return name;
            int column = source.ResultTable!.FindColumn(name.Parts[^1]);
            return column < 0 ? name : query.Columns[column];
        }
        SqlExpression Rewrite(SqlExpression expression) => MapExpression(expression, Replace);
        return plan with { Sources = query.Sources, Columns = plan.Columns.Select(Rewrite).ToArray(),
            Where = AndExpression(query.Where, plan.Where is null ? null : Rewrite(plan.Where)),
            Order = plan.Order.Select(o => o with { Expression = Rewrite(o.Expression) }).ToArray(),
            AccessPaths = null, BindingState = null, ProjectionTemplate = null, ProjectionPrepared = false,
            BindingSensitive = plan.BindingSensitive || query.BindingSensitive };
    }

    private SelectPlan OmitUnusedLeftJoins(SelectPlan plan)
    {
        if (plan.Sources.Length < 2 || plan.Aggregate || plan.OuterAggregates.Length != 0 ||
            plan.Order.Length > 63 || !OptimizationEnabled(TestOptimizations.OmitNoopJoin)) return plan;
        bool left = false;
        foreach (var source in plan.Sources)
        {
            if (source.Join is "RIGHT" or "FULL") return plan;
            left |= source.Join == "LEFT";
        }
        return left && !HasQueryWindows(plan) ? OmitUnusedLeftJoinsCore(plan) : plan;
    }

    private SelectPlan OmitUnusedLeftJoinsCore(SelectPlan plan)
    {
        // where.c/whereOmitNoopJoin walks backwards so removing the last
        // join can make its predecessor unused. A unique equality must use
        // the index's actual collation/affinity and cannot match many NULLs.
        for (int candidate = plan.Sources.Length - 1; candidate > 0; candidate--)
        {
            var source = plan.Sources[candidate];
            if (source.Join != "LEFT" || source.Query is not null || source.CommonTable is not null ||
                source.Resolved is not { View: null, Virtual: null } target) continue;
            bool used = false;
            foreach (var expression in plan.Columns) used |= Uses(expression);
            foreach (var order in plan.Order) used |= Uses(order.Expression);
            if (plan.Where is not null) used |= Uses(plan.Where);
            foreach (var expression in plan.GroupBy) used |= Uses(expression);
            if (plan.Having is not null) used |= Uses(plan.Having);
            for (int i = 0; i < plan.Sources.Length && !used; i++)
            {
                if (i == candidate) continue;
                var other = plan.Sources[i];
                if (other.On is not null) used |= Uses(other.On);
                if (other.TableArguments is not null)
                    foreach (var argument in other.TableArguments) used |= Uses(argument);
                // Correlated derived inputs require a separate dependency
                // proof; keep the join rather than infer liveness by spelling.
                used |= other.Query is { CorrelationDepth: > 0 };
            }
            // An ordered DISTINCT may be lowered to grouping before SQLite's
            // elimination pass. Retain that conservative boundary here too.
            if (used || !(plan.Distinct && plan.Order.Length == 0) && !AtMostOne()) continue;
            var sources = new SelectSource[plan.Sources.Length - 1];
            plan.Sources.AsSpan(0, candidate).CopyTo(sources);
            plan.Sources.AsSpan(candidate + 1).CopyTo(sources.AsSpan(candidate));
            plan = plan with { Sources = sources, AccessPaths = null, BindingState = null,
                ProjectionTemplate = null, ProjectionPrepared = false };

            bool Uses(SqlExpression expression)
            {
                if (expression is NameExpression name) return QuerySource(name, plan) == candidate;
                if (expression is SubqueryExpression or ExistsExpression or InExpression { Query: not null }) return true;
                foreach (var child in QueryChildren(expression)) if (Uses(child)) return true;
                return false;
            }

            bool AtMostOne()
            {
                var constraints = Constraints(plan, candidate, source.On);
                if (!target.Table.WithoutRowid)
                    foreach (var constraint in constraints)
                        if (Single(constraint) && StripCollation(constraint.Key) is NameExpression name &&
                            QuerySource(name, plan) == candidate && IsRowid(target.Table, name.Parts[^1])) return true;
                foreach (var index in target.Schema.Catalog.Indexes.Values)
                    if (!source.NotIndexed && (source.IndexHint is null || SchemaNames.Equal(source.IndexHint, index.Name)) &&
                        index.Unique && index.WhereSql is null && SchemaNames.Equal(index.TableName, target.Table.Name) &&
                        Unique(index.Terms)) return true;
                return target.Table.WithoutRowid && Unique(target.Table.PrimaryKey!.Columns);

                bool Unique(IReadOnlyList<IndexTerm> keys)
                {
                    foreach (var key in keys)
                    {
                        // Expression and partial indexes keep their existing
                        // path until their complete membership proof is shared.
                        if (key.ColumnName is null) return false;
                        var column = target.Table.Columns[target.Table.RequireColumn(key.ColumnName)];
                        bool notNull = column.NotNull || target.Table.WithoutRowid && column.PrimaryKeyPosition > 0;
                        if (keys.Count > 1 && !notNull) return false;
                        bool matched = false;
                        foreach (var constraint in constraints)
                        {
                            if (!Single(constraint) || constraint.ChangesKeyAffinity ||
                                constraint.Collation != key.ResolvedCollation ||
                                !IndexMatches(key, constraint.Key, target, source)) continue;
                            if (constraint.Operator == "IS" && !notNull) continue;
                            matched = true; break;
                        }
                        if (!matched) return false;
                    }
                    return true;
                }

                bool Single(QueryConstraint constraint) => constraint.Operator is "=" or "==" or "IS" &&
                    constraint.Query is null && constraint.Values.Length == 1 &&
                    AvailableThrough(constraint.Values[0], plan, candidate - 1);
            }
        }
        return plan;
    }
}
