using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // wherePathSatisfiesOrderBy: only claim orders guaranteed by this loop.
    // IN loops and OR unions are not globally ordered by their individual seeks.
    private bool QueryOrderSatisfied(QueryAccess path,OrderTerm[] order,bool reverseIndex=false,SqlRow? metadata=null)
        => QueryOrderPrefix(path,order,reverseIndex,metadata)==order.Length;
    private bool QueryOrderEitherDirection(QueryAccess path,OrderTerm[] order,IReadOnlyList<QueryConstraint>? constraints=null)
        => QueryOrderPrefixEitherDirection(path,order,constraints)==order.Length;
    private int QueryOrderPrefixEitherDirection(QueryAccess path,OrderTerm[] order,IReadOnlyList<QueryConstraint>? constraints=null)
    {
        // An unconstrained leading column that differs from ORDER BY cannot
        // supply either direction. Reject it before statistics/locality work.
        if(order.Length!=0 && path.Equality.Length==0 && path.Index is {Terms.Count:>0} index &&
            index.Terms[0].ColumnName is { } key && StripCollation(order[0].Expression) is NameExpression name &&
            !SchemaNames.Equal(key,name.Parts[^1]) && !FixedOrderColumn(path,order[0].Expression,constraints,null))return 0;
        return QueryOrderPrefix(path,order,reverseIndex:null,constraints:constraints);
    }
    private bool QueryGroupContiguous(QueryAccess path,ReadOnlySpan<SqlExpression> grouping,SqlRow? metadata=null,IReadOnlyList<QueryConstraint>? constraints=null)
        => QueryOrderPrefix(path,[],metadata:metadata,grouping:grouping,constraints:constraints)==grouping.Length;
    private bool? PreferPartialOrder(QueryAccess path,QueryAccess best,SelectPlan plan,OrderTerm[] order,IReadOnlyList<QueryConstraint> constraints,
        ref int prefix,int previous,out bool partial)
    {
        partial=false;
        if(prefix<0)prefix=QueryOrderPrefixEitherDirection(path,order,constraints);
        if(prefix==order.Length)return null;
        if(previous<0)previous=QueryOrderPrefixEitherDirection(best,order,constraints);
        if(previous==order.Length || prefix==0 && previous==0)return null;
        bool varying=false;
        for(int i=0;i<prefix;i++)if(!FixedOrderColumn(path,order[i].Expression,constraints,null)){varying=true;break;}
        if(!varying)prefix=0;
        if(prefix==0 && previous==0)return null;
        double sortCost=1;
        // Managed resident comparison is much cheaper than an index-to-table
        // lookup. Native LogEst units overprice it here: measured small full
        // scans beat noncovering blocks even after sorter allocation is reused.
        // Keep the PMA/unknown-population and LIMIT costs unchanged. This is a
        // costing estimate, never permission to exceed the execution budget.
        double rows=Math.Max(path.EstimatedRows,best.EstimatedRows);
        if(plan.Limit is null && rows*(96L+128L*plan.Columns.Length+32L*order.Length)<=QueryMemoryBytes)
            sortCost=1.0/16;
        bool prefer=path.Cost+sortCost*QuerySortingCost(plan,path.EstimatedRows,prefix)<
            best.Cost+sortCost*QuerySortingCost(plan,best.EstimatedRows,previous);
        // A partial order which already loses with optimistic sorting costs
        // needs no expression/metadata walk to prove that it is executable.
        if(!prefer && previous==0)return false;
        var columns=path.Table!.Table.Columns;
        for(int i=0;i<columns.Count;i++)if(columns[i].GeneratedSql is not null)return null;
        if(!QueryExpressions(plan).All(BlockPure))return null;
        foreach(var term in order)if((int)ExpressionRuntime.CollationOf(term.Expression,QueryMetadata(plan))>2)return null;
        partial=prefix>0;
        // whereSortingCost compares N*log(M), scaled by unsorted key terms.
        // Only price partial sorting here: full ordering keeps its established
        // access cost, and joins account for their sorter in OrderQueryLoops.
        return prefer;
    }
    private static double QuerySortingCost(SelectPlan plan,double rows,int sorted=0)
    {
        double width=Math.Max(2,(plan.Columns.Length+59)/30),output=rows;
        if(plan.Limit is LiteralExpression {Value.Type:StorageClass.Integer} limit && limit.Value.Integer>0 &&
            plan.Offset is null or LiteralExpression {Value.Type:StorageClass.Integer})
        {
            double offset=plan.Offset is LiteralExpression skip?Math.Max(0,skip.Value.Integer):0;
            output=Math.Min(output,limit.Value.Integer+offset);width*=sorted>0?3:2;
        }
        return width*rows*Math.Max(1,Math.Log2(Math.Max(1,output)))*(plan.Order.Length-sorted)/plan.Order.Length;
    }
    private int QueryOrderPrefix(QueryAccess path,ReadOnlySpan<OrderTerm> order,bool? reverseIndex=false,SqlRow? metadata=null,ReadOnlySpan<SqlExpression> grouping=default,IReadOnlyList<QueryConstraint>? constraints=null)
        =>QueryOrderPrefix(path,order,ref reverseIndex,metadata,grouping,constraints);
    private int QueryOrderPrefix(QueryAccess path,ReadOnlySpan<OrderTerm> order,ref bool? reverseIndex,SqlRow? metadata=null,ReadOnlySpan<SqlExpression> grouping=default,IReadOnlyList<QueryConstraint>? constraints=null)
    {
        int length=grouping.IsEmpty?order.Length:grouping.Length;
        if(length==0)return 0;
        // wherePathSatisfiesOrderBy accepts statement constants independently
        // of cursor order. Use the resolver's function facts; random(), row
        // references and subqueries must retain their evaluation boundary.
        if(grouping.IsEmpty && SqlSemanticValidator.ConstantExpression(order[0].Expression))
        {
            int constants=1;
            while(constants<length && SqlSemanticValidator.ConstantExpression(order[constants].Expression))constants++;
            return constants==length?length:constants+QueryOrderPrefix(path,order[constants..],ref reverseIndex,metadata,constraints:constraints);
        }
        if(path.Virtual is {Info.OrderByConsumed:true} virtualPath)
        {
            // sqlite3_vtab_distinct modes 1/2 promise equal-key adjacency,
            // not numerical sort order. Never apply an unrelated consumed
            // order to GROUP BY, DISTINCT or an outer ORDER BY.
            var supplied = virtualPath.Info.OrderBy;
            if (reverseIndex == true || supplied.Count < length ||
                grouping.IsEmpty && virtualPath.Info.DistinctMode is 1 or 2) return 0;
            for (int i = 0; i < length; i++)
            {
                var expression = grouping.IsEmpty ? order[i].Expression : grouping[i];
                if (StripCollation(expression) is not NameExpression name ||
                    !IsLocalSeekColumn(path.Table!, path.Source, name) ||
                    name.ColumnIn(path.Table!.Table) != supplied[i].Column ||
                    grouping.IsEmpty && (order[i].Descending != supplied[i].Descending ||
                        order[i].NullsFirst is bool first && first == order[i].Descending)) return i;
            }
            return length;
        }
        if(path.Alternatives is not null || path.SkipColumns!=0 || path.Equality.Any(e=>e.Operator=="IN"))return 0;
        var table=path.Table;
        if(table is null)return grouping.IsEmpty && reverseIndex!=true?DerivedOrderPrefix(path,order,metadata):0;
        if(table.Virtual is not null || table.View is not null)return 0;
        constraints??=path.OrderConstraints??path.Equality;
        if(!grouping.IsEmpty && length<=63)return GroupOrderSatisfied(path,grouping,metadata,constraints)?length:0;
        if(grouping.IsEmpty && path.Equality.Length!=0 && SingleRowAccess(path))
            return UniqueOrderSuffix(path,order,0);
        int satisfied=0;
        if(path.Index is null)
        {
            if(table.Table.WithoutRowid)return 0;
            for(int i=0;i<length;i++)
            {
                var expression=grouping.IsEmpty?order[i].Expression:grouping[i];bool descending=grouping.IsEmpty && order[i].Descending;
                if(grouping.IsEmpty && SqlSemanticValidator.ConstantExpression(expression) || FixedOrderColumn(path,expression,constraints,metadata)){satisfied++;continue;}
                bool? nullsFirst=grouping.IsEmpty?order[i].NullsFirst:null;
                reverseIndex??=descending;
                if(descending!=reverseIndex || nullsFirst is not null && nullsFirst==descending || StripCollation(expression) is not NameExpression n || !IsLocalSeekColumn(table,path.Source,n) || !IsRowid(table.Table,n.Parts[^1]))break;
                satisfied++;
                // wherePathSatisfiesOrderBy marks all remaining local terms
                // once a rowid makes this loop order-distinct. Their direction
                // and collation cannot break ties between different rowids.
                if(grouping.IsEmpty)return UniqueOrderSuffix(path,order,satisfied);
            }
            return satisfied;
        }
        if(Statistics(table.Schema).Unordered.Contains(path.Index.Name))return 0;
        var keys=table.Table.WithoutRowid?IndexLayout(path.Index,table.Table).SearchTerms:path.Index.Terms;
        int term=0;
        for(int i=0;i<length;i++)
        {
            var expression=grouping.IsEmpty?order[i].Expression:grouping[i];bool descending=grouping.IsEmpty && order[i].Descending;
            if(grouping.IsEmpty && SqlSemanticValidator.ConstantExpression(expression) || FixedOrderColumn(path,expression,constraints,metadata)){satisfied++;continue;}
            bool? nullsFirst=grouping.IsEmpty?order[i].NullsFirst:null;
            if(!LocalOrder(expression,table,path.Source))return satisfied;
            bool matched=false;
            while(term<keys.Count)
            {
                var key=keys[term];
                if(IndexMatches(key,expression,table,path.Source) &&
                    (expression is NameExpression {BoundColumn:{ } column}?column.Collation:
                        ExpressionRuntime.CollationOf(expression,metadata??=SqlRow.Single(table.Table,0,[],path.Source.Alias)))==key.ResolvedCollation)
                {
                    if(grouping.IsEmpty && term>=path.Equality.Length)
                    {
                        // The first varying key determines scan direction.
                        // Match locality/collation once instead of repeating
                        // every rejected candidate for forward and reverse.
                        reverseIndex??=descending^key.Descending;
                        if(descending!=(key.Descending^reverseIndex.Value) || nullsFirst is bool first && first==descending)return satisfied;
                    }
                    term++;matched=true;break;
                }
                if(term++>=path.Equality.Length)return satisfied;
            }
            if(!matched)
            {
                reverseIndex??=descending;
                if(table.Table.WithoutRowid || term!=keys.Count || descending!=reverseIndex || nullsFirst is bool first && first==descending || StripCollation(expression) is not NameExpression name || !IsLocalSeekColumn(table,path.Source,name) || !IsRowid(table.Table,name.Parts[^1]))return satisfied;
                term++;
                if(grouping.IsEmpty)return UniqueOrderSuffix(path,order,satisfied+1);
            }
            satisfied++;
            if(grouping.IsEmpty && satisfied<length && term==keys.Count && path.Index.Unique &&
                JoinOrderDistinct(path,order[..satisfied],metadata??=SqlRow.Single(table.Table,0,[],path.Source.Alias)))
                return UniqueOrderSuffix(path,order,satisfied);
        }
        return satisfied;
    }
    private int UniqueOrderSuffix(QueryAccess path,ReadOnlySpan<OrderTerm> order,int start)
    {
        // Keep volatile functions and subqueries on the general path. Every
        // accepted expression is stable and refers only to this proven row.
        while(start<order.Length && StableOrderOperand(order[start].Expression) &&
            UniqueOrderLocal(order[start].Expression,path.Table!,path.Source))start++;
        return start;
    }
    private bool UniqueOrderLocal(SqlExpression expression,ResolvedTable table,SelectSource source)
    {
        if(expression is NameExpression name)
        {
            // Seek matching may accept an unqualified token provisionally.
            // A uniqueness proof must retain its actual resolved source,
            // including aliases of the same table and merged USING columns.
            if(name.BoundColumn is { } column)
                return ReferenceEquals(column.Definition,table.Table) &&
                    SchemaNames.Equal(column.Alias??column.Table,source.Alias);
            return name.Parts.Count>1 && IsLocalSeekColumn(table,source,name) &&
                (table.Table.FindColumn(name.Parts[^1])>=0 || IsRowid(table.Table,name.Parts[^1]));
        }
        foreach(var child in QueryChildren(expression))if(!UniqueOrderLocal(child,table,source))return false;
        return true;
    }
    private int DerivedOrderPrefix(QueryAccess path,ReadOnlySpan<OrderTerm> order,SqlRow? metadata)
    {
        // wherePathMatchSubqueryOB uses result-column identity, not merely a
        // similar expression. Only a sequential, forward, nonrecursive input
        // preserves the declared order; automatic probes need their own proof.
        if(path.Search || path.Source.RecursiveReference || path.Source.CommonTable is {Recursive:true} ||
            !OptimizationEnabled(TestOptimizations.OrderBySubquery))return 0;
        var query=path.Source.Query??path.Source.CommonTable?.Query;
        if(query is null || query.Compounds.Length!=0 || query.Order.Length==0 || path.Source.ResultTable is not { } table)return 0;
        int matched=0;
        for(;matched<order.Length && matched<query.Order.Length;matched++)
        {
            var required=order[matched];var supplied=query.Order[matched];
            if(required.Expression is not NameExpression {BoundColumn:{ } column} name ||
                !ReferenceEquals(column.Definition,table) || !SchemaNames.Equal(column.Alias??column.Table,path.Source.Alias) ||
                supplied.ResultColumn<0 || name.ColumnIn(table)!=supplied.ResultColumn ||
                required.Descending!=supplied.Descending ||
                (required.NullsFirst??!required.Descending)!=(supplied.NullsFirst??!supplied.Descending) ||
                ExpressionRuntime.CollationOf(required.Expression,metadata)!=
                    ExpressionRuntime.CollationOf(supplied.Expression,QueryMetadata(query)))break;
        }
        return matched;
    }
    private int AdvanceJoinOrder(SelectPlan plan,QueryAccess path,ReadOnlySpan<OrderTerm> order,int state,SqlRow metadata,out int satisfied,out bool reverse)
    {
        // wherePathSatisfiesOrderBy/isOrderDistinct: each distinct outer key
        // may hand the remaining ORDER BY suffix to the next nested loop.
        // State 0 is unproven, 1 complete, and -(prefix+1) a unique prefix.
        satisfied=state==1?order.Length:0;reverse=false;
        if(state>=0)return state;
        int prefix=-state-1;
        var remaining=order[prefix..];
        // The first varying matching key fixes direction. Preserve that
        // decision from the same proof instead of walking every prefix twice.
        bool? direction=path.Automatic is null && path.Table is {Virtual:null,View:null}?null:false;
        int matched=QueryOrderPrefix(path,remaining,ref direction,metadata);
        reverse=matched>0 && direction==true;
        bool singleton=SingleRowAccess(path);
        // An unqualified name is not automatically local in a join. Resolve
        // its actual source before using this loop's one-row guarantee.
        if(singleton)
            while(matched<remaining.Length && StripCollation(remaining[matched].Expression) is NameExpression name &&
                QuerySource(name,plan) is int source && source>=0 && ReferenceEquals(plan.Sources[source],path.Source))matched++;
        satisfied=prefix+matched;
        if(matched==remaining.Length)return 1;
        if(singleton || matched>0 && JoinOrderDistinct(path,remaining[..matched],metadata))
            return -(prefix+matched+1);
        return 0;
    }
    private bool JoinOrderDistinct(QueryAccess path,ReadOnlySpan<OrderTerm> order,SqlRow metadata)
    {
        if(path.Table is not {Virtual:null,View:null} resolved)return false;
        var table=resolved.Table;
        if(!table.WithoutRowid)
            foreach(var term in order)
                if(StripCollation(term.Expression) is NameExpression name && IsLocalSeekColumn(resolved,path.Source,name) &&
                    IsRowid(table,name.Parts[^1]))return true;
        if(path.Index is not {Unique:true} index)return false;
        foreach(var key in index.Terms)
        {
            if(key.ColumnName is not { } column)return false;
            bool nonnull=table.Columns[table.RequireColumn(column)].NotNull || table.WithoutRowid && index.PrimaryKey;
            bool present=false;
            foreach(var equality in path.Equality)
                if(equality.Operator is "=" or "==" or "IS" && equality.Values.Length==1 && equality.Query is null &&
                    !equality.ChangesKeyAffinity && equality.Collation==key.ResolvedCollation &&
                    StripCollation(equality.Key) is NameExpression name && SchemaNames.Equal(name.Parts[^1],column))
                {present=true;nonnull|=equality.Operator!="IS";break;}
            // A UNIQUE index can repeat NULL. Only a non-NULL key (or a
            // strict equality which cannot return NULL) proves a new group.
            if(!nonnull)return false;
            if(!present)
                foreach(var term in order)
                    if(StripCollation(term.Expression) is NameExpression name && IsLocalSeekColumn(resolved,path.Source,name) &&
                        SchemaNames.Equal(name.Parts[^1],column) && ExpressionRuntime.CollationOf(term.Expression,metadata)==key.ResolvedCollation)
                    {present=true;break;}
            if(!present)return false;
        }
        return true;
    }
    private bool FixedOrderColumn(QueryAccess path,SqlExpression expression,IReadOnlyList<QueryConstraint>? constraints,SqlRow? metadata)
    {
        // wherePathSatisfiesOrderBy marks fixed columns wherever they appear,
        // but only when equality preserves the ordering collation and affinity.
        // A residual volatile expression is not a constant for this scan.
        constraints??=path.OrderConstraints??path.Equality;
        if(constraints.Count==0 || path.Table is not { } table || StripCollation(expression) is not NameExpression name ||
            !IsLocalSeekColumn(table,path.Source,name))return false;
        foreach(var constraint in constraints)
        {
            if(constraint.Operator is not ("=" or "==" or "IS") || constraint.Query is not null ||
                constraint.Values.Length!=1 || constraint.ChangesKeyAffinity || !StableOrderOperand(constraint.Values[0]) ||
                StripCollation(constraint.Key) is not NameExpression key || !IsLocalSeekColumn(table,path.Source,key) ||
                !(SchemaNames.Equal(key.Parts[^1],name.Parts[^1]) ||
                    IsRowid(table.Table,key.Parts[^1]) && IsRowid(table.Table,name.Parts[^1])))continue;
            var collation=expression is NameExpression {BoundColumn:{ } column}?column.Collation:
                ExpressionRuntime.CollationOf(expression,metadata??=SqlRow.Single(table.Table,0,[],path.Source.Alias));
            if(constraint.Collation==collation)return true;
        }
        return false;
    }
    private static bool StableOrderOperand(SqlExpression expression)=>expression switch
    {
        LiteralExpression or ParameterExpression or NameExpression=>true,
        CollateExpression c=>StableOrderOperand(c.Operand),
        UnaryExpression u=>StableOrderOperand(u.Operand),
        BinaryExpression b=>StableOrderOperand(b.Left) && StableOrderOperand(b.Right),
        _=>false
    };
    private bool GroupOrderSatisfied(QueryAccess path,ReadOnlySpan<SqlExpression> grouping,SqlRow? metadata,IReadOnlyList<QueryConstraint> constraints)
    {
        // GROUP BY/DISTINCT need adjacent equal tuples, not the written key
        // permutation. Match index keys against all remaining tuple columns.
        ulong pending=(1UL<<grouping.Length)-1;
        for(int i=0;i<grouping.Length;i++)
        {
            if(!LocalOrder(grouping[i],path.Table!,path.Source))return false;
            if(FixedOrderColumn(path,grouping[i],constraints,metadata))pending&=~(1UL<<i);
        }
        if(pending==0)return true;
        var table=path.Table!;
        if(path.Index is null)
        {
            if(table.Table.WithoutRowid)return false;
            for(int i=0;i<grouping.Length;i++)if((pending&(1UL<<i))!=0 &&
                (StripCollation(grouping[i]) is not NameExpression name || !IsRowid(table.Table,name.Parts[^1])))return false;
            return true;
        }
        if(Statistics(table.Schema).Unordered.Contains(path.Index.Name))return false;
        var keys=table.Table.WithoutRowid?IndexLayout(path.Index,table.Table).SearchTerms:path.Index.Terms;
        for(int term=path.Equality.Length;term<=keys.Count && pending!=0;term++)
        {
            if(term==keys.Count && table.Table.WithoutRowid)break;
            bool found=false;
            for(int i=0;i<grouping.Length;i++)
            {
                if((pending&(1UL<<i))==0)continue;
                var expression=grouping[i];
                if(term==keys.Count)
                {
                    if(StripCollation(expression) is not NameExpression name || !IsRowid(table.Table,name.Parts[^1]))continue;
                }
                else
                {
                    if(!IndexMatches(keys[term],expression,table,path.Source))continue;
                    var collation=expression is NameExpression {BoundColumn:{ } column}?column.Collation:
                        ExpressionRuntime.CollationOf(expression,metadata??=SqlRow.Single(table.Table,0,[],path.Source.Alias));
                    if(collation!=keys[term].ResolvedCollation)continue;
                }
                pending&=~(1UL<<i);found=true;
            }
            if(!found)break;
        }
        return pending==0;
    }
    private static bool SingleRowAccess(QueryAccess path)
    {
        if(path.Alternatives is not null || path.Automatic is not null || path.SkipColumns!=0 ||
            path.Table is not {Virtual:null,View:null} table)return false;
        int count=path.Rowid?1:path.Index is {Unique:true} index?index.Terms.Count:0;
        if(count==0 || path.Equality.Length<count)return false;
        for(int i=0;i<count;i++)
        {
            var term=path.Equality[i];
            if(term.Operator is not ("=" or "==" or "IS") || term.Values.Length!=1 || term.Query is not null)return false;
            if(term.Operator=="IS" && !path.Rowid &&
                (path.Index!.Terms[i].ColumnName is not { } name ||
                    !table.Table.Columns[table.Table.RequireColumn(name)].NotNull &&
                    !(table.Table.WithoutRowid && path.Index.PrimaryKey)))return false;
        }
        return true;
    }
    private bool LocalOrder(SqlExpression expression,ResolvedTable table,SelectSource source)
    {
        if(expression is NameExpression name)return IsLocalSeekColumn(table,source,name);
        if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null})return false;
        foreach(var child in QueryChildren(expression))if(!LocalOrder(child,table,source))return false;return true;
    }
}
