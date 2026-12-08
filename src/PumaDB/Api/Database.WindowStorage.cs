using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private IEnumerable<SqlValue[]> StreamWindowQuery(SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        long limit=QueryLimit(plan.Limit,-1,bindings,outer),offset=Math.Max(0,QueryLimit(plan.Offset,0,bindings,outer));
        if(limit==0)yield break;if(plan.FirstRowOnly)limit=1;
        if(TryStreamingWindows(plan,bindings,outer,out var streamingPath,out var streamingStates,out var streamingPredicate))
        {
            foreach(var value in StreamNumericWindows(plan,streamingPath!,streamingStates!,streamingPredicate,bindings,limit,offset))yield return value;
            yield break;
        }
        var paths=QueryPaths(plan);
        var calls=plan.Columns.Concat(plan.Order.Select(o=>o.Expression)).SelectMany(WindowCalls).Distinct(ReferenceEqualityComparer.Instance).Cast<CallExpression>().ToArray();
        var aggregates=QueryExpressions(plan).SelectMany(AggregateCalls).Concat(plan.OuterAggregates).Distinct(ReferenceEqualityComparer.Instance).Cast<CallExpression>().ToArray();
        var grouped=plan.GroupBy.Length==0?[]:plan.GroupBy.Where(UnsafeRewrite).ToArray();
        var parts=plan.Sources.Select(s=>new RowPart(SourceTable(s),s.Alias,0,new SqlValue[SourceTable(s).Columns.Count])).ToArray();
        var metadata=new SqlRow(parts,outer);var layout=new QueryRowLayout(parts);
        int width=parts.Sum(p=>p.Values.Length+1);
        SqlValue[] Pack(SqlRow row)=>[..layout.Pack(row),..aggregates.Select(c=>row.AggregateValues?.GetValueOrDefault(c)??SqlValue.Null),..calls.Select(c=>row.WindowValues?.GetValueOrDefault(c)??SqlValue.Null),..grouped.Select(c=>row.AggregateValues?.GetValueOrDefault(c)??SqlValue.Null)];
        SqlRow Unpack(SqlValue[] values)
        {
            var row=layout.Unpack(values,outer);row.AggregateValues=new(ReferenceEqualityComparer.Instance);row.WindowValues=new();
            for(int i=0;i<aggregates.Length;i++)row.AggregateValues[aggregates[i]]=values[width+i];
            for(int i=0;i<calls.Length;i++)row.WindowValues[calls[i]]=values[width+aggregates.Length+i];
            for(int i=0;i<grouped.Length;i++)CacheGroupValue(plan,row,grouped[i],values[width+aggregates.Length+calls.Length+i]);return row;
        }
        static long Size(SqlRow row)
        {
            long bytes=96;
            for(int i=0;i<row.Parts.Length;i++)
            {var part=row.Parts[i];bytes+=64L+32L*part.Values.Length;foreach(var value in part.Values)bytes+=value.ByteLength;}
            if(row.AggregateValues is { } aggregates)foreach(var pair in aggregates)bytes+=64L+pair.Value.ByteLength;
            if(row.WindowValues is { } windows)foreach(var pair in windows)bytes+=64L+pair.Value.ByteLength;
            return bytes;
        }
        using var rows=new SpillableList<SqlRow>(QueryMemoryBytes,Options.Vfs,Pack,Unpack,Size);
        var windows=PrepareWindows(plan,metadata);
        bool orderedOutput=WindowOutputOrdered(plan,windows);
        using var outputOrder=plan.Order.Length==0 || orderedOutput?new SpillableList<int>(Math.Max(1024,QueryMemoryBytes/8),Options.Vfs,
            i=>[SqlValue.FromInteger(i)],v=>(int)v[0].Integer,_=>8):null;
        bool aggregate=plan.Aggregate,single=plan.Sources.Length==1;
        int readLimit=0,outputLimit=0;
        if(limit>0 && limit<int.MaxValue-offset && TryWindowReadLimit(plan,bindings,(int)(limit+offset),out readLimit))outputLimit=(int)(limit+offset);
        var path=single?paths[0]:null;
        var predicate=plan.Sources.Length<2?plan.Where:plan.PostJoinFilter;
        if(readLimit>0 && path!.Index is not null)path=new(path.Source,path.Table);
        bool reverseInput=PrepareWindowOrdering(plan,windows,path);
        IEnumerable<SqlRow> input=aggregate?AggregateRows(plan,bindings,outer):single?AccessIterator(path!,bindings,outer,outer,readLimit,readLimit>0?plan.Where:null,reverseIndex:reverseInput):QueryInputIterator(plan,bindings,outer);
        try
        {
            foreach(var row in input)
            {
                if(!aggregate)
                {
                    if(single && !path!.Search)Count(StatementStatus.FullScanSteps);
                    if(single && path!.Source.On is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,path.Source.On,row,bindings))!=true)continue;
                    if(predicate is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,predicate,row,bindings))!=true)continue;
                }
                if(plan.Having is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,plan.Having,row,bindings))!=true)continue;
                rows.Add(row);
            }
            long working=rows.MemoryBytes+rows.Count*calls.Sum(c=>96L+32L*(c.WindowSpec!.Partition.Length+c.WindowSpec.Order.Length));
            bool fixedResults=calls.All(c=>c.Function is null && c.Name.ToLowerInvariant() is "row_number" or "rank" or "dense_rank" or "percent_rank" or "cume_dist" or "ntile" or "sum" or "total" or "avg" or "count");
            bool boundedKeys=calls.All(c=>c.WindowSpec!.Partition.Concat(c.WindowSpec.Order.Select(o=>o.Expression)).All(e=>StripCollation(e) is NameExpression or LiteralExpression));
            // Custom equality has no compatible hash. Use the ordered partition
            // pipeline instead of a dictionary with one bucket for all text keys.
            bool customPartitions=windows.Any(w=>Array.Exists(w.PartitionCollations,c=>(int)c>=3));
            IEnumerable<SqlRow> output;
            if(rows.Memory is { } memory && working<=QueryMemoryBytes && fixedResults && boundedKeys && !customPartitions)
            {
                ComputeWindows(plan,memory,bindings,outputLimit,outputOrder);
                for(int i=0;i<rows.Count;i++)rows.Set(i,rows[i]);
                output=outputLimit>0?rows.Take(outputLimit):outputOrder is not null?outputOrder.Select(i=>rows[i]):rows;
            }
            else output=ComputeSpilledWindows(plan,windows,rows,metadata,bindings,outputLimit);
            foreach(var values in WindowOutput(plan,bindings,output,metadata,limit,offset,outputLimit>0?Math.Min(rows.Count,outputLimit):rows.Count,orderedOutput))yield return values;
        }
        finally{Count(StatementStatus.SpillBytes,rows.SpillBytes+(outputOrder?.SpillBytes??0));}
    }
    private IEnumerable<SqlRow> ComputeSpilledWindows(SelectPlan plan,PreparedWindow[] windows,SpillableList<SqlRow> rows,SqlRow metadata,SqlValue[] bindings,int outputLimit)
    {
        using var inputOrder=windows.Length>1?new SpillableList<int>(Math.Max(1024,QueryMemoryBytes/8),Options.Vfs,
            i=>[SqlValue.FromInteger(i)],v=>(int)v[0].Integer,_=>8):null;
        try
        {
        for(int window=windows.Length-1;window>=0;window--)
        {
            int first=window;
            var prepared=windows[window];
            if(prepared.Call is {Function:not null,WindowSpec:{ExplicitExclude:false}})
                while(first>0 && windows[first-1].Call.Function is not null &&
                    SameWindowFrame(prepared.Call.WindowSpec!,windows[first-1].Call.WindowSpec!,plan))first--;
            bool output=first==0;
            IEnumerable<SqlRow> Evaluate(IReadOnlyList<WindowRow> partition,Action<int,SqlRow>? save)
                =>first==window?EvaluateWindowPartition(prepared,partition,bindings,outputLimit,save):
                    EvaluateManagedWindowGroup(windows,first,window,partition,bindings,outputLimit,save);
            var call=prepared.Call;var spec=call.WindowSpec!;var partitionCollations=prepared.PartitionCollations;
            var orderCollations=prepared.OrderCollations;
            var partitionComparer=new QueryKeyComparer(partitionCollations);
            OrderTerm[] order=[..spec.Partition.Select(e=>new OrderTerm(e,false,null)),..spec.Order];
            BuiltinCollation[] collations=[..partitionCollations,..orderCollations];
            using var sorter=prepared.NeedsSort?new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[LimitCategory.WorkerThreads],
                new QueryOrderComparer(order,collations,ConnectionEncoding)):null;
            SpillableList<WindowRow> Partition()=>new(QueryMemoryBytes,Options.Vfs,
                r=>[SqlValue.FromInteger(r.Sequence),..r.Keys],v=>new(rows[(int)v[0].Integer],v[1..],(int)v[0].Integer),r=>80+QueryMemory.ValueBytes(r.Keys));
            SpillableList<WindowRow>? partition=null;SqlValue[]? previous=null;
            bool hasInputOrder=inputOrder is {Count:>0};
            try
            {
                SqlValue[] Keys(SqlRow row)
                {
                    Tick();var keys=new SqlValue[order.Length];
                    for(int i=0;i<spec.Partition.Length;i++)keys[i]=EvaluateBound(prepared.Partition[i],spec.Partition[i],row,bindings);
                    for(int i=0;i<spec.Order.Length;i++)keys[spec.Partition.Length+i]=EvaluateBound(prepared.Order[i],spec.Order[i].Expression,row,bindings);
                    return keys;
                }
                IEnumerable<WindowRow> OrderedInput()
                {
                    if(sorter is not null)
                    {
                        for(int sequence=0;sequence<rows.Count;sequence++)
                        {
                            int at=hasInputOrder?inputOrder![sequence]:sequence;
                            sorter.Add(Keys(rows[at]),[SqlValue.FromInteger(at)]);
                        }
                        Count(StatementStatus.Sorts);
                        foreach(var entry in sorter.Read())
                        {int at=(int)entry.Values[0].Integer;yield return new(rows[at],entry.Keys,at);}
                    }
                    else for(int sequence=0;sequence<rows.Count;sequence++)
                    {
                        int at=hasInputOrder?inputOrder![sequence]:sequence;
                        var row=rows[at];yield return new(row,Keys(row),at);
                    }
                }
                int position=0;
                Action<int,SqlRow>? save=!output?(i,row)=>rows.Set(i,row):null;
                foreach(var input in OrderedInput())
                {
                    var key=input.Keys[..spec.Partition.Length];
                    if(partition is null || !partitionComparer.Equals(previous,key))
                    {
                        if(partition is not null)
                        {
                            foreach(var row in Evaluate(partition,save))
                                if(output)yield return row;
                            Count(StatementStatus.SpillBytes,partition.SpillBytes);partition.Dispose();
                        }
                        partition=Partition();previous=key;
                    }
                    partition.Add(input with {Keys=spec.Partition.Length==0?input.Keys:input.Keys[spec.Partition.Length..]});
                    if(!output)
                    {
                        if(position<inputOrder!.Count)inputOrder.Set(position,input.Sequence);else inputOrder.Add(input.Sequence);
                        position++;
                    }
                }
                if(partition is not null)
                    foreach(var row in Evaluate(partition,save))
                        if(output)yield return row;
            }
            finally{if(partition is not null){Count(StatementStatus.SpillBytes,partition.SpillBytes);partition.Dispose();}if(sorter is not null)Count(StatementStatus.SpillBytes,sorter.SpillBytes);}
            window=first;
        }
        }
        finally{Count(StatementStatus.SpillBytes,inputOrder?.SpillBytes??0);}
    }
    private IEnumerable<SqlValue[]> WindowOutput(SelectPlan plan,SqlValue[] bindings,IEnumerable<SqlRow> rows,SqlRow metadata,long limit,long offset,int inputCount,bool ordered=false)
    {
        using var distinct=plan.Distinct?new EphemeralKeySet(ResultCollations(plan),QueryMemoryBytes,Options.Vfs,QuerySpillReporter):null;
        var collations=plan.Order.Select(o=>ExpressionRuntime.CollationOf(o.Expression,metadata)).ToArray();
        using var sorter=plan.Order.Length==0 || ordered?null:new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[LimitCategory.WorkerThreads],
            new QueryOrderComparer(plan.Order,collations,ConnectionEncoding),
            maximumRows:limit>0 && limit<=int.MaxValue-offset && inputCount>limit+offset?(int)(limit+offset):0);
        // Window annotations are available as each outer window row arrives.
        // Borrow output/key registers for a bounded final sort, copying them
        // only for admitted rows. Keep arbitrary scalar expressions on the
        // owned path so callbacks/subqueries cannot retain this scratch.
        static bool Cell(SqlExpression expression)=>expression is LiteralExpression or ParameterExpression or CallExpression {IsWindow:true} ||
            expression is NameExpression name && name.Parts[^1]!="*";
        RecordSorter.Entry? candidate=sorter is not null && distinct is null && !plan.ExistsResult && limit>0 && limit<=int.MaxValue-offset && inputCount>limit+offset &&
            Array.TrueForAll(plan.Columns,Cell) && Array.TrueForAll(plan.Order,o=>o.ResultColumn>=0 || Cell(o.Expression))
            ?new(new SqlValue[plan.Order.Length],new SqlValue[plan.Columns.Length],long.MaxValue):null;
        long emitted=0;
        try
        {
            foreach(var row in rows)
            {
                Tick();if(sorter is null && distinct is null && offset>0){offset--;continue;}
                if(candidate is not null)
                {
                    for(int i=0;i<candidate.Values.Length;i++)candidate.Values[i]=ExpressionRuntime.Evaluate(this,plan.Columns[i],row,bindings);
                    row.Projected=candidate.Values;row.ProjectedNames=plan.Names;
                    for(int i=0;i<candidate.Keys.Length;i++)candidate.Keys[i]=plan.Order[i].ResultColumn>=0?candidate.Values[plan.Order[i].ResultColumn]:ExpressionRuntime.Evaluate(this,plan.Order[i].Expression,row,bindings);
                    if(!sorter!.CanDiscard(candidate))sorter.Add((SqlValue[])candidate.Keys.Clone(),(SqlValue[])candidate.Values.Clone());
                    continue;
                }
                var values=plan.ExistsResult?new[]{SqlValue.FromInteger(1)}:Project(plan.Columns,row,bindings);
                if(distinct is not null && !distinct.Add(values))continue;
                if(sorter is not null)
                {
                    row.Projected=values;row.ProjectedNames=plan.Names;var keys=new SqlValue[plan.Order.Length];
                    for(int i=0;i<keys.Length;i++)keys[i]=plan.Order[i].ResultColumn>=0?values[plan.Order[i].ResultColumn]:ExpressionRuntime.Evaluate(this,plan.Order[i].Expression,row,bindings);
                    sorter.Add(keys,values);continue;
                }
                if(offset>0){offset--;continue;}yield return values;if(limit>=0 && ++emitted>=limit)yield break;
            }
            if(sorter is not null)
            {Count(StatementStatus.Sorts);foreach(var entry in sorter.Read()){Tick();if(offset>0){offset--;continue;}yield return entry.Values;if(limit>=0 && ++emitted>=limit)yield break;}}
        }
        finally{if(sorter is not null)Count(StatementStatus.SpillBytes,sorter.SpillBytes);}
    }
}
