using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // insert.c can omit a statement journal for one table write whose SQL
    // constraints have all run before storage changes. This fact must not
    // depend on whether its VALUES expressions use the register fast path.
    // Keep the general undo path for indexes, triggers and deferred work.
    internal bool SingleTableInsertWithoutUndo(InsertCommand command)
    {
        if (command.Binding is not { } binding || command.Upsert is not null || command.Returning.Length != 0 ||
            !(command.DefaultValues || command.Rows is { Count: 1 })) return false;
        var target = binding.Target;
        var table = target.Table;
        if (target.View is not null || target.Virtual is not null || table.RootPage == 1 || table.WithoutRowid ||
            table.AutoIncrement || table.ForeignKeys.Count != 0 || command.Conflict == ConflictAction.Replace ||
            table.PrimaryKey?.Conflict == ConflictAction.Replace || InsertNeedsBuffer(target)) return false;
        foreach (var index in target.Schema.Catalog.Indexes.Values)
            if (SchemaNames.Equal(index.TableName, table.Name)) return false;
        return true;
    }

    // insert.c uses a SELECT coroutine directly unless readsTable() finds
    // the destination or row triggers may change the input while writing.
    // Bind that decision with the existing statement, so schema/trigger
    // invalidation rechecks it before the next execution.
    private bool InsertNeedsBuffer(ResolvedTable target)
    {
        for (int timing = 0; timing < 3; timing++)
            if (BoundTriggers(target, TriggerEvent.Insert, (TriggerTiming)timing).Length != 0) return true;
        return false;
    }

    private bool InsertReadsTarget(SelectPlan query, ResolvedTable target, SmallReferenceSet<SelectPlan> visited)
    {
        if (!visited.Add(query)) return false;
        foreach (var source in query.Sources)
        {
            if (source.Query is { } child)
            { if (InsertReadsTarget(child, target, visited)) return true; }
            else if (source.CommonTable is { } common)
            { if (InsertReadsTarget(common.Query, target, visited)) return true; }
            else
            {
                var resolved = source.Resolved ?? ResolveTable(source.Name);
                if (resolved.Schema == target.Schema && resolved.Table == target.Table) return true;
                // Validated views normally expose their bound query above.
                // Retain buffering for an unresolved legacy view path.
                if (resolved.View is not null) return true;
            }
            if (source.TableArguments is { } arguments)
                foreach (var argument in arguments) if (ExpressionReadsTarget(argument)) return true;
        }
        foreach (var term in query.Compounds)
            if (InsertReadsTarget(term.Query, target, visited)) return true;
        foreach (var expression in QueryExpressions(query)) if (ExpressionReadsTarget(expression)) return true;
        if (query.Limit is { } limit && ExpressionReadsTarget(limit) ||
            query.Offset is { } offset && ExpressionReadsTarget(offset)) return true;
        if (query.Values is { } rows)
            foreach (var row in rows) foreach (var expression in row) if (ExpressionReadsTarget(expression)) return true;
        foreach (var aggregate in query.OuterAggregates) if (ExpressionReadsTarget(aggregate)) return true;
        return false;

        bool ExpressionReadsTarget(SqlExpression expression)
        {
            if (expression is SubqueryExpression subquery)
                return !SqlSemanticValidator.TryGetQuery(subquery, out var selected) || InsertReadsTarget(selected!, target, visited);
            if (expression is ExistsExpression exists && ExpressionReadsTarget(exists.Query) ||
                expression is InExpression { Query: { } included } && ExpressionReadsTarget(included)) return true;
            foreach (var child in QueryChildren(expression)) if (ExpressionReadsTarget(child)) return true;
            return false;
        }
    }

    private IEnumerable<SqlValue[]> BufferedInsertRows(SelectPlan plan, SqlValue[] bindings)
    {
        using var rows = new EphemeralRowStore(QueryMemoryBytes, Options.Vfs);
        try
        {
            foreach (var row in QueryIterator(plan, bindings)) rows.Add(row);
            foreach (var row in rows) yield return row;
        }
        finally { Count(StatementStatus.SpillBytes, rows.SpillBytes); }
    }
}
