using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;
using System.Runtime.CompilerServices;

namespace PumaDB.Vm;

internal sealed class QueryOrderComparer(OrderTerm[] order,BuiltinCollation[] collations,TextEncoding encoding):IComparer<RecordSorter.Entry>
{
    private readonly BoundKeyComparison? _custom=BoundKeyComparison.TryCreate(collations,encoding);
    public int Compare(RecordSorter.Entry? a,RecordSorter.Entry? b)
    {
        WorkDiagnostics.Count(WorkCounter.SortComparisons);
        int compared=CompareKeys(a!.Keys,b!.Keys);
        return compared!=0?compared:a!.Sequence.CompareTo(b!.Sequence);
    }
    internal int CompareKeys(SqlValue[] a,SqlValue[] b)
    {
        if(_custom is null)return Database.CompareOrderKeys(a,b,order,collations,encoding);
        for(int i=0;i<order.Length;i++)
        {
            int compared=_custom.Compare(i,a[i],b[i]);
            if(order[i].Descending)compared=-compared;
            if(order[i].NullsFirst is bool first && a[i].Type!=b[i].Type && (a[i].Type==StorageClass.Null || b[i].Type==StorageClass.Null))
                compared=a[i].Type==StorageClass.Null?first?-1:1:first?1:-1;
            if(compared!=0)return compared;
        }
        return 0;
    }
}

// Keep the ordinary comparison loop's method shape unchanged. Shared projected
// keys are selected once when preparing the sorter, not on every full-sort,
// aggregate or window comparison.
internal sealed class ProjectedQueryOrderComparer(OrderTerm[] order,BuiltinCollation[] collations,TextEncoding encoding,int[] projectedKeys):IComparer<RecordSorter.Entry>
{
    private readonly BoundKeyComparison? _custom=BoundKeyComparison.TryCreate(collations,encoding);
    public int Compare(RecordSorter.Entry? a,RecordSorter.Entry? b)
    {
        WorkDiagnostics.Count(WorkCounter.SortComparisons);
        int compared=CompareProjected(a!,b!);
        return compared!=0?compared:a!.Sequence.CompareTo(b!.Sequence);
    }
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private int CompareProjected(RecordSorter.Entry a,RecordSorter.Entry b)
    {
        bool mappedA=a.Keys.Length==0,mappedB=b.Keys.Length==0;
        for(int i=0;i<order.Length;i++)
        {
            ref readonly var left=ref (mappedA?ref a.Values[projectedKeys[i]]:ref a.Keys[i]);
            ref readonly var right=ref (mappedB?ref b.Values[projectedKeys[i]]:ref b.Keys[i]);
            int compared=left.Type==StorageClass.Integer && right.Type==StorageClass.Integer?left.Integer.CompareTo(right.Integer):
                _custom is not null?_custom.Compare(i,left,right):SqlValue.Compare(left,right,collations[i],encoding);
            if(order[i].Descending)compared=-compared;
            if(order[i].NullsFirst is bool first && left.Type!=right.Type && (left.Type==StorageClass.Null || right.Type==StorageClass.Null))
                compared=left.Type==StorageClass.Null?first?-1:1:first?1:-1;
            if(compared!=0)return compared;
        }
        return 0;
    }
}
