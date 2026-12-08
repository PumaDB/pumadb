using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private bool LocalPushdownPredicate(SqlExpression expression,SelectPlan plan,int source)
    {
        // select.c permits "column IN table/view/CTE". Retain the outer
        // restriction and share the resolved RHS, but only duplicate a pure,
        // uncorrelated source. Application/virtual callbacks keep their
        // original evaluation count and materialization boundaries.
        if(expression is InExpression {Negated:false,Operand:NameExpression,Query:{ } query} membership)
            return LocalExpression(membership.Operand,plan,source) &&
                SqlSemanticValidator.TryGetQuery(query,out var included) && PureMembershipQuery(included!);
        return LocalExpression(expression,plan,source) && !UnsafeRewrite(expression);
    }
    private static bool PureMembershipQuery(SelectPlan plan,int depth=0)
    {
        if(depth>32 || plan.CorrelationDepth!=0 || plan.Aggregate || plan.Distinct || plan.GroupBy.Length!=0 ||
            plan.Having is not null || plan.Limit is not null || plan.Offset is not null || plan.Order.Length!=0 ||
            plan.With.Length!=0 || plan.Compounds.Length!=0 || plan.Sources.Length>1 || HasQueryWindows(plan))return false;
        foreach(var expression in QueryExpressions(plan))if(!BlockPure(expression))return false;
        if(plan.Values is { } values)foreach(var row in values)foreach(var expression in row)if(!BlockPure(expression))return false;
        foreach(var source in plan.Sources)
        {
            if(source.On is not null)return false;
            if(source.Query is { } query){if(!PureMembershipQuery(query,depth+1))return false;}
            else if(source.CommonTable is { } common){if(common.Recursive || !PureMembershipQuery(common.Query,depth+1))return false;}
            else if(source.Resolved is not {Virtual:null,View:null})return false;
        }
        return true;
    }

    // select.c pushDownWhereTerms: retain the outer residual and duplicate a
    // safe predicate into every compound arm. ResultTable retains the original
    // declared names/affinities; only UNION ALL permits dead projection slots.
    private bool TryPushCompound(SelectPlan outer,int ordinal,SelectSource source,SelectPlan query,SqlExpression[] predicates,out SelectPlan result)
    {
        result=query;
        int width=source.ResultTable!.Columns.Count;
        bool Eligible(SelectPlan leg)=>leg.Columns.Length==width && leg.Sources.Length!=0 &&
            Array.TrueForAll(leg.Sources,s=>s.Query is null && s.CommonTable is null && s.Resolved is {View:null} &&
                s.Join is "INNER" or "COMMA" or "CROSS" or "LEFT" && (s.On is null || BlockPure(s.On)) &&
                (s.TableArguments is null || Array.TrueForAll(s.TableArguments,BlockPure))) &&
            !leg.Aggregate && !leg.Distinct && leg.Order.Length==0 && leg.GroupBy.Length==0 && leg.Having is null &&
            leg.Limit is null && leg.Offset is null && leg.Values is null && leg.With.Length==0 && !leg.NestedFrom &&
            !HasQueryWindows(leg) && Array.TrueForAll(leg.Columns,BlockPure) && (leg.Where is null || BlockPure(leg.Where));
        if(!Eligible(query))return false;
        bool unionAll=true;
        foreach(var compound in query.Compounds)
        {
            if(compound.Operator is not ("UNION ALL" or "UNION" or "INTERSECT" or "EXCEPT") || compound.Query.Compounds.Length!=0 || !Eligible(compound.Query))return false;
            unionAll&=compound.Operator=="UNION ALL";
        }
        if(!unionAll)
        {
            // select.c pushDownWhereTerms restriction (8): comparison against
            // one representative is safe only when every set key is BINARY.
            // Keep every output column: a dead outer slot still distinguishes
            // inner UNION/INTERSECT/EXCEPT rows.
            bool Binary(SelectPlan leg)=>Array.TrueForAll(leg.Columns,
                expression=>ExpressionRuntime.CollationOf(expression,QueryMetadata(leg))==BuiltinCollation.Binary);
            if(!Binary(query) || Array.Exists(query.Compounds,c=>!Binary(c.Query)))return false;
        }
        foreach(var predicate in predicates)if(!BlockPure(predicate) && predicate is not InExpression {Query:not null})return false;
        // Only columns used by a pushed comparison need matching affinity and
        // collation. An unrelated literal projection must not disable a key
        // search in every arm (pushdown.test 3.6). Keep incompatible terms in
        // the outer residual rather than changing their comparison rules.
        var metadata=QueryMetadata(query);
        bool Compatible(SqlExpression expression)
        {
            if(expression is NameExpression name)
            {
                int column=source.ResultTable.FindColumn(name.Parts[^1]);if(column<0)return false;
                foreach(var term in query.Compounds)
                {
                    var other=QueryMetadata(term.Query);
                    if(ExpressionRuntime.AffinityOf(query.Columns[column],metadata)!=ExpressionRuntime.AffinityOf(term.Query.Columns[column],other) ||
                        ExpressionRuntime.CollationOf(query.Columns[column],metadata)!=ExpressionRuntime.CollationOf(term.Query.Columns[column],other))return false;
                }
            }
            foreach(var child in QueryChildren(expression))if(!Compatible(child))return false;
            return true;
        }
        if(!Array.TrueForAll(predicates,Compatible))predicates=predicates.Where(Compatible).ToArray();
        bool scalarPredicates=Array.TrueForAll(predicates,static e=>!HasSubquery(e));
        var demand=new bool[width];bool all=false;
        void Visit(SqlExpression expression)
        {
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null}){all=true;return;}
            if(expression is NameExpression name && QuerySource(name,outer)==ordinal)
            {int column=source.ResultTable.FindColumn(name.Parts[^1]);if(column>=0)demand[column]=true;else all=true;}
            foreach(var child in QueryChildren(expression))Visit(child);
        }
        foreach(var expression in QueryExpressions(outer))Visit(expression);
        foreach(var expression in outer.OuterAggregates)Visit(expression);
        if(all)Array.Fill(demand,true);
        bool prune=unionAll && Array.IndexOf(demand,false)>=0;
        if(predicates.Length==0 && !prune)return false;
        LiteralExpression? dead=prune?new(SqlValue.Null):null;
        SelectPlan Push(SelectPlan leg,CompoundTerm[] compounds)
        {
            SqlExpression Replace(NameExpression name)
            {int column=source.ResultTable.FindColumn(name.Parts[^1]);return column>=0?leg.Columns[column]:name;}
            SqlExpression? pushed=null;
            foreach(var predicate in predicates)pushed=AndExpression(pushed,MapExpression(predicate,Replace));
            var columns=leg.Columns;
            if(prune){columns=(SqlExpression[])columns.Clone();for(int i=0;i<columns.Length;i++)if(!demand[i])columns[i]=dead!;}
            return leg with {Where=AndExpression(leg.Where,pushed),Columns=columns,Compounds=compounds,
                AccessPaths=null,BindingState=null,ProjectionTemplate=null,ProjectionPrepared=false,
                OnlyScalarValues=leg.OnlyScalarValues && scalarPredicates};
        }
        var compounds=new CompoundTerm[query.Compounds.Length];
        for(int i=0;i<compounds.Length;i++){var c=query.Compounds[i];compounds[i]=c with{Query=Push(c.Query,c.Query.Compounds)};}
        result=Push(query,compounds);return true;
    }
}
