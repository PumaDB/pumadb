using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    private static void ValidateCompoundOrderSources(Database db,SqlExpression expression,SqlNameScope? parent,CommonScope? common)
    {
        // selectExpander visits nested FROM and WINDOW sources before
        // resolveOrderByTermToExprList suppresses name-resolution diagnostics.
        // An unmatched compound term must retain those earlier source errors;
        // ordinary compound queries need no additional traversal.
        void Plan(SelectPlan query,CommonScope? context)
        {
            if(query.With.Length!=0)context=new(query.With,context,parent);
            foreach(var term in query.Compounds.Reverse())Plan(term.Query,context);
            _=BindSelectSources(db,query,parent,context);
            foreach(var source in query.Sources)
            {
                if(source.Query is { } nested)Plan(nested,context);
                if(source.On is { } on)Visit(on,context);
            }
            foreach(var column in query.Columns)Visit(column,context);
            foreach(var column in query.GroupBy)Visit(column,context);
            foreach(var order in query.Order)Visit(order.Expression,context);
            if(query.Where is { } where)Visit(where,context);
            if(query.Having is { } having)Visit(having,context);
            if(query.NamedWindows is { } windows)
                foreach(var definition in windows.Values)Window(SqlCompiler.ParseWindow(definition,null,namesOnly:true),context);
        }
        void Window(WindowSpec spec,CommonScope? context)
        {
            foreach(var part in spec.Partition)Visit(part,context);
            foreach(var term in spec.Order)Visit(term.Expression,context);
            if(spec.Start.Offset is { } start)Visit(start,context);
            if(spec.End.Offset is { } end)Visit(end,context);
        }
        void Visit(SqlExpression value,CommonScope? context)
        {
            if(value is SubqueryExpression subquery)
            {
                var tokens=new CommandTokens(subquery.Tokens);
                Plan(subquery.PreparedQuery??SqlCompiler.Select(ref tokens),context);return;
            }
            if(value is ExistsExpression exists)Visit(exists.Query,context);
            if(value is InExpression {Query:{ } included})Visit(included,context);
            foreach(var child in Children(value))Visit(child,context);
            if(value is CallExpression {Window.Count:>0} call)
                Window(call.WindowSpec??SqlCompiler.ParseWindow(call.Window,null,namesOnly:true),context);
        }
        Visit(expression,common);
    }

    private static int BindCompoundOrder(Database db, SqlExpression expression, SelectPlan term, ref SqlNameScope? cachedScope,
        Dictionary<SqlExpression,SqlExpression> foldOrigins)
    {
        // resolve.c/resolveOrderByTermToExprList binds a copy in each arm's
        // source scope before comparing column identities. Text signatures lose
        // qualifiers and cannot recognize INTEGER PRIMARY KEY/rowid aliases.
        // NC_NoSelect prevents an independent scalar SELECT from matching.
        if (HasSelect(expression)) return 0;
        if (cachedScope is null)
        {
            cachedScope = new SqlNameScope();
            foreach (var source in term.Sources) AddSource(db, cachedScope, source);
            if (term.Sources.Any(s => s.Using.Length != 0))
            {
                // Recreate only USING visibility/coalescing. Table arguments,
                // index hints and ON expressions were already bound in the arm.
                var sources = term.Sources.Select(s => s with
                { Natural = false, On = null, TableArguments = null, IndexHint = null }).ToArray();
                _ = BindJoins(db, term with { Sources = sources }, cachedScope);
            }
            int[] aliasColumns=term.SyntaxMetadata?.CompoundAliasOrdinals??[];
            var state=cachedScope.SemanticState??=new();
            state.Aliases=new(aliasColumns.Select(i=>term.Names[i]).ToArray(),aliasColumns.Select(i=>term.Columns[i]).ToArray());
            state.CompoundFoldOrigins=foldOrigins;
        }
        var scope = cachedScope;
        var aliases = scope.SemanticState!.Aliases!;
        SqlExpression bound;
        try
        {
            var copy = Database.MapExpression(expression, n => n with { BoundColumn = null });
            bound = Expression(db, copy, scope, aliases: aliases);
        }
        catch (SqlParseException error) when (error.Code == ResultCode.Error) { return 0; }
        catch (EngineException error) when (error.Code == ResultCode.Error) { return 0; }
        if(foldOrigins.Count!=0)bound=UnfoldCompoundOrder(bound,foldOrigins);
        for (int c = 0; c < term.Columns.Length; c++)
        {
            SqlExpression column = term.Columns[c];
            while (column is CollateExpression collate) column = collate.Operand;
            if(foldOrigins.Count!=0)column=UnfoldCompoundOrder(column,foldOrigins);
            if (!db.SameAggregateExpression(bound, column, term)) continue;
            // ALTER TABLE must retain bindings on the original token-bearing
            // expression, but a failed earlier arm must never mutate it.
            if (db.SchemaNameValidation) _ = Expression(db, expression, scope, aliases: aliases);
            return c + 1;
        }
        return 0;

        static bool HasSelect(SqlExpression value)
        {
            if (value is SubqueryExpression or ExistsExpression or InExpression { Query: not null }) return true;
            foreach (var child in Children(value)) if (HasSelect(child)) return true;
            return false;
        }
    }

    private static SqlExpression UnfoldCompoundOrder(SqlExpression expression,Dictionary<SqlExpression,SqlExpression> origins)
    {
        // SQLite compares the resolved expression tree, not the value of a
        // folded constant. Keep folding in the executable plan; these bounded
        // comparison copies and their reference map die when binding finishes.
        if(origins.TryGetValue(expression,out var original))expression=original;
        SqlExpression Visit(SqlExpression value)=>UnfoldCompoundOrder(value,origins);
        return expression switch
        {
            BinaryExpression b=>b with {Left=Visit(b.Left),Right=Visit(b.Right)},
            UnaryExpression u=>u with {Operand=Visit(u.Operand)},
            CollateExpression c=>c with {Operand=Visit(c.Operand)},
            CastExpression c=>c with {Operand=Visit(c.Operand)},
            BetweenExpression b=>b with {Operand=Visit(b.Operand),Lower=Visit(b.Lower),Upper=Visit(b.Upper)},
            InExpression i=>i with {Operand=Visit(i.Operand),Values=i.Values.Select(Visit).ToArray()},
            CallExpression c=>c with {Arguments=c.Arguments.Select(Visit).ToArray(),Filter=c.Filter is null?null:Visit(c.Filter),
                AggregateOrder=c.AggregateOrder?.Select(o=>o with {Expression=Visit(o.Expression)}).ToArray()},
            RowExpression r=>r with {Values=r.Values.Select(Visit).ToArray()},
            RowValueElementExpression r=>r with {Operand=Visit(r.Operand)},
            LikeExpression l=>l with {Operand=Visit(l.Operand),Pattern=Visit(l.Pattern),Escape=l.Escape is null?null:Visit(l.Escape)},
            CaseExpression c=>c with {Operand=c.Operand is null?null:Visit(c.Operand),Else=c.Else is null?null:Visit(c.Else),
                Arms=c.Arms.Select(a=>new CaseArm(Visit(a.When),Visit(a.Then))).ToArray()},
            _=>expression
        };
    }
}
