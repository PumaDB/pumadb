using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal void ValidateCteExpansion(SelectPlan plan)
    {
        if(SchemaNameValidation)return;
        int limit=Limits[LimitCategory.ExpressionDepth];
        if(CountCteExpansion(plan).CheckedCursors>=limit)
            throw new EngineException(ResultCode.Error,"VIEWs and/or subqueries nested too deep");
    }

    internal readonly record struct CteExpansion(int Cursors,int CheckedCursors);
    internal CteExpansion CountCteExpansion(SelectPlan plan)=>new CteCursorBudget(Limits[LimitCategory.ExpressionDepth]).Count(plan);

    // select.c/resolveFromTermToCte limits the logical cursor expansion, not
    // just lexical nesting. Managed CTEs bind once; compute the equivalent
    // bound over their graph without creating exponentially many copies.
    // Keep each bound definition's count on its existing owner. This avoids
    // per-prepare dictionaries and repeated walks of already-bound CTEs.
    // Counts saturate at the limit and are rebuilt with the prepared plan.
    private readonly struct CteCursorBudget(int limit)
    {
        private int Add(int left,int right)=>(int)Math.Min(limit,(long)left+right);
        private CteExpansion Append(CteExpansion left,CteExpansion right)=>new(Add(left.Cursors,right.Cursors),
            Math.Max(left.CheckedCursors,right.CheckedCursors<0?-1:Add(left.Cursors,right.CheckedCursors)));

        internal CteExpansion Count(SelectPlan plan)
        {
            if(!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new EngineException(ResultCode.Error,"VIEWs and/or subqueries nested too deep");
            var result=new CteExpansion(0,-1);
            // Native walkers visit the rightmost compound first.
            for(int i=plan.Compounds.Length-1;i>=0;i--)result=Append(result,Count(plan.Compounds[i].Query));
            int cursors=0;
            foreach(var source in plan.Sources)
                if(source.CommonTable is not {Binding:true})cursors++;
            var current=new CteExpansion(Math.Min(limit,cursors),-1);
            foreach(var source in plan.Sources)
            {
                if(source.CommonTable is { } cte)
                {
                    if(cte.Binding)continue;
                    if(cte.Synthetic)
                    {
                        // Shared view storage is an execution choice, not a
                        // native WITH expansion boundary.
                        current=Append(current,Count(cte.Query));continue;
                    }
                    // Recursive references share one preassigned cursor.
                    if(cte.Recursive)current=current with {Cursors=Add(current.Cursors,1)};
                    current=current with {CheckedCursors=current.Cursors};
                    current=Append(current,cte.Expansion.Cursors>=0?cte.Expansion:Count(cte.Query));
                }
                else if(source.Query is { } query)current=Append(current,Count(query));
                if(source.TableArguments is { } arguments)
                    foreach(var argument in arguments)current=Append(current,Expression(argument));
            }
            foreach(var expression in plan.Columns)current=Append(current,Expression(expression));
            foreach(var expression in plan.GroupBy)current=Append(current,Expression(expression));
            foreach(var order in plan.Order)current=Append(current,Expression(order.Expression));
            if(plan.Where is { } where)current=Append(current,Expression(where));
            if(plan.Having is { } having)current=Append(current,Expression(having));
            foreach(var source in plan.Sources)if(source.On is { } on)current=Append(current,Expression(on));
            if(plan.Limit is { } bound)current=Append(current,Expression(bound));
            if(plan.Offset is { } offset)current=Append(current,Expression(offset));
            if(plan.Values is { } rows)
                for(int i=1;i<rows.Length;i++)foreach(var expression in rows[i])current=Append(current,Expression(expression));
            return Append(result,current);
        }

        private CteExpansion Expression(SqlExpression expression)
        {
            if(expression is SubqueryExpression {PreparedQuery:{ } query})return Count(query);
            var result=new CteExpansion(0,-1);
            if(expression is ExistsExpression exists)result=Append(result,Expression(exists.Query));
            if(expression is InExpression {Query:{ } included})result=Append(result,Expression(included));
            foreach(var child in SqlSemanticValidator.Children(expression))result=Append(result,Expression(child));
            if(expression is CallExpression call)
            {
                if(call.AggregateOrder is { } order)foreach(var term in order)result=Append(result,Expression(term.Expression));
                if(call.WindowSpec is { } window)
                {
                    foreach(var term in window.Partition)result=Append(result,Expression(term));
                    foreach(var term in window.Order)result=Append(result,Expression(term.Expression));
                }
            }
            return result;
        }
    }

    internal void ValidateViewExpansion(SelectPlan plan)
    {
        if (_resolvingViews.Count != 0 || SchemaNameValidation) return;
        bool views = false;
        foreach (var schema in Schemas.Values)
            if (schema.Catalog is { Views.Count: > 0 }) { views = true; break; }
        if (views) new ViewReferenceBudget(this).Validate(plan);
    }

    // select.c checks Table.nTabRef during expansion. Compute the same bound
    // over the definition graph before allocating an exponentially large tree.
    // Only reference counts are memoized: volatile expressions, binding scopes
    // and executable view plans must keep their separate owners.
    private sealed class ViewReferenceBudget(Database db)
    {
        private readonly Dictionary<ViewDefinition, Dictionary<object, int>> _memo = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<ViewDefinition> _active = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<CommonTable> _common = [];

        internal void Validate(SelectPlan plan)
            => Visit(plan, db._viewSchema ?? db.TriggerSchema, null, new(ReferenceEqualityComparer.Instance));

        private void Visit(SelectPlan plan, string? schema, SqlSemanticValidator.CommonScope? scope, Dictionary<object, int> counts)
        {
            if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
                throw new EngineException(ResultCode.Error, "view resolution stack limit reached");
            if (plan.With.Length != 0) scope = new(plan.With, scope);
            foreach (var source in plan.Sources)
            {
                if (source.Query is { } query) Visit(query, schema, scope, counts);
                else if (source.Name.Schema is null && scope?.Find(source.Name.Name, out _) is { } common)
                {
                    // Managed CTEs bind once, including recursive self references.
                    if (_common.Add(common))
                    {
                        scope.Find(source.Name.Name, out var owner);
                        Visit(common.Query, schema, owner, counts);
                    }
                }
                else if (Find(source.Name, schema) is { } found)
                {
                    Add(counts, found.Definition, 1);
                    if (found.Definition is ViewDefinition view && !_active.Contains(view))
                    {
                        if (!_memo.TryGetValue(view, out var references))
                        {
                            _active.Add(view);
                            references = new(ReferenceEqualityComparer.Instance);
                            var parsed = SqlParser.ParseForExecution(view.SelectSql, db.Limits);
                            var tokens = new CommandTokens(parsed.Tokens);
                            Visit(SqlCompiler.Select(ref tokens, view.SelectSql), found.Schema, null, references);
                            _active.Remove(view);
                            _memo.Add(view, references);
                        }
                        foreach (var reference in references) Add(counts, reference.Key, reference.Value);
                    }
                }
                if (source.TableArguments is { } arguments)
                    foreach (var argument in arguments) Expression(argument, schema, scope, counts);
            }
            foreach (var expression in QueryExpressions(plan)) Expression(expression, schema, scope, counts);
            if (plan.Limit is { } limit) Expression(limit, schema, scope, counts);
            if (plan.Offset is { } offset) Expression(offset, schema, scope, counts);
            if (plan.Values is { } rows)
                for (int i = 1; i < rows.Length; i++)
                    foreach (var expression in rows[i]) Expression(expression, schema, scope, counts);
            foreach (var compound in plan.Compounds) Visit(compound.Query, schema, scope, counts);
        }

        private void Expression(SqlExpression expression, string? schema, SqlSemanticValidator.CommonScope? scope, Dictionary<object, int> counts)
        {
            if (expression is SubqueryExpression subquery)
            {
                var tokens = new CommandTokens(subquery.Tokens);
                Visit(SqlCompiler.Select(ref tokens), schema, scope, counts);
                return;
            }
            if (expression is ExistsExpression exists) Expression(exists.Query, schema, scope, counts);
            if (expression is InExpression { Query: { } query }) Expression(query, schema, scope, counts);
            foreach (var child in QueryChildren(expression)) Expression(child, schema, scope, counts);
        }

        private (string Schema, object Definition)? Find(QualifiedName name, string? context)
        {
            string? selected = name.Schema ?? (context == "temp" ? null : context);
            if (selected is not null)
                return db.Schemas.TryGetValue(selected, out var schema) ? InSchema(schema, name.Name) : null;
            if (db.Schemas.TryGetValue("temp", out var temp) && InSchema(temp, name.Name) is { } temporary) return temporary;
            if (InSchema(db._main, name.Name) is { } main) return main;
            foreach (var schema in db.Schemas.Values)
                if (schema.Name is not ("main" or "temp") && InSchema(schema, name.Name) is { } attached) return attached;
            return null;
        }

        private static (string Schema, object Definition)? InSchema(DatabaseSchema schema, string name)
        {
            if (schema.Catalog.VirtualTables.ContainsKey(name)) return null;
            if (schema.Catalog.Tables.TryGetValue(name, out var table)) return (schema.Name, table);
            if (schema.Catalog.Views.TryGetValue(name, out var view)) return (schema.Name, view);
            return null;
        }

        private static void Add(Dictionary<object, int> counts, object definition, int amount)
        {
            counts.TryGetValue(definition, out int previous);
            int next = previous + amount;
            // One of the 65,535 references belongs to the schema itself.
            if (next >= 65535)
            {
                string name = definition is ViewDefinition view ? view.Name : ((TableDefinition)definition).Name;
                throw new EngineException(ResultCode.Error, $"too many references to \"{name}\": max 65535");
            }
            counts[definition] = next;
        }
    }
}
