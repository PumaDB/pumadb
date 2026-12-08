using System.Runtime.CompilerServices;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;

namespace PumaDB.Vm;

internal sealed record WindowBoundary(int Direction, SqlExpression? Offset = null);
internal sealed record WindowSpec(SqlExpression[] Partition, OrderTerm[] Order, string Frame,
    WindowBoundary Start, WindowBoundary End, string Exclude, bool ExplicitFrame = false, bool ExplicitExclude = false);

internal static partial class SqlCompiler
{
    private static Dictionary<string,IReadOnlyList<SqlToken>> WindowDefinitions(ref CommandTokens p)
    {
        var definitions=new Dictionary<string,IReadOnlyList<SqlToken>>(SchemaNames.Comparer);
        do
        {
            string name=p.Identifier(); p.Expect("AS"); p.Expect("(");
            int start=p.Position,depth=1;
            while(!p.End && depth!=0)
            { if(p.Is("(")) depth++; if(p.Is(")")) depth--; if(depth!=0) p.Position++; }
            if(depth!=0) throw p.Error("unterminated window definition");
            var tokens=p.Tokens.Skip(start).Take(p.Position-start).ToArray(); p.Expect(")");
            definitions.TryAdd(name,tokens); // SQLite uses the first same-name definition.
        } while(p.Take(","));
        return definitions;
    }

    internal static WindowSpec ParseWindow(IReadOnlyList<SqlToken> tokens,
        IReadOnlyDictionary<string,IReadOnlyList<SqlToken>>? names, HashSet<string>? visiting=null, bool direct=false,bool namesOnly=false)
    {
        var p=new CommandTokens(tokens); WindowSpec? inherited=null;string? inheritedName=null;
        if(!p.End && !p.Is("PARTITION") && !p.Is("ORDER") && !p.Is("ROWS") && !p.Is("RANGE") && !p.Is("GROUPS"))
        {
            string name=p.Identifier();
            inheritedName=name;
            if(!namesOnly)
            {
            visiting??=new(SchemaNames.Comparer);
            if(names is null || !names.TryGetValue(name,out var definition) || !visiting.Add(name)) throw p.Error("no such window: "+name);
            inherited=ParseWindow(definition,names,visiting); visiting.Remove(name);
            if(direct && p.End) return inherited;
            if(inherited.ExplicitFrame) throw p.Error("cannot override frame specification of window: "+name);
            }
        }
        SqlExpression[] partition=[]; OrderTerm[] order=[];
        if(p.Take("PARTITION")) { p.Expect("BY"); partition=Expressions(ref p); }
        if(p.Take("ORDER")) order=OrderBy(ref p);
        string frame="RANGE",exclude="NO OTHERS"; bool explicitFrame=false,explicitExclude=false;
        WindowBoundary start=new(-2),end=new(0);
        if(p.Is("ROWS") || p.Is("RANGE") || p.Is("GROUPS"))
        {
            explicitFrame=true; frame=p.Identifier().ToUpperInvariant();
            if(p.Take("BETWEEN")) {start=Boundary(ref p);p.Expect("AND");end=Boundary(ref p);} else start=Boundary(ref p);
            if(!namesOnly && (start.Direction==2 || end.Direction==-2 || start.Direction>end.Direction)) throw p.Error("unsupported frame specification");
            if(p.Take("EXCLUDE"))
            {
                explicitExclude=true;
                if(p.Take("NO")) {p.Expect("OTHERS");exclude="NO OTHERS";}
                else if(p.Take("CURRENT")) {p.Expect("ROW");exclude="CURRENT ROW";}
                else if(p.Take("GROUP")) exclude="GROUP";
                else {p.Expect("TIES");exclude="TIES";}
            }
        }
        if(!p.End) throw p.Error("invalid window definition");
        if(inherited is not null)
        {
            if(partition.Length!=0) throw p.Error("cannot override PARTITION clause of window: "+inheritedName);
            if(inherited.Order.Length!=0 && order.Length!=0) throw p.Error("cannot override ORDER BY clause of window: "+inheritedName);
            partition=inherited.Partition; if(order.Length==0) order=inherited.Order;
        }
        if(!namesOnly && frame=="RANGE" && (start.Offset is not null || end.Offset is not null) && order.Length!=1)
            throw p.Error("RANGE with offset PRECEDING/FOLLOWING requires one ORDER BY expression");
        return new(partition,order,frame,start,end,exclude,explicitFrame,explicitExclude);
    }
    private static WindowBoundary Boundary(ref CommandTokens p)
    {
        if(p.Take("UNBOUNDED")) { if(p.Take("PRECEDING")) return new(-2); p.Expect("FOLLOWING"); return new(2); }
        if(p.Take("CURRENT")) {p.Expect("ROW");return new(0);}
        SqlExpression offset=p.Expression(); if(p.Take("PRECEDING")) return new(-1,offset); p.Expect("FOLLOWING");return new(1,offset);
    }
}

