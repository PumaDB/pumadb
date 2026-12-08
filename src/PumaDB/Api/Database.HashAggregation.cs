using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private sealed record HashGroup(SqlRow Representative,ScanAggregate[] States);

    // select.c retains the first representative and steps each group's input in
    // access order. Keep that order even on exhaustion: seal the bounded prefix
    // states, sort only the remaining input, then merge keys and append their
    // tail values. Never replay input, merge partial floating sums, or publish
    // results before the input has been consumed. Custom callbacks stay general.
    private IEnumerable<SqlRow> HashAggregateRows(SelectPlan plan,QueryAccess path,PreparedAggregates prepared,
        ScanAggregate[] template,SqlValue[] bindings,SqlRow metadata,SqlRow? outer,SqlExpression? predicate,
        QueryKeyComparer comparer,BuiltinCollation[] collations,OrderTerm[]? groupOrder)
    {
        long charged=0,maximum=Math.Min(256*1024,QueryMemoryBytes/2);
        var groups=new Dictionary<SqlValue[],HashGroup>(comparer);
        var key=new SqlValue[plan.GroupBy.Length];
        var outputOrder=groupOrder is not null && Array.Exists(groupOrder,o=>o.Descending)?new QueryOrderComparer(groupOrder,collations,ConnectionEncoding):null;
        RecordSorter? tail=null;var layout=AggregateRowLayout(metadata,[path]);
        HashGroup Create(SqlRow row)=>new(SqlRow.Single(path.Table!.Table,row.RowId,(SqlValue[])row.Values.Clone(),path.Source.Alias,outer),(ScanAggregate[])template.Clone());
        void Step(HashGroup group,SqlRow row)
        {for(int i=0;i<group.States.Length;i++)group.States[i].Step(row,row.Values,bindings);}
        SqlRow Finish(HashGroup group)
        {
            var row=group.Representative;row.AggregateValues=new(ReferenceEqualityComparer.Instance);
            for(int i=0;i<group.States.Length;i++)row.AggregateValues.Add(prepared.Calls[i],group.States[i].Value());
            foreach(var alias in prepared.Aliases)row.AggregateValues.Add(alias.Duplicate,row.AggregateValues[alias.Original]);
            return row;
        }
        try
        {
            foreach(var row in AccessIterator(path,bindings,outer,outer,transient:true))
            {
                Tick();WorkDiagnostics.Count(WorkCounter.GroupInputs);
                if(!path.Search)Count(StatementStatus.FullScanSteps);
                if(path.ResidualOn is not null && ExpressionRuntime.Truth(plan.BoundSourceOn!.Evaluate(row,bindings))!=true ||
                    predicate is not null && ExpressionRuntime.Truth(plan.BoundPredicate!.Evaluate(row,bindings))!=true)continue;
                for(int i=0;i<key.Length;i++)key[i]=plan.BoundGroup![i]!.Evaluate(row,bindings);
                if(tail is null)
                {
                    if(groups.TryGetValue(key,out var found)){Step(found,row);continue;}
                    // Includes dictionary capacity, sorted merge references,
                    // key/row owners and conservative fixed-size state frames.
                    long bytes=512+QueryMemory.ValueBytes(key)+QueryMemory.ValueBytes(row.Values)+template.Length*160L;
                    if(groups.Count<128 && charged+bytes<=maximum)
                    {
                        var group=Create(row);groups.Add((SqlValue[])key.Clone(),group);charged+=bytes;
                        WorkDiagnostics.Count(WorkCounter.GroupStateBytes,bytes);WorkDiagnostics.Count(WorkCounter.GroupAdmissions);
                        Step(group,row);continue;
                    }
                    tail=new(Options.Vfs??PlatformVfs.Default,Math.Max(1024,QueryMemoryBytes-charged),Limits[LimitCategory.WorkerThreads],
                        outputOrder??new QueryOrderComparer(plan.GroupBy.Select(e=>new OrderTerm(e,false,null)).ToArray(),collations,ConnectionEncoding));
                }
                tail.Add((SqlValue[])key.Clone(),layout.Pack(row));
            }
            int Compare(SqlValue[] a,SqlValue[] b)=>outputOrder is null?comparer.Compare(a,b):outputOrder.CompareKeys(a,b);
            var ordered=groups.ToArray();Array.Sort(ordered,(a,b)=>Compare(a.Key,b.Key));int at=0;
            if(tail is null){foreach(var item in ordered)yield return Finish(item.Value);yield break;}
            Count(StatementStatus.Sorts);
            HashGroup? current=null;SqlValue[]? previous=null;
            foreach(var entry in tail.Read())
            {
                Tick();
                if(previous is null || !comparer.Equals(previous,entry.Keys))
                {
                    if(current is not null)yield return Finish(current);
                    while(at<ordered.Length && Compare(ordered[at].Key,entry.Keys)<0)yield return Finish(ordered[at++].Value);
                    current=at<ordered.Length && comparer.Equals(ordered[at].Key,entry.Keys)?ordered[at++].Value:null;
                    previous=entry.Keys;
                }
                var row=layout.Unpack(entry.Values,outer);current??=Create(row);Step(current,row);
            }
            if(current is not null)yield return Finish(current);
            while(at<ordered.Length)yield return Finish(ordered[at++].Value);
        }
        finally {if(tail is not null){Count(StatementStatus.SpillBytes,tail.SpillBytes);tail.Dispose();}}
    }
}
