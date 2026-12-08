using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed record PreparedCompound(SelectPlan Owner,SelectPlan Core,SelectPlan OrderPlan,BuiltinCollation[] Collations,bool Exists,SelectPlan[]? OrderedArms,SelectPlan? MergeOrder,bool UnionLimitOne);
    private PreparedCompound PrepareCompound(SelectPlan plan)
    {
        if(plan.BindingState?.Compound is { } prior && ReferenceEquals(prior.Owner,plan))return prior;
        bool all=Array.TrueForAll(plan.Compounds,t=>t.Operator=="UNION ALL");
        bool unionLimitOne=plan.Order.Length==0 && plan.Offset is null && plan.Limit is LiteralExpression {Value.Type:StorageClass.Integer,Value.Integer:1} &&
            Array.TrueForAll(plan.Compounds,t=>t.Operator is "UNION" or "UNION ALL");
        all|=unionLimitOne;
        bool exists=plan.ExistsResult && all;
        PreparedCompound prepared;
        {
            var first=plan with {Compounds=[],Order=[],Limit=null,Offset=null,FirstRowOnly=false,ExistsResult=exists};
            // SQLite 3.54 multiSelect uses a merge for every set compound,
            // synthesizing ORDER BY 1 when absent. Equal values retain the
            // first row of each arm, including RTRIM-equivalent text bytes.
            var orderPlan=!all && plan.Order.Length==0?plan with {Order=[new(new LiteralExpression(SqlValue.FromInteger(1)),false,null)]}:plan;
            // UNION ALL without ORDER BY has no collation-sensitive set or
            // merge comparison. Preserve its immutable first-arm preparation
            // across resets; execution registers stay in QueryExecution.
            var comparison=all && plan.Order.Length==0?[]:ResultCollations(plan);
            SelectPlan[]? orderedArms=null;SelectPlan? mergeOrder=null;
            if(orderPlan.Order.Length!=0 && plan.Compounds.Length==1 && first.Values is null && plan.Compounds[0].Query is {Values:null,Compounds.Length:0,Order.Length:0,Limit:null,Offset:null} second &&
                orderPlan.Order.All(o=>o.Expression is not CollateExpression {Operand:LiteralExpression {Value.Type:StorageClass.Integer} index} c || all || c.ResolvedCollation==comparison[(int)index.Value.Integer-1]))
            {
                var order=orderPlan.Order.ToList();
                if(!all)for(int i=0;i<plan.Columns.Length;i++)
                    if(!order.Any(o=>StripCollation(o.Expression) is LiteralExpression {Value.Type:StorageClass.Integer} ordinal && ordinal.Value.Integer==i+1))
                        order.Add(new(new LiteralExpression(SqlValue.FromInteger(i+1)),false,null));
                mergeOrder=orderPlan with {Order=order.ToArray()};
                SelectPlan OrderedArm(SelectPlan arm)
                {
                    var bound=new OrderTerm[order.Count];
                    for(int i=0;i<bound.Length;i++)
                    {
                        var term=order[i];var ordinal=(LiteralExpression)StripCollation(term.Expression);
                        int column=(int)ordinal.Value.Integer-1;
                        var collation=term.Expression is CollateExpression explicitCollation?explicitCollation.ResolvedCollation:comparison[column];
                        bound[i]=term with {Expression=new CollateExpression(arm.Columns[column],CollationCallbacks.Name(collation)){BoundCollation=collation},ResultColumn=column};
                    }
                    return arm with {Order=bound,AccessPaths=null,BindingState=null};
                }
                // select.c multiSelectOrderBy runs sorted arm coroutines and
                // merges their next rows. Let each arm use its ordered index
                // (or its ordinary bounded sorter), avoiding redundant sorts.
                orderedArms=[OrderedArm(first),OrderedArm(second)];
            }
            (plan.BindingState??=new()).Compound=prepared=new(plan,first,orderPlan,comparison,exists,orderedArms,mergeOrder,unionLimitOne);
        }
        return prepared;
    }
    private IEnumerable<SqlValue[]> StreamCompound(SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        long limit=QueryLimit(plan.Limit,-1,bindings,outer),offset=Math.Max(0,QueryLimit(plan.Offset,0,bindings,outer));
        if(limit==0)yield break;if(plan.FirstRowOnly)limit=1;
        var prepared=PrepareCompound(plan);
        bool exists=prepared.Exists,unionLimitOne=prepared.UnionLimitOne;
        var core=prepared.Core;
        IEnumerable<SqlValue[]> rows=prepared.OrderedArms is { } arms?QueryIterator(arms[0],bindings,outer):core.Values is null?QueryIterator(core,bindings,outer):
            core.Values.Select(r=>exists?[SqlValue.FromInteger(1)]:r.Select(e=>ExpressionRuntime.Evaluate(this,e,outer,bindings)).ToArray());
        var collations=prepared.Collations;
        foreach(var term in plan.Compounds)
        {
            string operation=unionLimitOne?"UNION ALL":term.Operator;
            var orderPlan=prepared.OrderPlan;
            var right=QueryIterator(prepared.OrderedArms is { } ordered?ordered[1]:exists?term.Query with {ExistsResult=true}:term.Query,bindings,outer);
            // multiSelect groups left-to-right. An unordered UNION ALL suffix
            // appends to its completed set prefix; it must not merge that
            // suffix using the prefix's synthesized ORDER BY.
            if(operation=="UNION ALL" && plan.Order.Length==0){rows=rows.Concat(right);continue;}
            bool compatible=orderPlan.Order.All(o=>o.Expression is not CollateExpression {Operand:LiteralExpression {Value.Type:StorageClass.Integer} index} c || c.ResolvedCollation==collations[(int)index.Value.Integer-1]);
            rows=prepared.MergeOrder is { } merge?MergeCompoundRows(rows,right,merge,operation,collations,presorted:true):orderPlan.Order.Length!=0?operation!="UNION ALL" && !compatible?SortCompoundRows(CompoundRows(rows,right,operation,collations),orderPlan,collations):MergeCompoundRows(rows,right,orderPlan,operation,collations):
                operation=="UNION ALL"?rows.Concat(right):CompoundRows(rows,right,operation,collations);
        }
        long output=0;
        foreach(var row in rows)
        {Tick();if(offset>0){offset--;continue;}yield return row;if(limit>=0 && ++output>=limit)yield break;}
    }
    private IEnumerable<SqlValue[]> SortCompoundRows(IEnumerable<SqlValue[]> rows,SelectPlan plan,BuiltinCollation[] collations)
    {
        var comparer=Comparer<RecordSorter.Entry>.Create((a,b)=>{int c=CompareOutput(a.Values,b.Values,plan,collations);return c!=0?c:a.Sequence.CompareTo(b.Sequence);});
        using var sorter=new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[LimitCategory.WorkerThreads],comparer);
        try {foreach(var row in rows)sorter.Add([],row);Count(StatementStatus.Sorts);foreach(var entry in sorter.Read())yield return entry.Values;}
        finally{Count(StatementStatus.SpillBytes,sorter.SpillBytes);}
    }
    private IEnumerable<SqlValue[]> CompoundRows(IEnumerable<SqlValue[]> left,IEnumerable<SqlValue[]> right,string operation,BuiltinCollation[] collations)
    {
        using var set=new EphemeralKeySet(collations,QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
        foreach(var row in left)set.Add(row,replace:true);
        if(operation=="INTERSECT")
        {
            using var rhs=new EphemeralKeySet(collations,QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
            foreach(var row in right)rhs.Add(row);foreach(var row in set.Read(ordered:true))if(rhs.Contains(row))yield return row;
        }
        else
        {
            foreach(var row in right){if(operation=="UNION")set.Add(row,replace:true);else set.Remove(row);}
            foreach(var row in set.Read(ordered:true))yield return row;
        }
    }
    private IEnumerable<SqlValue[]> MergeCompoundRows(IEnumerable<SqlValue[]> left,IEnumerable<SqlValue[]> right,SelectPlan plan,string operation,BuiltinCollation[] collations,bool presorted=false)
    {
        var order=plan.Order.ToList();
        if(!presorted && operation!="UNION ALL")for(int i=0;i<plan.Columns.Length;i++)
        {int column=i+1;order.Add(new(new LiteralExpression(SqlValue.FromInteger(column)),false,null));}
        var mergePlan=plan with {Order=order.ToArray()};
        var comparer=Comparer<RecordSorter.Entry>.Create((a,b)=>{int c=CompareOutput(a.Values,b.Values,mergePlan,collations);return c!=0?c:a.Sequence.CompareTo(b.Sequence);});
        using var aSort=presorted?null:new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes/2,Limits[LimitCategory.WorkerThreads],comparer);
        using var bSort=presorted?null:new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes/2,Limits[LimitCategory.WorkerThreads],comparer);
        SqlValue[]? previous=null;var equality=new QueryKeyComparer(collations);
        bool Emit(SqlValue[] row){if(operation!="UNION ALL" && previous is not null && equality.Equals(previous,row))return false;previous=row;return true;}
        try
        {
            IEnumerable<SqlValue[]> Sorted(IEnumerable<SqlValue[]> rows,RecordSorter sorter)
            {foreach(var row in rows)sorter.Add([],row);Count(StatementStatus.Sorts);foreach(var entry in sorter.Read())yield return entry.Values;}
            using var a=(aSort is null?left:Sorted(left,aSort)).GetEnumerator();using var b=(bSort is null?right:Sorted(right,bSort)).GetEnumerator();bool hasA=a.MoveNext(),hasB=b.MoveNext();
            while(hasA || hasB)
            {
                Tick();
                if(!hasA){if(operation is "EXCEPT" or "INTERSECT")break;var row=b.Current;if(Emit(row))yield return row;hasB=b.MoveNext();continue;}
                if(!hasB){if(operation=="INTERSECT")break;var row=a.Current;if(Emit(row))yield return row;hasA=a.MoveNext();continue;}
                int comparison=CompareOutput(a.Current,b.Current,mergePlan,collations);
                if(comparison<0){if(operation!="INTERSECT" && Emit(a.Current))yield return a.Current;hasA=a.MoveNext();}
                else if(comparison==0){if(operation is "UNION ALL" or "INTERSECT" && Emit(a.Current))yield return a.Current;hasA=a.MoveNext();}
                else{if(operation is "UNION" or "UNION ALL" && Emit(b.Current))yield return b.Current;hasB=b.MoveNext();}
            }
        }
        finally{Count(StatementStatus.SpillBytes,(aSort?.SpillBytes??0)+(bSort?.SpillBytes??0));}
    }
}
