using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Storage;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed record PreparedWindow(CallExpression Call,BoundExpression?[] Partition,BoundExpression?[] Order,
        BoundExpression?[] Arguments,BoundExpression? Filter,BuiltinCollation[] PartitionCollations,BuiltinCollation[] OrderCollations)
    {
        internal OrderTerm[] InputOrder = [];
        internal bool NeedsSort;
    }
    private PreparedWindow[] PrepareWindows(SelectPlan plan,SqlRow metadata)
    {
        if(plan.BindingState?.Windows is { } ready)return ready;
        List<CallExpression> calls=[];
        void Visit(SqlExpression expression)
        {
            if(expression is CallExpression {IsWindow:true} call)
            {foreach(var previous in calls)if(ReferenceEquals(previous,call))return;calls.Add(call);return;}
            foreach(var child in QueryChildren(expression))Visit(child);
        }
        foreach(var column in plan.Columns)Visit(column);
        foreach(var term in plan.Order)Visit(term.Expression);
        bool bind=true;foreach(var source in plan.Sources)if(source.Resolved?.Virtual is not null){bind=false;break;}
        BoundExpression? Bind(SqlExpression expression)=>bind?BoundExpression.TryCreate(expression,metadata,encoding:ConnectionEncoding):null;
        var result=new PreparedWindow[calls.Count];
        for(int i=0;i<result.Length;i++)
        {
            var call=calls[i];
            var spec=call.WindowSpec!;
            var partition=spec.Partition.Length==0?[]:new BoundExpression?[spec.Partition.Length];
            var order=spec.Order.Length==0?[]:new BoundExpression?[spec.Order.Length];
            var arguments=call.Arguments.Count==0?[]:new BoundExpression?[call.Arguments.Count];
            var partitionCollations=spec.Partition.Length==0?[]:new BuiltinCollation[spec.Partition.Length];
            var orderCollations=spec.Order.Length==0?[]:new BuiltinCollation[spec.Order.Length];
            for(int j=0;j<partition.Length;j++){partition[j]=Bind(spec.Partition[j]);partitionCollations[j]=ExpressionRuntime.CollationOf(spec.Partition[j],metadata);}
            for(int j=0;j<order.Length;j++){order[j]=Bind(spec.Order[j].Expression);orderCollations[j]=ExpressionRuntime.CollationOf(spec.Order[j].Expression,metadata);}
            for(int j=0;j<arguments.Length;j++)arguments[j]=Bind(call.Arguments[j]);
            result[i]=new(call,partition,order,arguments,call.Filter is null?null:Bind(call.Filter),partitionCollations,orderCollations)
                {InputOrder=WindowInputOrder(plan,spec)};
        }
        return (plan.BindingState??=new()).Windows=result;
    }
    // window.c can stop a co-routine after LIMIT when the output and window
    // orders agree. Fixed ROWS frames need only their following lookahead.
    private bool TryWindowReadLimit(SelectPlan plan,SqlValue[] bindings,int output,out int input)
    {
        input=0;
        if(plan.Sources.Length!=1 || plan.Sources[0].ResultTable is not null || plan.Distinct || plan.GroupBy.Length!=0 || plan.Having is not null || plan.Order.Length!=1 || plan.Order[0].Descending ||
            plan.Where is not null && !AvailableThrough(plan.Where,plan,0)) return false;
        var source=plan.Sources[0];var target=ResolveTable(source.Name);
        if(target.View is not null || target.Virtual is not null || target.Table.WithoutRowid || StripCollation(plan.Order[0].Expression) is not NameExpression name || !IsRowid(target.Table,name.Parts[^1])) return false;
        var calls=plan.Columns.Concat(plan.Order.Select(o=>o.Expression)).SelectMany(WindowCalls).ToArray();if(calls.Length==0)return false;
        long following=0;
        foreach(var call in calls)
        {
            var spec=call.WindowSpec!;
            if(spec.Partition.Length!=0 || spec.Order.Length!=1 || spec.Order[0].Descending || StripCollation(spec.Order[0].Expression) is not NameExpression key || !IsRowid(target.Table,key.Parts[^1]))return false;
            string function=call.Name.ToLowerInvariant();
            if(function=="row_number")continue;
            if(function is "percent_rank" or "cume_dist" or "ntile" or "lead" or "lag" || spec.Frame!="ROWS" || spec.End.Direction==2) return false;
            if(spec.End.Offset is not null)
            {
                SqlValue value=ExpressionRuntime.Evaluate(this,spec.End.Offset,null,bindings).ApplyAffinity(Affinity.Numeric);
                if(value.Type!=StorageClass.Integer || value.Integer<0)return false;
                if(spec.End.Direction==1) following=Math.Max(following,value.Integer);
            }
        }
        if(following>int.MaxValue-output)return false;input=output+(int)following;return true;
    }
    private static IEnumerable<CallExpression> WindowCalls(SqlExpression expression)
    {
        if(expression is CallExpression {IsWindow:true} call) {yield return call;yield break;}
        foreach(var child in QueryChildren(expression)) foreach(var nested in WindowCalls(child)) yield return nested;
    }
    private static bool HasQueryWindows(SelectPlan plan)
    {
        if(!plan.ContainsFunctions || plan.OnlyScalarFunctions)return false;
        foreach(var column in plan.Columns)if(HasWindow(column))return true;
        foreach(var order in plan.Order)if(HasWindow(order.Expression))return true;
        return false;
        static bool HasWindow(SqlExpression expression)
        {
            if(expression is CallExpression {IsWindow:true})return true;
            foreach(var child in QueryChildren(expression))if(HasWindow(child))return true;
            return false;
        }
    }
    private readonly record struct WindowRow(SqlRow Row,SqlValue[] Keys,int Sequence);
    internal static int CompareOrderKeys(SqlValue[] a,SqlValue[] b,OrderTerm[] order,BuiltinCollation[] collations,TextEncoding encoding=TextEncoding.Utf8)
    {
        for(int i=0;i<order.Length;i++)
        {
            // vdbesort.c compares integer sort keys directly. Avoid copying
            // two full SQL cells into the general collation routine for the
            // common ranking/group/order keys; retain encoding for text.
            int compared=a[i].Type==StorageClass.Integer && b[i].Type==StorageClass.Integer
                ?a[i].Integer.CompareTo(b[i].Integer):SqlValue.Compare(a[i],b[i],collations[i],encoding);
            if(order[i].Descending) compared=-compared;
            if(order[i].NullsFirst is bool first && a[i].Type!=b[i].Type && (a[i].Type==StorageClass.Null || b[i].Type==StorageClass.Null))
                compared=a[i].Type==StorageClass.Null ? first?-1:1 : first?1:-1;
            if(compared!=0) return compared;
        }
        return 0;
    }
    private void ComputeWindows(SelectPlan plan,List<SqlRow> rows,SqlValue[] bindings,int outputLimit=0,SpillableList<int>? outputOrder=null)
    {
        if(rows.Count==0) return;
        var windows=PrepareWindows(plan,rows[0]);
        int[]? inputPositions=null,inputOrder=null;
        // sqlite3WindowRewrite nests distinct window orders: the last window
        // runs first, and its traversal breaks ties in the outer stable sort.
        for(int window=windows.Length-1;window>=0;window--)
        {
            var prepared=windows[window];
            var call=prepared.Call;
            WindowSpec spec=call.WindowSpec ?? throw new EngineException(ResultCode.Internal,"Unbound window function.");
            var collations=prepared.OrderCollations;
            var partitions=new Dictionary<SqlValue[],List<WindowRow>>(new QueryKeyComparer(prepared.PartitionCollations));
            // window.c keeps partition keys in registers. Only new dictionary
            // entries own a key; probing an existing partition borrows scratch.
            var key=new SqlValue[spec.Partition.Length];
            for(int i=0;i<rows.Count;i++)
            {
                int at=inputOrder is null?i:inputOrder[i];
                SqlRow row=rows[at];
                for(int j=0;j<key.Length;j++)key[j]=EvaluateBound(prepared.Partition[j],spec.Partition[j],row,bindings);
                if(!partitions.TryGetValue(key,out var partition)) partitions.Add((SqlValue[])key.Clone(),partition=[]);
                var order=new SqlValue[spec.Order.Length];
                for(int j=0;j<order.Length;j++)order[j]=EvaluateBound(prepared.Order[j],spec.Order[j].Expression,row,bindings);
                partition.Add(new(row,order,at));
            }
            if(prepared.NeedsSort)Count(StatementStatus.Sorts);
            foreach(var partition in partitions.Values)
            {
                if(prepared.NeedsSort)partition.Sort((a,b)=>{int c=CompareOrderKeys(a.Keys,b.Keys,spec.Order,collations,ConnectionEncoding);return c!=0?c:inputPositions is null?a.Sequence.CompareTo(b.Sequence):inputPositions[a.Sequence].CompareTo(inputPositions[b.Sequence]);});
                // Fixed in-memory row_number results need only a counter
                // (window.c row_numberStepFunc). Do not allocate/resume the
                // general frame iterator for each row of this common path.
                if(IsRowNumber(call))
                {
                    for(int i=0;i<partition.Count;i++)
                    {
                        var current=partition[i];if(outputLimit>0 && current.Sequence>=outputLimit)continue;
                        SetRowNumber(current.Row,call,i+1);
                    }
                }
                else foreach(var _ in EvaluateWindowPartition(prepared,partition,bindings,outputLimit)) { }
            }
            if(window>0 || outputOrder is not null)
            {
                // window.c's first result window is the outermost coroutine.
                // Reuse its sorted partitions for output instead of restoring
                // the pre-window table order. Explicit ORDER BY keeps its
                // existing path and pays none of this bookkeeping.
                var ordered=partitions.ToArray();
                var comparer=new QueryKeyComparer(prepared.PartitionCollations);
                if(prepared.NeedsSort)Array.Sort(ordered,(a,b)=>comparer.Compare(a.Key,b.Key));
                if(window>0)
                {
                    inputPositions??=new int[rows.Count];inputOrder??=new int[rows.Count];int position=0;
                    foreach(var partition in ordered)foreach(var row in partition.Value)
                    {inputPositions[row.Sequence]=position;inputOrder[position++]=row.Sequence;}
                }
                else foreach(var partition in ordered)foreach(var row in partition.Value)outputOrder!.Add(row.Sequence);
            }
        }
    }
    private static bool IsRowNumber(CallExpression call)=>call.Function is null && SchemaNames.Equal(call.Name,"row_number");
    private void SetRowNumber(SqlRow row,CallExpression call,int number)
    {
        Tick();(row.WindowValues??=new())[call]=SqlValue.FromInteger(number);
    }
    private IEnumerable<SqlRow> EnumerateRowNumbers(CallExpression call,IReadOnlyList<WindowRow> rows,int outputLimit,Action<int,SqlRow>? save)
    {
        for(int i=0;i<rows.Count;i++)
        {
            var current=rows[i];if(outputLimit>0 && current.Sequence>=outputLimit)continue;
            SetRowNumber(current.Row,call,i+1);save?.Invoke(current.Sequence,current.Row);
            yield return current.Row;
        }
    }
    private IEnumerable<SqlRow> EvaluateWindowPartition(PreparedWindow prepared,IReadOnlyList<WindowRow> rows,SqlValue[] bindings,int outputLimit,Action<int,SqlRow>? save=null,ManagedWindowState[]? callbackStates=null)
        =>IsRowNumber(prepared.Call)?EnumerateRowNumbers(prepared.Call,rows,outputLimit,save):
            EvaluateWindowFrame(prepared,rows,bindings,outputLimit,save,callbackStates);
    private IEnumerable<SqlRow> EvaluateWindowFrame(PreparedWindow prepared,IReadOnlyList<WindowRow> rows,SqlValue[] bindings,int outputLimit,Action<int,SqlRow>? save,ManagedWindowState[]? callbackStates)
    {
        var call=prepared.Call;var spec=call.WindowSpec!;var collations=prepared.OrderCollations;
        int count=rows.Count;
        string name=call.Function is null?call.Name.ToLowerInvariant():"__managed_window";
        bool needsPeers=spec.Frame!="ROWS" || spec.Exclude is "GROUP" or "TIES" || name is "rank" or "dense_rank" or "percent_rank" or "cume_dist";
        // ROWS boundaries depend on position, not peer comparisons (window.c).
        using var peers=needsPeers?new SpillableList<(int Start,int End,int Group)>(QueryMemoryBytes,Options.Vfs,
            p=>[SqlValue.FromInteger(p.Start),SqlValue.FromInteger(p.End),SqlValue.FromInteger(p.Group)],v=>((int)v[0].Integer,(int)v[1].Integer,(int)v[2].Integer),_=>16):null;
        using var starts=needsPeers?new SpillableList<int>(QueryMemoryBytes,Options.Vfs,i=>[SqlValue.FromInteger(i)],v=>(int)v[0].Integer,_=>8):null;
        if(peers is not null)
        for(int start=0;start<count;)
        {
            int end=start+1; while(end<count && CompareOrderKeys(rows[start].Keys,rows[end].Keys,spec.Order,collations,ConnectionEncoding)==0) end++;
            int group=starts!.Count;starts.Add(start);
            for(int i=start;i<end;i++)peers.Add((start,end-1,group)); start=end;
        }
        bool ignoresFrame=name is "row_number" or "rank" or "dense_rank" or "percent_rank" or "cume_dist" or "ntile" or "lag" or "lead";
        SqlValue startOffset=ignoresFrame?default:WindowOffset(spec,spec.Start,"starting",bindings),endOffset=ignoresFrame?default:WindowOffset(spec,spec.End,"ending",bindings);
        SqlValue Arg(int index,int arg) => EvaluateBound(prepared.Arguments[arg],call.Arguments[arg],rows[index].Row,bindings);
        long buckets=0;
        if(name=="ntile") {buckets=Arg(0,0).ToInteger();if(buckets<=0) throw new EngineException(ResultCode.Error,"argument of ntile must be a positive integer");}
        var aggregateCall=call with {IsWindow=false,Window=[],WindowSpec=null};
        bool inverse=!spec.ExplicitExclude && name is "sum" or "avg" or "total" or "count";
        SumAccumulator accumulator=default;long included=0;int entered=0,removed=0;
        SqlValue Input(int at)
        {
            if(call.Filter is not null && ExpressionRuntime.Truth(EvaluateBound(prepared.Filter,call.Filter,rows[at].Row,bindings))!=true)return SqlValue.Null;
            return name=="count" && (call.Arguments.Count==0 || call.Arguments[0] is NameExpression {Parts:var parts} && parts[^1]=="*")?SqlValue.FromInteger(1):Arg(at,0);
        }
        using var inputs=inverse?new SpillableList<SqlValue>(QueryMemoryBytes,Options.Vfs,v=>[v],v=>v[0],v=>48+v.ByteLength):null;
        if(inputs is not null)for(int at=0;at<count;at++)inputs.Add(Input(at));
        using var managed=callbackStates is null && call.Function is not null && !spec.ExplicitExclude?new ManagedAggregate(this,call):null;
        var percentile=call.Function is null && !spec.ExplicitExclude && PercentileAccumulator.IsFunction(name)?new PercentileAccumulator(name):null;
        using var managedInputs=managed is null && percentile is null?null:new SpillableList<SqlValue[]>(QueryMemoryBytes,Options.Vfs,v=>v,v=>v,v=>32+QueryMemory.ValueBytes(v));
        int rangeStart=0,rangeEnd=0;
        SqlValue[]? rangeKey=spec.Frame=="RANGE" && (spec.Start.Offset is not null || spec.End.Offset is not null)?new SqlValue[1]:null;
        try
        {
        if(managedInputs is not null)for(int at=0;at<count;at++)
        {
            bool includedRow=call.Filter is null || ExpressionRuntime.Truth(EvaluateBound(prepared.Filter,call.Filter,rows[at].Row,bindings))==true;
            var values=new SqlValue[call.Arguments.Count+1];values[0]=SqlValue.FromInteger(includedRow?1:0);
            if(includedRow)for(int arg=0;arg<call.Arguments.Count;arg++)values[arg+1]=Arg(at,arg).OwnedCopy();
            managedInputs.Add(values);
        }
        if(managed is not null)callbackStates=[new(call,managedInputs!,managed)];
        if(callbackStates is not null && spec.Frame=="ROWS")
        {
            // window.c keeps ROWS offsets in registers and runs the callback
            // cursor loop without RANGE/peer/exclusion dispatch. Keep this
            // common loop small even before the runtime promotes its code.
            foreach(var row in EvaluateManagedRowsWindow(prepared,rows,callbackStates,startOffset,endOffset,outputLimit,save))yield return row;
            yield break;
        }
        for(int i=0;i<count;i++)
        {
            if(outputLimit>0 && rows[i].Sequence>=outputLimit) continue;
            Tick(); SqlValue value;
            switch(name)
            {
                case "row_number":value=SqlValue.FromInteger(i+1);break;
                case "rank":value=SqlValue.FromInteger(peers![i].Start+1);break;
                case "dense_rank":value=SqlValue.FromInteger(peers![i].Group+1);break;
                case "percent_rank":value=SqlValue.FromReal(count==1?0:(double)peers![i].Start/(count-1));break;
                case "cume_dist":value=SqlValue.FromReal((double)(peers![i].End+1)/count);break;
                case "ntile":
                    long size=count/buckets,large=count%buckets,first=(size+1)*large;
                    value=SqlValue.FromInteger(i<first ? i/(size+1)+1 : large+(i-first)/Math.Max(1,size)+1);break;
                case "lead":case "lag":
                    SqlValue offset=call.Arguments.Count>1?Arg(i,1):SqlValue.FromInteger(1);
                    SqlValue target=name=="lead"?SqlValue.Add(SqlValue.FromInteger(i),offset):SqlValue.Subtract(SqlValue.FromInteger(i),offset);
                    long position=target.ToInteger();
                    value=target.Type!=StorageClass.Null && position>=0 && position<count && SqlValue.Compare(target,SqlValue.FromInteger(position))==0
                        ? Arg((int)position,0) : call.Arguments.Count>2?Arg(i,2):SqlValue.Null; break;
                default:
                    int lo=Boundary(spec.Start,startOffset,i,true),hi=Boundary(spec.End,endOffset,i,false);
                    if(percentile is not null)
                    {
                        int end=Math.Clamp(hi+1,0,count),start=Math.Clamp(lo,0,count);
                        while(entered<end){var input=managedInputs![entered++];if(input[0].Integer!=0)percentile.Step(input[1],input.Length>2?input[2]:SqlValue.Null);}
                        while(removed<Math.Min(start,entered)){var input=managedInputs![removed++];if(input[0].Integer!=0)percentile.Inverse(input[1]);}
                        value=percentile.Value(false);break;
                    }
                    if(callbackStates is not null)
                    {
                        int end=Math.Clamp(hi+1,0,count),start=Math.Clamp(lo,0,count);
                        bool empty=spec.Frame=="GROUPS" && spec.Start.Direction==spec.End.Direction &&
                            (spec.Start.Direction==1 && startOffset.ToInteger()>endOffset.ToInteger() ||
                             spec.Start.Direction==-1 && startOffset.ToInteger()<endOffset.ToInteger());
                        if(empty)start=end=0;
                        // RANGE's FOLLOWING and PRECEDING/PRECEDING variants
                        // step before inverse (window.c bRPS/flush branches).
                        bool inverseFirst=spec.Frame!="RANGE" || spec.Start.Direction<=0 && spec.End.Direction>=0;
                        if(inverseFirst)while(removed<Math.Min(start,entered))
                        {foreach(var state in callbackStates)state.Inverse(removed);removed++;}
                        while(entered<end)
                        {
                            if(spec.Frame=="GROUPS" && spec.Start.Direction==1 && spec.End.Direction==1)
                            {
                                long group=Math.Max(0,peers![entered].Group-(endOffset.ToInteger()-startOffset.ToInteger()));
                                int removeTo=Math.Min(start,group>=starts!.Count?count:starts[(int)group]);
                                while(removed<removeTo){foreach(var state in callbackStates)state.Inverse(removed);removed++;}
                            }
                            foreach(var state in callbackStates)state.Step(entered);entered++;
                        }
                        while(removed<Math.Min(start,entered)){foreach(var state in callbackStates)state.Inverse(removed);removed++;}
                        // OP_AggValue runs once for a RANGE/GROUPS peer group,
                        // except the constant-empty GROUPS shortcut, which
                        // returns one freshly evaluated value for every row.
                        bool fresh=empty || i==0 || peers![i].Start!=peers[i-1].Start;
                        var output=rows[i].Row.WindowValues??=new();
                        foreach(var state in callbackStates)
                        {
                            if(fresh)state.Result=state.Aggregate.Value();
                            output[state.Call]=state.Result;
                        }
                        value=callbackStates[0].Result;break;
                    }
                    if(inverse)
                    {
                        int end=Math.Clamp(hi+1,0,count),start=Math.Clamp(lo,0,count);
                        // window.c steps incoming rows, then inverses rows leaving
                        // the frame. State persists even through an empty frame.
                        while(entered<end){var input=inputs![entered++];accumulator.Step(input);if(input.Type!=StorageClass.Null)included++;}
                        while(removed<Math.Min(start,entered)){var input=inputs![removed++];accumulator.Inverse(input);if(input.Type!=StorageClass.Null)included--;}
                        value=name=="count"?SqlValue.FromInteger(included):accumulator.Value(name);break;
                    }
                    bool Excluded(int at)=>spec.Exclude=="CURRENT ROW" && at==i || spec.Exclude=="GROUP" && at>=peers![i].Start && at<=peers[i].End ||
                        spec.Exclude=="TIES" && at!=i && at>=peers![i].Start && at<=peers[i].End;
                    if(name is "first_value" or "last_value" or "nth_value")
                    {
                        long nth=1;if(name=="nth_value")
                        {
                            SqlValue argument=Arg(i,1).ApplyAffinity(Affinity.Numeric);nth=argument.ToInteger();
                            if(nth<1 || argument.Type is not (StorageClass.Integer or StorageClass.Real) || SqlValue.Compare(argument,SqlValue.FromInteger(nth))!=0)
                                throw new EngineException(ResultCode.Error,"second argument to nth_value must be a positive integer");
                        }
                        value=SqlValue.Null;long framePosition=0;
                        for(int at=Math.Max(0,lo);at<=Math.Min(count-1,hi);at++)
                        {if(Excluded(at))continue;if(name=="last_value" || ++framePosition==nth){value=Arg(at,0);if(name!="last_value")break;}}
                    }
                    else if(name is "sum" or "avg" or "total" or "count")
                    {
                        SumAccumulator sum=default;long n=0;
                        for(int at=Math.Max(0,lo);at<=Math.Min(count-1,hi);at++)
                        {if(Excluded(at))continue;var input=Input(at);sum.Step(input);if(input.Type!=StorageClass.Null)n++;}
                        value=name=="count"?SqlValue.FromInteger(n):sum.Value(name);
                    }
                    else if(call.Function is null && !call.Distinct && call.AggregateOrder is not {Length:>0} &&
                        name is "json_group_array" or "json_group_object" or "jsonb_group_array" or "jsonb_group_object")
                    {
                        // window.c feeds prepared argument registers to xStep.
                        // Reuse the bound operands, keeping frame visits,
                        // exclusions, FILTER and argument order unchanged.
                        var json=new PumaDB.Json.JsonAggregate(name,Limits.ValueLength);
                        for(int at=Math.Max(0,lo);at<=Math.Min(count-1,hi);at++)
                        {
                            if(Excluded(at) || call.Filter is not null && ExpressionRuntime.Truth(EvaluateBound(prepared.Filter,call.Filter,rows[at].Row,bindings))!=true)continue;
                            json.Step(Arg(at,0),call.Arguments.Count>1?Arg(at,1):SqlValue.Null);
                        }
                        value=json.Value();
                    }
                    else
                    {
                        using var state=new QueryAggregate(this,aggregateCall,bindings,rows[i].Row,QueryMemoryBytes);
                        for(int at=Math.Max(0,lo);at<=Math.Min(count-1,hi);at++)if(!Excluded(at))state.Step(rows[at].Row);
                        value=state.Value();
                    }
                    break;
            }
            var current=rows[i];(current.Row.WindowValues ??= new())[call]=value;save?.Invoke(current.Sequence,current.Row);
            yield return current.Row;
        }
        }
        finally{Count(StatementStatus.SpillBytes,(peers?.SpillBytes??0)+(starts?.SpillBytes??0)+(inputs?.SpillBytes??0)+(managedInputs?.SpillBytes??0));}
        int Boundary(WindowBoundary bound,SqlValue offset,int current,bool start)
        {
            if(bound.Direction==-2) return 0;if(bound.Direction==2) return count-1;
            if(spec.Frame=="ROWS")
            {
                long distance=bound.Direction==0?0:Math.Min(offset.ToInteger(),int.MaxValue);
                return (int)Math.Clamp((long)current+bound.Direction*distance,-1,count);
            }
            if(spec.Frame=="GROUPS")
            {
                long target=(long)peers![current].Group+bound.Direction*Math.Min(offset.ToInteger(),int.MaxValue);
                if(target<0) return start?0:-1;if(target>=starts!.Count) return start?count:count-1;
                return start?starts[(int)target]:(target+1==starts.Count?count-1:starts[(int)target+1]-1);
            }
            if(bound.Direction==0) return start?peers![current].Start:peers![current].End;
            var currentKeys=rows[current].Keys;SqlValue key=currentKeys[0];
            bool preceding=bound.Direction<0,descending=spec.Order[0].Descending;
            bool numericKey=key.Type is StorageClass.Integer or StorageClass.Real;
            if(!preceding)rangeKey![0]=!numericKey?key:descending?SqlValue.Subtract(key,offset):SqlValue.Add(key,offset);
            // window.c advances its frame cursors monotonically. PRECEDING
            // does not consume future peer groups; text/NULL boundaries keep
            // their value instead of performing numeric arithmetic.
            ref int cursor=ref(start?ref rangeStart:ref rangeEnd);
            int end=bound.Direction<0?peers![current].End+1:count;
            while(cursor<end)
            {
                var candidate=rows[cursor].Keys;
                int compared;
                if(preceding)
                {
                    var value=candidate[0];bool numeric=value.Type is StorageClass.Integer or StorageClass.Real;
                    // windowCodeRangeTest adds the offset to the frame cursor
                    // for PRECEDING. Moving it to the current row changes REAL
                    // rounding near large INTEGERs. Its inclusive test also
                    // compares the unshifted value before numeric arithmetic.
                    if(start && numeric && CompareOrderKeys(candidate,currentKeys,spec.Order,collations,ConnectionEncoding)>=0)break;
                    rangeKey![0]=!numeric?value:descending?SqlValue.Subtract(value,offset):SqlValue.Add(value,offset);
                    compared=CompareOrderKeys(rangeKey,currentKeys,spec.Order,collations,ConnectionEncoding);
                }
                else
                {
                    if(!start && numericKey && CompareOrderKeys(candidate,currentKeys,spec.Order,collations,ConnectionEncoding)<=0){cursor++;continue;}
                    compared=CompareOrderKeys(candidate,rangeKey!,spec.Order,collations,ConnectionEncoding);
                }
                if(compared<0 || !start && compared==0)cursor++;else break;
            }
            return start?cursor:cursor-1;
        }
    }

    private SqlValue WindowOffset(WindowSpec spec,WindowBoundary bound,string position,SqlValue[] bindings)
    {
        if(bound.Offset is null)return SqlValue.FromInteger(0);
        var value=ExpressionRuntime.Evaluate(this,bound.Offset,null,bindings);
        // OP_Ge numeric comparison converts TEXT, but preserves an existing
        // REAL offset (including 1.0) for subsequent RANGE arithmetic.
        if(value.Type==StorageClass.Text)value=value.ApplyAffinity(Affinity.Numeric);
        if(value.Type is not (StorageClass.Integer or StorageClass.Real) || value.ToReal()<0 ||
            spec.Frame!="RANGE" && SqlValue.Compare(value,SqlValue.FromInteger(value.ToInteger()))!=0)
            throw new EngineException(ResultCode.Error,"frame "+position+" offset must be a non-negative "+(spec.Frame=="RANGE"?"number":"integer"));
        return value;
    }

    private sealed record ManagedWindowState(CallExpression Call,SpillableList<SqlValue[]> Inputs,ManagedAggregate Aggregate)
    {
        internal SqlValue Result;
        internal void Step(int at){var input=Inputs[at];if(input[0].Integer!=0)Aggregate.Step(input.AsSpan(1));}
        internal void Inverse(int at){var input=Inputs[at];if(input[0].Integer!=0)Aggregate.Inverse(input.AsSpan(1));}
    }

    private IEnumerable<SqlRow> EvaluateManagedWindowGroup(PreparedWindow[] windows,int first,int last,
        IReadOnlyList<WindowRow> rows,SqlValue[] bindings,int outputLimit,Action<int,SqlRow>? save)
    {
        var states=new ManagedWindowState[last-first+1];
        try
        {
            // window.c links compatible calls in reverse expression order and
            // invokes every xInverse/xStep before the corresponding xValue.
            for(int i=0;i<states.Length;i++)
            {
                var call=windows[last-i].Call;
                var aggregate=new ManagedAggregate(this,call);
                var inputs=new SpillableList<SqlValue[]>(Math.Max(1024,QueryMemoryBytes/states.Length),Options.Vfs,v=>v,v=>v,v=>32+QueryMemory.ValueBytes(v));
                states[i]=new(call,inputs,aggregate);
            }
            for(int at=0;at<rows.Count;at++)
                for(int i=0;i<states.Length;i++)
                {
                    var prepared=windows[last-i];var call=prepared.Call;var row=rows[at].Row;
                    bool included=call.Filter is null || ExpressionRuntime.Truth(EvaluateBound(prepared.Filter,call.Filter,row,bindings))==true;
                    var values=new SqlValue[call.Arguments.Count+1];values[0]=SqlValue.FromInteger(included?1:0);
                    if(included)for(int argument=0;argument<call.Arguments.Count;argument++)
                        values[argument+1]=EvaluateBound(prepared.Arguments[argument],call.Arguments[argument],row,bindings).OwnedCopy();
                    states[i].Inputs.Add(values);
                }
            foreach(var row in EvaluateWindowPartition(windows[last],rows,bindings,outputLimit,save,states))yield return row;
        }
        finally
        {
            foreach(var state in states)
                if(state is not null)
                {
                    Count(StatementStatus.SpillBytes,state.Inputs.SpillBytes);
                    try{state.Aggregate.Dispose();}finally{state.Inputs.Dispose();}
                }
        }
    }

    private IEnumerable<SqlRow> EvaluateManagedRowsWindow(PreparedWindow prepared,IReadOnlyList<WindowRow> rows,
        ManagedWindowState[] states,SqlValue startOffset,SqlValue endOffset,
        int outputLimit,Action<int,SqlRow>? save)
    {
        var call=prepared.Call;var spec=call.WindowSpec!;
        int count=rows.Count,entered=0,removed=0,startDirection=spec.Start.Direction,endDirection=spec.End.Direction;
        long startDistance=startDirection==0?0:startOffset.ToInteger();
        long endDistance=endDirection==0?0:endOffset.ToInteger();
        bool alwaysEmpty=startDirection==endDirection &&
            (startDirection==1 && startDistance>endDistance || startDirection==-1 && startDistance<endDistance);
        // SQLite compares/subtracts full 64-bit frame offsets. Only cursor
        // positions may be clipped: clipping offsets first changes observable
        // step/inverse order, including whether an accumulator is created.
        long followingGap=endDistance-startDistance;
        long startPositionDistance=Math.Min(startDistance,int.MaxValue),endPositionDistance=Math.Min(endDistance,int.MaxValue);
        for(int i=0;i<count;i++)
        {
            var current=rows[i];if(outputLimit>0 && current.Sequence>=outputLimit)continue;
            Tick();
            int start=Math.Clamp(RowsBoundary(startDirection,startPositionDistance,i,count),0,count);
            int end=Math.Clamp(RowsBoundary(endDirection,endPositionDistance,i,count)+1,0,count);
            if(alwaysEmpty)start=end=0;
            // Inverse for the previous result precedes the incoming step.
            // The second removal also covers empty frames and skipped output
            // positions. Callback order and exceptions remain observable.
            while(removed<Math.Min(start,entered)){foreach(var state in states)state.Inverse(removed);removed++;}
            if(startDirection==1 && endDirection==1)
            {
                // For FOLLOWING/FOLLOWING, window.c subtracts the start
                // offset from the end register. Its initial fill interleaves
                // inverse calls before the first visible result too.
                while(entered<end)
                {
                    int removeTo=(int)Math.Min(start,Math.Max(0,entered-followingGap));
                    while(removed<removeTo){foreach(var state in states)state.Inverse(removed);removed++;}
                    foreach(var state in states)state.Step(entered);entered++;
                }
            }
            else while(entered<end){foreach(var state in states)state.Step(entered);entered++;}
            while(removed<Math.Min(start,entered)){foreach(var state in states)state.Inverse(removed);removed++;}
            current.Row.WindowValues??=new();
            foreach(var state in states)current.Row.WindowValues[state.Call]=state.Aggregate.Value();
            save?.Invoke(current.Sequence,current.Row);
            yield return current.Row;
        }
    }
    private static int RowsBoundary(int direction,long distance,int current,int count)
        =>direction==-2?0:direction==2?count-1:(int)Math.Clamp(current+direction*distance,-1L,count);
}