internal static partial class SqlSemanticValidator
{
    private static SelectPlan ValidateQueryFunctions(Database db,SelectPlan plan,bool schemaNames=false)
    {
        if(schemaNames)return plan;
        if(!plan.OnlyScalarValues)
        {
            foreach(var column in plan.Columns)ValidateRowValue(column);
            foreach(var order in plan.Order)ValidateRowValue(order.Expression);
            foreach(var group in plan.GroupBy)ValidateRowValue(group);
            foreach(var source in plan.Sources)if(source.On is not null)ValidateRowValue(source.On);
            if(plan.Where is not null)
            {
                var where=ValidatePredicateRowValue(plan.Where);
                if(!ReferenceEquals(where,plan.Where))plan=plan with {Where=where};
            }
            if(plan.Having is not null)ValidateRowValue(plan.Having);
        }
        bool aggregate=plan.GroupBy.Length!=0 || plan.OuterAggregates.Length!=0 || !plan.OnlyScalarFunctions && plan.ContainsFunctions && plan.Columns.Any(Database.IsAggregate);
        plan.Aggregate=aggregate;
        if(plan.Having is not null && !aggregate)throw new EngineException(ResultCode.Error,"HAVING clause on a non-aggregate query");
        if(!plan.ContainsFunctions || plan.OnlyScalarFunctions) return plan;
        void Visit(SqlExpression e,bool aggregates,bool windows,bool unownedAggregate=false)
        {
            if(e is CallExpression call)
            {
                bool window=call.IsWindow || call.Window.Count!=0;
                bool aggregate=!window && call.AggregateOwnerDepth==0 && call.FunctionInfo is {Scalar:false};
                // resolve.c permits ORDER BY aggregates before expr.c rejects
                // an aggregate with no owning group. WHERE in an aggregate
                // query reaches the same code-generation diagnostic; an
                // ordinary forbidden/nested call is a resolution error.
                if(window && !windows || aggregate && !aggregates)
                    throw new EngineException(ResultCode.Error,aggregate && unownedAggregate
                        ? "misuse of aggregate: "+call.Name+"()"
                        : "misuse of "+(window?"window":"aggregate")+" function "+call.Name+"()");
                foreach(var argument in call.Arguments) Visit(argument,window || aggregates && !aggregate,windows && !window && !aggregate,unownedAggregate && !aggregate);
                if(call.Filter is not null) Visit(call.Filter,false,false);
                if(call.AggregateOrder is not null)foreach(var order in call.AggregateOrder) Visit(order.Expression,false,false);
                if(call.WindowSpec is { } spec)
                {foreach(var part in spec.Partition)Visit(part,true,false);foreach(var order in spec.Order)Visit(order.Expression,true,false);}
                return;
            }
            foreach(var child in Children(e))Visit(child,aggregates,windows,unownedAggregate);
        }
        foreach(var column in plan.Columns)Visit(column,true,true);
        foreach(var order in plan.Order)Visit(order.Expression,aggregate,true,true);
        foreach(var group in plan.GroupBy)Visit(group,false,false);
        foreach(var source in plan.Sources)if(source.On is not null)Visit(source.On,false,false,aggregate);
        if(plan.Where is not null)Visit(plan.Where,false,false,aggregate);
        if(plan.Having is not null)Visit(plan.Having,true,false);
        if(plan.OuterAggregates.Length!=0)db.ValidateWindowAggregateInputs(plan);
        return plan;
    }
    private static bool WindowOnly(string name) => name.ToLowerInvariant() is "row_number" or "rank" or "dense_rank" or "percent_rank" or "cume_dist" or "ntile" or "lag" or "lead" or "first_value" or "last_value" or "nth_value";
    private static CallExpression BindFunctionClauses(Database db, CallExpression call, SqlNameScope scope, int depth,SqlFunctionCatalog.Function? definition)
    {
        bool window=call.IsWindow || call.Window.Count!=0, only=call.Function is null && WindowOnly(call.Name);
        if(window && call.Function is {Window:false})throw new EngineException(ResultCode.Error,call.Name+"() may not be used as a window function");
        int arity=call.Arguments.Count;
        bool scalar=call.VirtualFunction is not null || definition?.Scalar==true;
        if(window && scalar)throw new EngineException(ResultCode.Error,call.Name+"() may not be used as a window function");
        if(only && !window) throw new EngineException(ResultCode.Error,"misuse of window function "+call.Name+"()");
        if(scalar && call.OrderBy.Count!=0)throw new EngineException(ResultCode.Error,"ORDER BY may not be used with non-aggregate "+call.Name+"()");
        if(scalar && call.Filter is not null)throw new EngineException(ResultCode.Error,"FILTER may not be used with non-aggregate "+call.Name+"()");
        if(scalar && (window || call.Distinct)) throw new EngineException(ResultCode.Error,"misuse of aggregate: "+call.Name+"()");
        if(call.Distinct && (window || arity!=1)) throw new EngineException(ResultCode.Error,window?"DISTINCT is not supported for window functions":"DISTINCT aggregates must have exactly one argument");
        if(only && call.Filter is not null) throw new EngineException(ResultCode.Error,"FILTER clause may only be used with aggregate window functions");
        if(window && call.OrderBy.Count!=0) throw new EngineException(ResultCode.Error,"ORDER BY may not be used with non-aggregate "+call.Name+"()");
        OrderTerm[]? order=null;
        if(call.OrderBy.Count!=0)
        {
            var p=new CommandTokens(call.OrderBy); var list=new List<OrderTerm>();
            do
            {
                var e=Expression(db,p.Expression(),scope,depth:depth+1); bool descending=p.Take("DESC"); if(!descending) p.Take("ASC");
                bool? first=null; if(p.Take("NULLS")) {if(p.Take("FIRST")) first=true; else {p.Expect("LAST");first=false;}}
                list.Add(new(e,descending,first));
                // expr.c sqlite3ExprAddFunctionOrderBy uses the connection's
                // column limit for the aggregate's own ordering list too.
                if(arity!=0 && list.Count>db.Limits[LimitCategory.Column])
                    throw new EngineException(ResultCode.Error,"too many terms in ORDER BY clause");
            }while(p.Take(","));
            if(!p.End) throw p.Error("invalid aggregate ORDER BY"); order=list.ToArray();
        }
        if(!window && !scalar)
        {
            static CallExpression? Nested(SqlExpression expression)
            {
                // Correlated aggregates are checked after the enclosing call's
                // owner is known, by BindAggregateOwnerCore. A different lexical
                // SELECT is not evidence that both calls own this local group.
                if(expression is CallExpression nested && !nested.IsWindow && nested.AggregateOwnerDepth==0 && nested.FunctionInfo is {Scalar:false})return nested;
                foreach(var child in Children(expression))if(Nested(child) is { } found)return found;
                return null;
            }
            foreach(var argument in call.Arguments)
                if(Nested(argument) is { } nested)throw new EngineException(ResultCode.Error,"misuse of aggregate function "+nested.Name+"()");
        }
        if(!window) return order is null ? call : call with {AggregateOrder=order};
        return BindWindow(db,call,scope,depth);
    }
    // Captures for window expression lists belong only to window calls.
    private static CallExpression BindWindow(Database db,CallExpression call,SqlNameScope scope,int depth)
    {
        var names=scope.SemanticState?.Windows;
        var spec=SqlCompiler.ParseWindow(call.Window,names,direct:call.NamedWindowReference);
        var prepared=spec with
        {
            Partition=spec.Partition.Select(e=>Expression(db,e,scope,depth:depth+1)).ToArray(),
            Order=spec.Order.Select(o=>o with {Expression=Expression(db,o.Expression,scope,depth:depth+1)}).ToArray(),
            Start=spec.Start with {Offset=FrameOffset(spec.Start.Offset)},
            End=spec.End with {Offset=FrameOffset(spec.End.Offset)}
        };
        return call with {IsWindow=true,WindowSpec=prepared};

        SqlExpression? FrameOffset(SqlExpression? offset)
        {
            if(offset is null)return null;
            // window.c/sqlite3WindowOffsetExpr replaces nonconstants with
            // NULL before name resolution. The executing frame reports the
            // correct starting/ending offset error only if it needs the frame.
            if(!Constant(offset))return new LiteralExpression(PumaDB.Values.SqlValue.Null);
            return Expression(db,offset,new SqlNameScope(),depth:depth+1);
        }
        static bool Constant(SqlExpression expression)
        {
            if(expression is NameExpression n)return n.Parts.Count==1 &&
                (SchemaNames.Equal(n.Parts[0],"TRUE") || SchemaNames.Equal(n.Parts[0],"FALSE"));
            if(expression is CallExpression or SubqueryExpression or ExistsExpression or InExpression {Query:not null} or RaiseExpression)return false;
            foreach(var child in Children(expression))if(!Constant(child))return false;
            return true;
        }
    }
}
