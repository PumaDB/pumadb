using PumaDB.Api;
using PumaDB.Schema;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    private static CallExpression BindSchemaFunction(Database db,CallExpression call,SqlNameScope scope,ProjectionAliases? aliases,int depth)
    {
        // resolve.c/IN_RENAME_OBJECT checks column references without requiring
        // functions to exist or their argument/window usage to be executable.
        // These temporary bound trees are never published as executable plans.
        SqlExpression Bind(SqlExpression expression)=>Expression(db,expression,scope,aliases:aliases,depth:depth+1);
        var arguments=Expressions(db,call.Arguments,scope,aliases,depth+1,allowStar:true);
        var result=call with {Arguments=arguments,Filter=call.Filter is null?null:Bind(call.Filter)};
        result.ResolvedFunctionInfo=new SqlFunctionCatalog.Function(arguments.Count,true,false);
        if(call.OrderBy.Count!=0)
        {
            var tokens=new CommandTokens(call.OrderBy);
            do
            {
                _=Bind(tokens.Expression());
                if(!tokens.Take("DESC"))tokens.Take("ASC");
                if(tokens.Take("NULLS") && !tokens.Take("FIRST"))tokens.Expect("LAST");
            }while(tokens.Take(","));
        }
        if(call.IsWindow || call.Window.Count!=0)
            BindSchemaWindow(db,call.Window,scope,aliases,depth);
        return result;
    }

    private static void BindSchemaWindow(Database db,IReadOnlyList<SqlToken> tokens,SqlNameScope scope,ProjectionAliases? aliases,int depth)
    {
        // resolve.c visits all WINDOW definitions during a rename, including
        // unused ones, without enforcing execution-time inheritance rules.
        var window=SqlCompiler.ParseWindow(tokens,null,namesOnly:true);
        foreach(var expression in window.Partition)ValidateDiscardedSchemaNames(db,expression,scope);
        foreach(var term in window.Order)ValidateDiscardedSchemaNames(db,term.Expression,scope);
        if(window.Start.Offset is { } discardedStart)ValidateDiscardedSchemaNames(db,discardedStart,scope);
        if(window.End.Offset is { } discardedEnd)ValidateDiscardedSchemaNames(db,discardedEnd,scope);
        foreach(var expression in window.Partition)_=Expression(db,expression,scope,aliases:aliases,depth:depth+1);
        foreach(var term in window.Order)_=Expression(db,term.Expression,scope,aliases:aliases,depth:depth+1);
        if(window.Start.Offset is { } start)_=Expression(db,start,scope,aliases:aliases,depth:depth+1);
        if(window.End.Offset is { } end)_=Expression(db,end,scope,aliases:aliases,depth:depth+1);
    }

    private static void BindSchemaOrderName(SqlExpression expression,SqlExpression column)
    {
        while(column is CollateExpression collate)column=collate.Operand;
        if(expression is NameExpression name && column is NameExpression original &&
            SchemaNames.Equal(name.Parts[^1],original.Parts[^1]))name.BoundColumn=original.BoundColumn;
    }

    private static void BindSchemaCommonTables(Database db,SelectPlan plan,CommonScope? common)
    {
        foreach(var cte in plan.With)
            if(!cte.Binding && !cte.Bound)_=BindSource(db,new(new(null,cte.Name),cte.Name,"",null),null,common);
    }

    private static void ValidateDiscardedSchemaNames(Database db,SqlExpression expression,SqlNameScope scope)
    {
        // alter.c/renameWalkWith still resolves WITH definitions while
        // unmapping an expression eliminated by IN () or a constant AND.
        // Other names in that discarded expression remain deliberately unbound.
        void Plan(SelectPlan plan,CommonScope? common)
        {
            if(plan.With.Length!=0)common=new(plan.With,common);
            BindSchemaCommonTables(db,plan,common);
            foreach(var source in plan.Sources)
            {if(source.Query is { } query)Plan(query,common);if(source.On is { } on)Visit(on,common);}
            foreach(var column in plan.Columns)Visit(column,common);
            foreach(var column in plan.GroupBy)Visit(column,common);
            foreach(var order in plan.Order)Visit(order.Expression,common);
            if(plan.Where is { } where)Visit(where,common);
            if(plan.Having is { } having)Visit(having,common);
            foreach(var term in plan.Compounds)Plan(term.Query,common);
        }
        void Visit(SqlExpression value,CommonScope? common)
        {
            if(value is SubqueryExpression subquery)
            {var tokens=new CommandTokens(subquery.Tokens);Plan(SqlCompiler.Select(ref tokens),common);return;}
            if(value is ExistsExpression exists)Visit(exists.Query,common);
            if(value is InExpression {Query:{ } query})Visit(query,common);
            if(value is CallExpression {Window.Count:>0} call)
            {
                var window=SqlCompiler.ParseWindow(call.Window,null,namesOnly:true);
                foreach(var item in window.Partition)Visit(item,common);
                foreach(var item in window.Order)Visit(item.Expression,common);
                if(window.Start.Offset is { } start)Visit(start,common);
                if(window.End.Offset is { } end)Visit(end,common);
            }
            foreach(var child in Children(value))Visit(child,common);
        }
        Visit(expression,FindCommonScope(scope));
    }
}
