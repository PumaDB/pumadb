using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal static partial class SqlSemanticValidator
{
    private static void RebaseAggregateAlias(SqlExpression expression,SqlNameScope origin,int distance)
    {
        // resolve.c/resolveAlias increments aggregate depth in the copied
        // expression. MapExpression owns these copies; the original result
        // expression and its prepared aggregate registers remain unchanged.
        if(expression is CallExpression {IsWindow:false,Window.Count:0,FunctionInfo.Scalar:false} call)
        {
            var owner=origin;for(int i=0;i<call.AggregateOwnerDepth;i++)owner=owner.Parent!;
            if(!owner.AllowsOuterAggregate)throw new EngineException(ResultCode.Error,"misuse of aggregate: "+call.Name+"()");
            call.AggregateOwnerDepth+=distance;
            (owner.OwnedAggregates??=[]).Add(call);owner.HasFunctions=true;
        }
        foreach(var child in Children(expression))RebaseAggregateAlias(child,origin,distance);
        if(expression is CallExpression {AggregateOrder:{ } order})
            foreach(var term in order)RebaseAggregateAlias(term.Expression,origin,distance);
    }
    private static SqlExpression BindRestricted(Database db,SqlExpression expression,SqlNameScope scope,ProjectionAliases? aliases)
    {
        bool prior=scope.AllowsOuterAggregate;scope.AllowsOuterAggregate=false;
        try{return Expression(db,expression,scope,aliases:aliases);}finally{scope.AllowsOuterAggregate=prior;}
    }
    private static CallExpression BindAggregateOwner(Database db,CallExpression call,SqlNameScope scope,SqlFunctionCatalog.Function? definition)
    {
        if(call.IsWindow || definition is not {Scalar:false})return call;
        return BindAggregateOwnerCore(db,call,scope);
    }
    private static CallExpression BindAggregateOwnerCore(Database db,CallExpression call,SqlNameScope scope)
    {
        // resolve.c associates an aggregate with the nearest name context
        // referenced by its arguments. An inner SELECT can therefore add an
        // aggregate to its parent without becoming an aggregate query itself.
        int owner=int.MaxValue;
        void QueryReferences(SelectPlan query,SqlNameScope parent,int nestedDepth)
        {
            var local=new SqlNameScope(parent);foreach(var source in query.Sources)AddSource(db,local,source);
            foreach(var expression in query.Columns)References(expression,local,nestedDepth);
            if(query.Where is not null)References(query.Where,local,nestedDepth);
            if(query.Having is not null)References(query.Having,local,nestedDepth);
            foreach(var expression in query.GroupBy)References(expression,local,nestedDepth);
            foreach(var order in query.Order)References(order.Expression,local,nestedDepth);
            foreach(var source in query.Sources){if(source.On is not null)References(source.On,local,nestedDepth);if(source.Query is not null)QueryReferences(source.Query,parent,nestedDepth);}
            foreach(var term in query.Compounds)QueryReferences(term.Query,parent,nestedDepth);
        }
        void References(SqlExpression expression,SqlNameScope context,int nestedDepth=0)
        {
            if(owner==0)return;
            if(expression is NameExpression name)
            {
                if(name.Parts[^1]=="*"){if(nestedDepth==0)owner=0;return;}
                if(context.TryResolve(name,out var resolved) && resolved.CorrelationDepth>=nestedDepth)owner=Math.Min(owner,resolved.CorrelationDepth-nestedDepth);
            }
            if(expression is SubqueryExpression subquery && TryGetQuery(subquery,out var query)){QueryReferences(query!,context,nestedDepth+1);return;}
            if(expression is ExistsExpression exists)References(exists.Query,context,nestedDepth);
            if(expression is InExpression {Query:{ } included})References(included,context,nestedDepth);
            if(owner==0)return;
            foreach(var child in Children(expression))References(child,context,nestedDepth);
        }
        foreach(var argument in call.Arguments)References(argument,scope);
        if(call.Filter is not null)References(call.Filter,scope);
        if(call.AggregateOrder is not null)foreach(var order in call.AggregateOrder)References(order.Expression,scope);
        if(owner is 0 or int.MaxValue)return call;
        var target=scope;for(int i=0;i<owner;i++)target=target.Parent!;
        if(!target.AllowsOuterAggregate)throw new EngineException(ResultCode.Error,"misuse of aggregate: "+call.Name+"()");
        CallExpression? Nested(SqlExpression e)
        {
            if(e is CallExpression c && !c.IsWindow && c.AggregateOwnerDepth==owner && c.FunctionInfo is {Scalar:false})return c;
            foreach(var child in Children(e))if(Nested(child) is { } found)return found;
            return null;
        }
        foreach(var argument in call.Arguments)
            if(Nested(argument) is { } nested)throw new EngineException(ResultCode.Error,"misuse of aggregate: "+nested.Name+"()");
        var bound=call with {AggregateOwnerDepth=owner};(target.OwnedAggregates??=[]).Add(bound);target.HasFunctions=true;return bound;
    }
}
