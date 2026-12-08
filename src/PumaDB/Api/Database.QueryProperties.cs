using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal enum DistinctStrategy { Unordered, Unique, Adjacent, OrderedSet }
    internal sealed record QueryProperties(int OrderPrefix,bool Reverse,DistinctStrategy Distinct,bool GroupContiguous,
        BuiltinCollation[] OrderCollations,BuiltinCollation[] DistinctCollations,bool BlockSort,bool PreferGroupSort=false,ulong ReverseLoops=0);
    private void PrepareQueryProperties(SelectPlan plan,QueryAccess[] paths,SqlRow metadata,bool windows)
    {
        if(paths.Length!=1)
        {
            if(paths.Length>1 && !windows && !plan.Aggregate && plan.Order.Length!=0)
                PrepareJoinOrder(plan,paths,metadata);
            return;
        }
        if(windows || plan.Order.Length==0 && !plan.Distinct && plan.GroupBy.Length==0)return;
        // A single loop producing at most one row needs no sorter, including
        // ORDER BY random(). In joins the other loops must prove their order.
        var path=paths[0];int prefix=plan.Aggregate?0:SingleRowAccess(path)?plan.Order.Length:QueryOrderPrefix(path,plan.Order,metadata:metadata);
        int backward=plan.Aggregate || prefix==plan.Order.Length?0:QueryOrderPrefix(path,plan.Order,true,metadata);
        bool reverse=backward>prefix;if(reverse)prefix=backward;
        if(!plan.Aggregate && prefix<plan.Order.Length && TryPrepareNullOrder(path,plan.Order,metadata,out bool nullReverse))
        {prefix=plan.Order.Length;reverse=nullReverse;path.SplitNullOrder=true;}
        if(!plan.Aggregate && prefix<plan.Order.Length && TryPrepareOrderedPrefixes(path,plan.Order,metadata,out bool prefixReverse))
        {prefix=plan.Order.Length;reverse=prefixReverse;path.OrderedPrefixes=true;}
        bool grouped=plan.GroupBy.Length!=0 && QueryGroupContiguous(path,plan.GroupBy,metadata);
        bool sortedGroups=!grouped && plan.GroupBy.Length!=0 && PreferSortedGroups(plan,path,metadata);
        if(plan.Aggregate && OptimizationEnabled(TestOptimizations.GroupByOrder) && GroupOrderMatches(plan,metadata))
        {
            prefix=grouped?QueryOrderPrefix(path,plan.Order,metadata:metadata):plan.Order.Length;
            // wherePathSatisfiesOrderBy permits the same grouped index in
            // reverse. Only reverse for a complete proof; otherwise preserve
            // the original aggregate input order and sort its output.
            if(grouped && prefix<plan.Order.Length && QueryOrderPrefix(path,plan.Order,true,metadata)==plan.Order.Length)
            {prefix=plan.Order.Length;reverse=true;}
        }
        var distinct=plan.Distinct && !plan.Aggregate && path.Table is {View:null,Virtual:null} resolved?
            ProveDistinct(plan,path,resolved,metadata):DistinctStrategy.Unordered;
        if (plan.Distinct && !plan.Aggregate && path.Virtual is { Info.OrderByConsumed: true } &&
            QueryGroupContiguous(path, plan.Columns, metadata)) distinct = DistinctStrategy.Adjacent;
        if(!windows && distinct==DistinctStrategy.Unordered && prefix<plan.Order.Length && DistinctOrderMatches(plan,metadata))
            distinct=DistinctStrategy.OrderedSet;
        // A negative proof needs no additional owner/arrays. The unchanged
        // general executor already handles unordered/nonunique inputs. Reuse
        // the existing window analysis instead of walking every query twice.
        if(prefix==0 && !grouped && !sortedGroups && distinct==DistinctStrategy.Unordered)return;
        BuiltinCollation[] collations=plan.Order.Length==0?[]:new BuiltinCollation[plan.Order.Length];
        for(int i=0;i<collations.Length;i++)collations[i]=ExpressionRuntime.CollationOf(plan.Order[i].Expression,metadata);
        bool blocks=prefix>0 && prefix<plan.Order.Length && !plan.Distinct && !plan.Aggregate &&
            path.RequiredColumns is not null && plan.ProjectionTemplate is not null &&
            (path.ResidualWhere is null || plan.BoundPredicate is not null) && (path.ResidualOn is null || plan.BoundSourceOn is not null) &&
            BoundBlockOrder(plan,collations) && QueryExpressions(plan).All(BlockPure);
        BuiltinCollation[] distinctCollations=[];
        if(plan.Distinct && distinct!=DistinctStrategy.Unique)
        {
            if(plan.Compounds.Length!=0)distinctCollations=ResultCollations(plan);
            else{distinctCollations=new BuiltinCollation[plan.Columns.Length];for(int i=0;i<distinctCollations.Length;i++)distinctCollations[i]=ResultCollation(plan.Columns[i],metadata)??BuiltinCollation.Binary;}
        }
        (plan.BindingState??=new()).Properties=new(prefix,reverse,distinct,grouped,collations,distinctCollations,blocks,sortedGroups);
    }

    private bool GroupOrderMatches(SelectPlan plan,SqlRow metadata)
    {
        // select.c/orderByGrp copies the requested sort directions only when
        // the complete GROUP BY and ORDER BY expression lists agree. An
        // existing index must separately prove that it supplies this order.
        if(plan.Order.Length==0 || plan.Order.Length!=plan.GroupBy.Length)return false;
        for(int i=0;i<plan.Order.Length;i++)
        {
            var group=plan.GroupBy[i];var order=plan.Order[i];
            if(order.NullsFirst is not null || !Stable(group) ||
                ExpressionRuntime.CollationOf(group,metadata)!=ExpressionRuntime.CollationOf(order.Expression,metadata) ||
                !SameAggregateExpression(StripCollation(group),StripCollation(order.Expression),plan))return false;
        }
        return true;

        static bool Stable(SqlExpression expression)
        {
            if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null} ||
                expression is CallExpression call && (call.Function is not null || call.VirtualFunction is not null ||
                    call.FunctionInfo is not {Scalar:true,Deterministic:true}))return false;
            foreach(var child in QueryChildren(expression))if(!Stable(child))return false;
            return true;
        }
    }
    private void PrepareJoinOrder(SelectPlan plan,QueryAccess[] paths,SqlRow metadata)
    {
        // where.c/wherePathSatisfiesOrderBy: nested INNER/LEFT loops emit
        // each outer row's matches together. Repeating a complete outer key
        // preserves its order even when the inner lookup is not unique.
        // RIGHT/FULL unmatched suffixes need their own execution proof.
        if(!OptimizationEnabled(TestOptimizations.OrderByIndexJoin))return;
        foreach(var source in plan.Sources)if(source.Join is "RIGHT" or "FULL")return;
        int state=-1,prefix=0;ulong reversed=0;
        for(int i=0;i<paths.Length;i++)
        {
            state=AdvanceJoinOrder(plan,paths[i],plan.Order,state,metadata,out prefix,out bool reverse);
            if(reverse)reversed|=1UL<<i;
            if(state==1)break;
            if(state==0)break;
        }
        if(state==1 || Array.TrueForAll(paths,SingleRowAccess))prefix=plan.Order.Length;
        if(prefix==0)return;
        // where.c also uses the join's complete order for DISTINCT. Removing
        // duplicate rows preserves that order. Partial block sorting has a
        // separate executor and still requires a non-DISTINCT query.
        if(plan.Distinct && prefix<plan.Order.Length)return;
        var collations=new BuiltinCollation[plan.Order.Length];
        for(int i=0;i<collations.Length;i++)collations[i]=ExpressionRuntime.CollationOf(plan.Order[i].Expression,metadata);
        bool blocks=prefix<plan.Order.Length;
        if(blocks && (paths[0].Table is not null || plan.BoundColumns is not { } columns ||
            !Array.TrueForAll(columns,c=>c is not null) || !BoundBlockOrder(plan,collations) ||
            !QueryExpressions(plan).All(BlockPure)))return;
        var strategy=plan.Distinct && DistinctOrderMatches(plan,metadata)?DistinctStrategy.Adjacent:DistinctStrategy.Unordered;
        var distinctCollations=plan.Distinct?ResultCollations(plan):[];
        (plan.BindingState??=new()).Properties=new(prefix,false,strategy,false,collations,distinctCollations,blocks,ReverseLoops:reversed);
    }
    private bool PreferSortedGroups(SelectPlan plan,QueryAccess path,SqlRow metadata)
    {
        if(path.Table is not {View:null,Virtual:null} table)return false;
        foreach(var index in table.Schema.Catalog.Indexes.Values)
        {
            if(!SchemaNames.Equal(index.TableName,table.Table.Name) || index.WhereSql is not null || index.Terms.Count<plan.GroupBy.Length)continue;
            bool matches=true;
            for(int i=0;i<plan.GroupBy.Length;i++)
                if(!IndexMatches(index.Terms[i],plan.GroupBy[i],table,path.Source) ||
                    ExpressionRuntime.CollationOf(plan.GroupBy[i],metadata)!=index.Terms[i].ResolvedCollation){matches=false;break;}
            if(matches && Statistics(table.Schema).Indexes.TryGetValue(index.Name,out var estimates) && estimates.Length>plan.GroupBy.Length)
            {
                double duplicates=estimates[plan.GroupBy.Length];
                // A nearly unique group prefix fills the bounded table without
                // amortizing its guards/state. Unknown statistics retain the
                // safe bounded prefix/tail algorithm; this affects cost only.
                if(duplicates<4 && estimates[0]/duplicates>128)return true;
            }
        }
        return false;
    }
    private DistinctStrategy ProveDistinct(SelectPlan plan,QueryAccess path,ResolvedTable resolved,SqlRow metadata)
    {
        // No closures or temporary arrays on a negative uniqueness proof.
        var table=resolved.Table;
        if(!table.WithoutRowid)
        {
            foreach(var expression in plan.Columns)
                if(StripCollation(expression) is NameExpression n && IsLocalSeekColumn(resolved,path.Source,n) && IsRowid(table,n.Parts[^1]))return DistinctStrategy.Unique;
        }
        else
        {
            bool complete=true;
            foreach(var term in table.PrimaryKey!.Columns)
                if(!ProjectsDistinctColumn(plan,path,term.ColumnName!,term.ResolvedCollation,metadata) &&
                    !FixedDistinctColumn(path,term.ColumnName!,term.ResolvedCollation)){complete=false;break;}
            if(complete)return DistinctStrategy.Unique;
        }
        foreach(var unique in resolved.Schema.Catalog.Indexes.Values)
        {
            if(!unique.Unique || !SchemaNames.Equal(unique.TableName,table.Name) || unique.WhereSql is not null && !ReferenceEquals(unique,path.Index))continue;
            bool complete=true;
            foreach(var term in unique.Terms)
                if(term.ColumnName is not { } name ||
                    !(table.Columns[table.RequireColumn(name)].NotNull && ProjectsDistinctColumn(plan,path,name,term.ResolvedCollation,metadata)) &&
                    !FixedDistinctColumn(path,name,term.ResolvedCollation)){complete=false;break;}
            if(complete)return DistinctStrategy.Unique;
        }
        if(path.Index is not { } index)return DistinctStrategy.Unordered;
        foreach(var expression in plan.Columns)
            if(StripCollation(expression) is not NameExpression n || !IsLocalSeekColumn(resolved,path.Source,n))return DistinctStrategy.Unordered;
        // DISTINCT needs adjacency, irrespective of the direction of each
        // index term. Reuse the grouping proof without allocating OrderTerms.
        if(!QueryGroupContiguous(path,plan.Columns,metadata))return DistinctStrategy.Unordered;
        if(path.ResidualWhere is null && path.ResidualOn is null && path.IndexPredicate is null && path.SkipColumns==0 && path.Equality.Length==0)
        {
            // wherecode.c duplicate-prefix seek. Sparse keys retain Next.
            int keys=plan.Columns.Length;bool prefix=keys<=index.Terms.Count;
            for(int i=0;prefix && i<keys;i++)prefix=IndexMatches(index.Terms[i],plan.Columns[i],resolved,path.Source);
            if(prefix && Statistics(resolved.Schema).Indexes.TryGetValue(index.PrimaryKey && table.WithoutRowid?table.Name:index.Name,out var estimates) && estimates.Length>keys && estimates[keys]>=16)
                path.DistinctPrefix=keys;
        }
        return DistinctStrategy.Adjacent;
    }
    private bool FixedDistinctColumn(QueryAccess path,string column,BuiltinCollation collation)
    {
        // where.c/isDistinctRedundant accepts a UNIQUE key fixed by strict
        // equality. NULL cannot pass '='; IS/IN and row-dependent values do
        // not establish the same non-null singleton proof.
        var constraints=path.OrderConstraints??path.Equality;
        for(int i=0;i<constraints.Count;i++)
        {
            var term=constraints[i];
            if(term.Operator is not ("=" or "==") || term.Query is not null || term.Values.Length!=1 ||
                term.ChangesKeyAffinity || term.Collation!=collation ||
                StripCollation(term.Key) is not NameExpression name || !IsLocalSeekColumn(path.Table!,path.Source,name) ||
                !SchemaNames.Equal(name.Parts[^1],column))continue;
            if(StableOrderOperand(term.Values[0]) && !HasName(term.Values[0]))return true;
        }
        return false;
    }
    private bool DistinctOrderMatches(SelectPlan plan,SqlRow metadata)
    {
        // select.c shares DISTINCT/ORDER BY storage. Reuse the existing
        // ordered key set only for its natural traversal; LIMIT keeps the
        // faster bounded top-N sorter after early duplicate elimination.
        if(plan.Limit is not null || ConnectionEncoding!=TextEncoding.Utf8 ||
            Array.Exists(plan.Order,o=>o.Descending || o.NullsFirst==false))return false;
        // select.c rewrites an identical DISTINCT/ORDER BY list to one group
        // sorter. Reuse our sorter and deduplicate its ordered output instead
        // of retaining a second key set. Keep callback-bearing projections on
        // their original evaluation path.
        if(!plan.Distinct || plan.Aggregate || plan.Order.Length==0 || plan.Order.Length!=plan.Columns.Length ||
            !OptimizationEnabled(TestOptimizations.GroupByOrder))return false;
        for(int i=0;i<plan.Columns.Length;i++)
        {
            var column=plan.Columns[i];var order=plan.Order[i];
            if(!BlockPure(column) || ExpressionRuntime.CollationOf(column,metadata)!=ExpressionRuntime.CollationOf(order.Expression,metadata) ||
                order.ResultColumn!=i && !SameAggregateExpression(column,order.Expression,plan))return false;
        }
        return true;
    }
    private bool ProjectsDistinctColumn(SelectPlan plan,QueryAccess path,string column,BuiltinCollation collation,SqlRow metadata)
    {
        foreach(var expression in plan.Columns)
            if(StripCollation(expression) is NameExpression n && IsLocalSeekColumn(path.Table!,path.Source,n) &&
                SchemaNames.Equal(n.Parts[^1],column) && ExpressionRuntime.CollationOf(expression,metadata)==collation)return true;
        return false;
    }
    private static bool BoundBlockOrder(SelectPlan plan,BuiltinCollation[] collations)
    {
        for(int i=0;i<plan.Order.Length;i++)
            if((int)collations[i]>2 || plan.Order[i].ResultColumn<0 && plan.BoundOrder?[i] is null)return false;
        return true;
    }
    private static bool BlockPure(SqlExpression expression)=>expression switch
    {
        NameExpression or LiteralExpression or ParameterExpression=>true,
        BinaryExpression b when b.Operator!="||"=>BlockPure(b.Left)&&BlockPure(b.Right),
        UnaryExpression u=>BlockPure(u.Operand),CollateExpression c=>BlockPure(c.Operand),
        BetweenExpression b=>BlockPure(b.Operand)&&BlockPure(b.Lower)&&BlockPure(b.Upper),
        _=>false
    };
}
