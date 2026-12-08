using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed record PreparedAggregates(CallExpression[] Calls,(CallExpression Duplicate,CallExpression Original)[] Aliases,bool MinMax,bool FirstRowFlag)
    {internal DistinctStrategy[]? Distinct;}
    private static bool AggregateCall(CallExpression call)=>call.AggregateOwnerDepth==0 && !call.IsWindow &&
        call.Window.Count==0 && call.FunctionInfo is {Scalar:false};
    private PreparedAggregates PrepareAggregates(SelectPlan plan)
    {
        if(plan.PreparedAggregates is { } prepared)return prepared;
        List<CallExpression> calls=[];List<(CallExpression,CallExpression)>? aliases=null;
        var seen=new HashSet<CallExpression>(ReferenceEqualityComparer.Instance);
        void Add(CallExpression call)
        {
            if(!seen.Add(call))return;
            // Every call collected here belongs to this SELECT. Its original
            // lexical distance may differ after resolveAlias copied it into a
            // subquery; that distance must not duplicate the accumulator or
            // volatile argument evaluation. Nested expressions still compare
            // their own owner depths normally.
            foreach(var previous in calls)if(SameAggregateExpression(call,previous,plan,matchOwner:false)){(aliases??=[]).Add((call,previous));return;}
            calls.Add(call);
        }
        void Visit(SqlExpression expression)
        {
            if(expression is CallExpression call && AggregateCall(call)){Add(call);return;}
            foreach(var child in QueryChildren(expression))Visit(child);
        }
        foreach(var column in plan.Columns)Visit(column);
        foreach(var order in plan.Order)Visit(order.Expression);
        if(plan.Having is not null)Visit(plan.Having);
        foreach(var call in plan.OuterAggregates)Add(call);
        bool minMax=false,unfiltered=false;
        foreach(var call in calls)if(call.Function is null && call.Name.ToLowerInvariant() is "min" or "max"){minMax=true;unfiltered|=call.Filter is null;}
        return plan.PreparedAggregates=new(calls.ToArray(),aliases?.ToArray()??[],minMax,plan.GroupBy.Length!=0 || !unfiltered);
    }
    private static IEnumerable<CallExpression> AggregateCalls(SqlExpression expression)
    {
        if(expression is CallExpression call && AggregateCall(call)) {yield return call;yield break;}
        foreach(var child in QueryChildren(expression))foreach(var nested in AggregateCalls(child))yield return nested;
    }
    private sealed class QueryAggregate : IDisposable
    {
        private readonly Database _db;
        private readonly CallExpression _call;
        private readonly SqlValue[] _bindings;
        private readonly AggregateAccumulator _state;
        private readonly ManagedAggregate? _managed;
        private readonly SqlValue[]? _arguments;
        private readonly BoundExpression?[]? _boundArguments;
        private readonly int[]? _argumentColumns;
        private readonly SqlValue[]? _inputValues;
        private readonly int _directArgumentsStart=-1;
        private readonly IDisposable? _distinct;
        private readonly RecordSorter? _sorter;
        private readonly bool _star;
        private readonly BoundExpression? _argument, _separator, _filter;
        internal bool SelectsRow { get; }
        internal bool Filtered=>_call.Filter is not null;
        private static readonly SqlValue Comma=SqlValue.FromText(",");
        internal QueryAggregate(Database db,CallExpression call,SqlValue[] bindings,SqlRow metadata,long budget,SelectPlan? plan=null,SqlValue[]? inputValues=null,DistinctStrategy distinct=DistinctStrategy.Unordered)
        {
            _db=db;_call=call;_bindings=bindings;
            _argument=call.Arguments.Count>0?plan?.BoundOperands?.GetValueOrDefault(call.Arguments[0]):null;
            _separator=call.Arguments.Count>1?plan?.BoundOperands?.GetValueOrDefault(call.Arguments[1]):null;
            _filter=call.Filter is null?null:plan?.BoundOperands?.GetValueOrDefault(call.Filter);
            string name=call.Name.ToLowerInvariant();
            SelectsRow=call.Function is null && name is "min" or "max";
            _star=call.Function is null && name=="count" && (call.Arguments.Count==0 || call.Arguments[0] is NameExpression {Parts:var parts} && parts[^1]=="*");
            var collation=_star || call.Arguments.Count==0?BuiltinCollation.Binary:ExpressionRuntime.CollationOf(call.Arguments[0],metadata);
            _state=new(name,collation,db.Limits[LimitCategory.Length],db.ConnectionEncoding);
            if(call.Function is not null){_managed=new(db,call);_arguments=new SqlValue[call.Arguments.Count];_boundArguments=call.Arguments.Select(a=>plan?.BoundOperands?.GetValueOrDefault(a)).ToArray();}
            if(inputValues is not null && _boundArguments is not null)
            {
                // OP_AggStep reads argument registers. Only the fused scans
                // provide this execution-owned, fixed logical column frame;
                // joins, computed arguments and outer references keep binding.
                var columns=new int[_boundArguments.Length];
                for(int i=0;i<columns.Length;i++)columns[i]=_boundArguments[i]?.SingleColumn(metadata)??-1;
                if(Array.TrueForAll(columns,column=>column>=0))
                {
                    _argumentColumns=columns;_inputValues=inputValues;
                    int start=columns.Length==0?0:columns[0];bool contiguous=true;
                    for(int i=1;i<columns.Length;i++)if(columns[i]!=start+i){contiguous=false;break;}
                    if(contiguous)_directArgumentsStart=start;
                }
            }
            if(call.Distinct)_distinct=distinct switch
            {
                DistinctStrategy.Unique=>null,
                DistinctStrategy.Adjacent=>new AdjacentAggregateDistinct(collation,db.ConnectionEncoding),
                _=>new EphemeralKeySet([collation],budget,db.Options.Vfs,db.QuerySpillReporter)
            };
            // expr.c ignores aggregate ORDER BY for NEEDCOLL min/max. Apart
            // from saving a sorter, stepping here selects the correct bare row.
            if(!SelectsRow && call.AggregateOrder is {Length:>0} order)
            {
                var collations=order.Select(o=>ExpressionRuntime.CollationOf(o.Expression,metadata)).ToArray();
                _sorter=new(db.Options.Vfs??PlatformVfs.Default,budget,db.Limits[LimitCategory.WorkerThreads],
                    new QueryOrderComparer(order,collations,db.ConnectionEncoding));
            }
        }
        internal bool? Step(SqlRow row)
        {
            if(_call.Filter is not null && ExpressionRuntime.Truth(_db.EvaluateBound(_filter,_call.Filter,row,_bindings))!=true)return null;
            if(_managed is not null)
            {
                // AggStep's argv points at existing input registers. A plain
                // contiguous argument range can borrow this execution's row
                // directly; DISTINCT and ordered steps retain their own keys.
                if(_directArgumentsStart>=0 && _distinct is null && _sorter is null)
                {WorkDiagnostics.Count(WorkCounter.DirectAggregateArguments,_arguments!.Length);_managed.Step(_inputValues.AsSpan(_directArgumentsStart,_arguments!.Length));return false;}
                var arguments=_arguments!;
                WorkDiagnostics.Count(WorkCounter.CopiedAggregateArguments,arguments.Length);
                if(_argumentColumns is { } columns)
                    for(int i=0;i<columns.Length;i++)arguments[i]=_inputValues![columns[i]];
                else
                    for(int i=0;i<arguments.Length;i++)arguments[i]=_db.EvaluateBound(_boundArguments![i],_call.Arguments[i],row,_bindings);
                if(_distinct is not null)
                {
                    if(_distinct is AdjacentAggregateDistinct adjacent)
                    {if(!adjacent.Add(arguments[0]))return null;}
                    else
                    {
                        var set=(EphemeralKeySet)_distinct;
                        if(set.Contains(arguments))return null;
                        // Argument registers are overwritten by the next step.
                        // DISTINCT must retain independent keys (OP_IdxInsert).
                        var key=new SqlValue[arguments.Length];
                        for(int i=0;i<key.Length;i++)key[i]=arguments[i].OwnedCopy();
                        set.Add(key);
                    }
                }
                if(_sorter is null)_managed.Step(arguments);
                else AddOrdered(row,arguments);
                return false;
            }
            SqlValue value=_star?SqlValue.FromInteger(1):_db.EvaluateBound(_argument,_call.Arguments[0],row,_bindings);
            if(_distinct is not null && !(_distinct is AdjacentAggregateDistinct adjacentKey?
                adjacentKey.Add(value):((EphemeralKeySet)_distinct).Add([value])))return null;
            SqlValue separator=_call.Arguments.Count>1?_db.EvaluateBound(_separator,_call.Arguments[1],row,_bindings):Comma;
            if(_sorter is null)return _state.Step(value,separator);
            AddOrdered(row,[value,separator]);return false;
        }
        private void AddOrdered(SqlRow row,ReadOnlySpan<SqlValue> arguments)
        {
            // select.c buffers only ORDER BY aggregates. Keeping lambdas that
            // capture row inside Step allocated a closure even without a sorter.
            var order=_call.AggregateOrder!;var keys=new SqlValue[order.Length];
            for(int i=0;i<keys.Length;i++)keys[i]=ExpressionRuntime.Evaluate(_db,order[i].Expression,row,_bindings);
            var values=new SqlValue[arguments.Length];
            for(int i=0;i<values.Length;i++)values[i]=arguments[i].OwnedCopy();
            _sorter!.Add(keys,values);
        }
        internal SqlValue Value()
        {
            if(_managed is not null){if(_sorter is not null)foreach(var entry in _sorter.Read())_managed.Step(entry.Values);return _managed.Finish();}
            if(_sorter is not null)foreach(var entry in _sorter.Read())_state.Step(entry.Values[0],entry.Values[1]);
            return _state.Value();
        }
        public void Dispose(){try{_managed?.Dispose();_sorter?.Dispose();}finally{_distinct?.Dispose();if(_sorter is not null)_db.Count(StatementStatus.SpillBytes,_sorter.SpillBytes);}}
    }
    private bool TryAggregateRows(SelectPlan plan,SqlValue[] bindings,SqlRow? outer,out List<SqlRow> output)
    {
        output=[];if(HasQueryWindows(plan))return false;
        output=AggregateRows(plan,bindings,outer).ToList();return true;
    }
    private IEnumerable<SqlRow> AggregateRows(SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        // Keep shortcut dispatch outside the general row iterator. Its state
        // machine handles every FTS/virtual/callback aggregate input row.
        return plan.BindingState?.AggregateShortcut is { } shortcut?
            ShortcutRows(plan,shortcut,bindings,outer):GeneralAggregateRows(plan,bindings,outer);
    }
    private IEnumerable<SqlRow> ShortcutRows(SelectPlan plan,AggregateShortcut shortcut,SqlValue[] bindings,SqlRow? outer)
    {yield return ReadAggregateShortcut(plan,shortcut,bindings,outer);}
    private IEnumerable<SqlRow> GeneralAggregateRows(SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        var prepared=PrepareAggregates(plan);var calls=prepared.Calls;
        var paths=QueryPaths(plan);bool single=paths.Length==1;var path=single?paths[0]:null;
        var predicate=QueryPredicate(plan,paths);
        bool empty=predicate is LiteralExpression constant && ExpressionRuntime.Truth(constant.Value)!=true;
        if(empty && plan.GroupBy.Length!=0)yield break;
        var local=QueryMetadata(plan);var metadata=outer is null?local:new SqlRow(local.Parts,outer);
        var groupCollations=plan.GroupBy.Select(e=>ExpressionRuntime.CollationOf(e,metadata)).ToArray();
        // A retained hash prefix and its spilled tail must share the sorter's
        // connection encoding, including UTF-16 BINARY byte order.
        var groups=new QueryKeyComparer(groupCollations,ConnectionEncoding);
        bool ordered=plan.GroupBy.Length==0 || single && (plan.BindingState?.Properties?.GroupContiguous??QueryGroupContiguous(path!,plan.GroupBy,metadata));
        bool reverse=single && (path!.Extremum?path.ExtremumReverse:plan.BindingState?.Properties?.Reverse==true);
        OrderTerm[]? groupOrder=!ordered && plan.Order.Length!=0 && plan.BindingState?.Properties?.OrderPrefix==plan.Order.Length?plan.Order:null;
        if(!empty && !ordered && single && plan.BindingState?.Properties?.PreferGroupSort!=true && QueryMemoryBytes>=4096 && !groups.HasCustom && !prepared.MinMax && CanScanAggregate(path!) &&
            (predicate is null || plan.BoundPredicate is not null) && (path!.ResidualOn is null || plan.BoundSourceOn is not null) &&
            plan.BoundGroup is { } keys && Array.TrueForAll(keys,k=>k is not null) &&
            BindScanAggregates(plan,prepared,metadata,bindings) is { } hashStates && Array.TrueForAll(hashStates,s=>s.Percentile is null))
        {
            foreach(var row in HashAggregateRows(plan,path!,prepared,hashStates,bindings,metadata,outer,predicate,groups,groupCollations,groupOrder))yield return row;
            yield break;
        }
        using var sorter=ordered?null:new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[LimitCategory.WorkerThreads],
            new QueryOrderComparer(groupOrder??plan.GroupBy.Select(e=>new OrderTerm(e,false,null)).ToArray(),groupCollations,ConnectionEncoding));
        var layout=sorter is null?null:AggregateRowLayout(metadata,paths);
        bool transient=!empty && sorter is null && single && (path!.RequiredColumns is not null || path.Virtual is not null && !path.Table!.Virtual!.Table.UsesManagedCallbacks) &&
            (predicate is null || plan.BoundPredicate is not null || path.Virtual is { } virtualPlan && Conjuncts(predicate).All(virtualPlan.Omitted.Contains)) && (path.ResidualOn is null || plan.BoundSourceOn is not null) &&
            (plan.GroupBy.Length==0 || plan.BoundGroup is { } group && Array.TrueForAll(group,g=>g is not null)) &&
            Array.TrueForAll(calls,c=>c.AggregateOrder is not {Length:>0} && (c.Filter is null || plan.BoundOperands?.GetValueOrDefault(c.Filter) is not null) &&
                c.Arguments.All(a=>a is NameExpression {Parts:var parts} && parts[^1]=="*" || plan.BoundOperands?.GetValueOrDefault(a) is not null));
        if(transient && plan.GroupBy.Length==0 && !prepared.MinMax && path is {Index:null,Virtual:null,Alternatives:null} && !path.Search)
        {
            if(predicate is null && path.ResidualOn is null && BindColumnPercentiles(plan,path,prepared,metadata,bindings) is { } percentiles)
            {yield return AggregateTableColumnPercentiles(path,prepared,outer,percentiles);yield break;}
        }
        if(transient && !prepared.MinMax && path is {Index:not null,Covering:true,Virtual:null,Alternatives:null} && !path.Search)
        {
            if(predicate is null && path.ResidualOn is null && path.IndexPredicate is null &&
                BindColumnPercentiles(plan,path,prepared,metadata,bindings) is { } percentiles &&
                BindPercentileGroups(plan,path,metadata) is { } groupColumns)
            {
                if(groupColumns.Length==0)yield return AggregateColumnPercentileScan(path,prepared,outer,percentiles);
                else foreach(var row in AggregateColumnPercentiles(path,prepared,outer,percentiles,groupColumns,groups,reverse))yield return row;
                yield break;
            }
        }
        if(transient && ordered && !prepared.MinMax && (!reverse || path!.Index is not null) && CanScanAggregate(path!) &&
            BindScanAggregates(plan,prepared,metadata,bindings) is { } scanStates)
        {
            foreach(var row in AggregateScanRows(plan,path!,prepared,scanStates,bindings,metadata,outer,predicate,groups))yield return row;
            yield break;
        }
        if(transient && plan.GroupBy.Length==0 && !prepared.MinMax && path is {Index:null,Virtual:null,Alternatives:null} && !path.Search)
        {yield return AggregateTableScan(plan,path,prepared,bindings,metadata,outer,predicate);yield break;}
        if(transient && plan.GroupBy.Length==0 && !prepared.MinMax && path is {Index:not null,Covering:true,Virtual:null,Alternatives:null} && !path.Search)
        {yield return AggregateCoveringScan(plan,path,prepared,bindings,metadata,outer,predicate);yield break;}
        SqlRow Retain(SqlRow row)=>transient?SqlRow.Single(path!.Table!.Table,row.RowId,(SqlValue[])row.Values.Clone(),path.Source.Alias,outer):row;
        // select.c keeps current and previous GROUP BY keys in registers.
        // Ordered input consumes these cells immediately; sorter runs still
        // receive independent arrays because they retain every input key.
        var groupRegisters=sorter is null?plan.GroupBy.Length==0?[]:new SqlValue[plan.GroupBy.Length]:null;
        IEnumerable<(SqlRow Row,SqlValue[] Key)> Inputs()
        {
            if(empty)yield break;
            foreach(var row in single?AccessIterator(path!,bindings,outer,outer,transient:transient,reverseIndex:reverse):QueryInputIterator(plan,bindings,outer))
            {
                Tick();if(single && !path!.Search)Count(StatementStatus.FullScanSteps);
                if(single && path!.ResidualOn is not null && ExpressionRuntime.Truth(EvaluateBound(plan.BoundSourceOn,path.ResidualOn,row,bindings))!=true)continue;
                if(predicate is not null && ExpressionRuntime.Truth(EvaluateBound(plan.BoundPredicate,predicate,row,bindings))!=true)continue;
                SqlValue[] key=groupRegisters??new SqlValue[plan.GroupBy.Length];
                for(int i=0;i<key.Length;i++)key[i]=EvaluateBound(plan.BoundGroup?[i],plan.GroupBy[i],row,bindings);
                if(sorter is null)
                {
                    yield return(row,key);
                    // where.c/sqlite3WhereMinMaxOptEarlyOut stops after the
                    // first qualifying ordered input. The existing accumulator
                    // still owns bare columns, aliases and result expressions.
                    if(single && path!.Extremum)yield break;
                }
                else sorter.Add(key,layout!.Pack(row));
            }
            if(sorter is not null)
            {
                Count(StatementStatus.Sorts);
                foreach(var entry in sorter.Read())yield return(layout!.Unpack(entry.Values,outer),entry.Keys);
            }
        }
        QueryAggregate[]? states=null;SqlRow representative=metadata;SqlValue[]? previous=sorter is null?plan.GroupBy.Length==0?[]:new SqlValue[plan.GroupBy.Length]:null;
        var retainedGroups=plan.GroupBy.Select((expression,index)=>(expression,index)).Where(g=>UnsafeRewrite(g.expression)).ToArray();
        bool minMax=prepared.MinMax,firstRowFlag=prepared.FirstRowFlag;
        bool skipRow=false;
        SqlRow Finish()
        {
            representative.AggregateValues=new(ReferenceEqualityComparer.Instance);
            for(int i=0;i<calls.Length;i++)representative.AggregateValues.Add(calls[i],states![i].Value());
            foreach(var alias in prepared.Aliases)representative.AggregateValues.Add(alias.Duplicate,representative.AggregateValues[alias.Original]);
            // select.c's aggregate column registers reuse the GROUP BY key.
            // Re-evaluating a volatile expression here can change its group.
            foreach(var (expression,index) in retainedGroups)CacheGroupValue(plan,representative,expression,previous![index].OwnedCopy());
            foreach(var state in states!)state.Dispose();states=null;return representative;
        }
        try
        {
            foreach(var input in Inputs())
            {
                bool firstRow=states is null || !groups.Equals(previous,input.Key);
                if(firstRow)
                {
                    if(states is not null)yield return Finish();representative=Retain(input.Row);
                    if(sorter is null)input.Key.CopyTo(previous!,0);else previous=input.Key;
                    states=CreateAggregateStates(plan,calls,bindings,metadata);
                    skipRow=false;
                }
                // select.c updateAccumulator shares regHit across min/max
                // calls. FILTER can preset it; DISTINCT can skip updating it;
                // each executed min/max overwrites it (OP_CollSeq/AggStep).
                for(int i=0;i<states!.Length;i++)
                {
                    var state=states[i];
                    if(state.SelectsRow && state.Filtered && firstRowFlag)skipRow=!firstRow;
                    bool? selected=state.Step(input.Row);
                    if(state.SelectsRow && selected.HasValue)skipRow=!selected.Value;
                }
                if(minMax && !skipRow && !firstRow)representative=Retain(input.Row);
            }
            if(states is null && plan.GroupBy.Length==0)
            {
                // Only an empty aggregate needs a synthetic NULL input row.
                // Metadata is immutable and must never receive result state.
                representative=new(metadata.Parts.Select(p=>new RowPart(p.Table,p.Alias,0,new SqlValue[p.Table.Columns.Count]){NullExtended=true}).ToArray(),outer);
                states=CreateAggregateStates(plan,calls,bindings,metadata);
            }
            if(states is not null)yield return Finish();
        }
        finally
        {
            if(states is not null)foreach(var state in states)state.Dispose();
            if(sorter is not null)Count(StatementStatus.SpillBytes,sorter.SpillBytes);
        }
    }
    private void CacheGroupValue(SelectPlan plan,SqlRow row,SqlExpression expression,SqlValue value)
    {
        (row.AggregateValues??=new(ReferenceEqualityComparer.Instance))[expression]=value;
        void Visit(SqlExpression item)
        {
            if(SameAggregateExpression(item,expression,plan)){row.AggregateValues[item]=value;return;}
            foreach(var child in QueryChildren(item))Visit(child);
        }
        foreach(var column in plan.Columns)Visit(column);
        foreach(var order in plan.Order)Visit(order.Expression);
        if(plan.Having is not null)Visit(plan.Having);
    }
    private QueryAggregate[] CreateAggregateStates(SelectPlan plan,CallExpression[] calls,SqlValue[] bindings,SqlRow metadata,SqlValue[]? inputValues=null)
    {
        var states=new QueryAggregate[calls.Length];int created=0;
        try
        {
            for(;created<states.Length;created++)states[created]=new(this,calls[created],bindings,metadata,QueryMemoryBytes/Math.Max(1,calls.Length),plan,inputValues,
                plan.PreparedAggregates?.Distinct?[created]??DistinctStrategy.Unordered);
            return states;
        }
        catch{for(int i=0;i<created;i++)states[i].Dispose();throw;}
    }
    private SqlRow AggregateTableScan(SelectPlan plan,QueryAccess path,PreparedAggregates prepared,SqlValue[] bindings,SqlRow metadata,SqlRow? outer,SqlExpression? predicate)
    {
        // select.c emits Column/AggStep inside the table loop for ungrouped
        // aggregates. Consume one private row frame directly, avoiding the
        // access/input/group iterator layers when no grouping or min/max bare
        // row selection is required. Other access plans keep the general loop.
        var target=path.Table!;MarkSchemaRead(target.Schema);
        var tree=target.Schema.Tree;var encoding=tree.Encoding;
        var values=new SqlValue[target.Table.Columns.Count];
        var row=SqlRow.Single(target.Table,0,values,path.Source.Alias,outer);
        SqlRow? representative=null;QueryAggregate[]? states=null;
        try
        {
            var cursor=tree.CreateReadCursor(target.Table.RootPage);
            bool found=cursor.SeekPosition(long.MinValue);
            while(found)
            {
                Tick();Count(StatementStatus.FullScanSteps);
                var record=cursor.CurrentRecord(out long rowid);
                var decoded=DecodeAccessRow(path,record,rowid,encoding,values);
                if(!ReferenceEquals(decoded,values))decoded.CopyTo(values,0);
                row.Parts[0].RowId=rowid;
                if((path.ResidualOn is null || ExpressionRuntime.Truth(EvaluateBound(plan.BoundSourceOn,path.ResidualOn,row,bindings))==true) &&
                    (predicate is null || ExpressionRuntime.Truth(EvaluateBound(plan.BoundPredicate,predicate,row,bindings))==true))
                {
                    if(states is null)
                    {
                        representative=SqlRow.Single(target.Table,rowid,(SqlValue[])values.Clone(),path.Source.Alias,outer);
                        states=CreateAggregateStates(plan,prepared.Calls,bindings,metadata,values);
                    }
                    foreach(var state in states)state.Step(row);
                }
                // Application callbacks may run SQL using another statement.
                found=cursor.IsCurrent?cursor.NextPosition():rowid!=long.MaxValue && cursor.SeekPosition(rowid+1);
            }
            representative??=SqlRow.Single(target.Table,0,new SqlValue[values.Length],path.Source.Alias,outer);
            states??=CreateAggregateStates(plan,prepared.Calls,bindings,metadata);
            representative.AggregateValues=new(ReferenceEqualityComparer.Instance);
            for(int i=0;i<states.Length;i++)representative.AggregateValues.Add(prepared.Calls[i],states[i].Value());
            foreach(var alias in prepared.Aliases)representative.AggregateValues.Add(alias.Duplicate,representative.AggregateValues[alias.Original]);
            return representative;
        }
        finally{if(states is not null)foreach(var state in states)state.Dispose();}
    }

    private SqlRow AggregateCoveringScan(SelectPlan plan,QueryAccess path,PreparedAggregates prepared,SqlValue[] bindings,SqlRow metadata,SqlRow? outer,SqlExpression? predicate)
    {
        // select.c emits Column/AggStep directly against a covering index too.
        // Retain a complete key for restoration after reentrant callbacks, but
        // reuse the logical row and avoid the access/input/group iterators.
        var target=path.Table!;MarkSchemaRead(target.Schema);
        var tree=target.Schema.Tree;var encoding=tree.Encoding;
        var cells=new SqlValue[path.Fields.Length];
        var values=new SqlValue[path.ValueCount];
        var row=SqlRow.Single(target.Table,0,values,path.Source.Alias,outer);
        var indexRow=path.IndexPredicate is null?null:SqlRow.Single(target.Table,0,cells,path.Source.Alias);
        var cursor=tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
        SqlRow? representative=null;QueryAggregate[]? states=null;
        try
        {
            bool found=cursor.Seek([]);
            while(found)
            {
                Tick();Count(StatementStatus.FullScanSteps);
                if(RecordCodec.DecodeInto(cursor.CurrentRecord(),cells,encoding)!=cells.Length)
                    throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
                long rowid=cells[^1].ToInteger();
                if(path.IndexPredicate is null || ExpressionRuntime.Truth(path.IndexPredicate.Evaluate(indexRow!,bindings))==true)
                {
                    for(int i=0;i<path.IndexColumns.Length;i++)if(path.IndexColumns[i]>=0)values[path.IndexColumns[i]]=cells[i];
                    CopyIndexExpressions(path,cells,values);
                    foreach(int i in path.RealColumns)if(values[i].Type==StorageClass.Integer)values[i]=SqlValue.FromReal(values[i].Integer);
                    if(target.Table.RowidAlias>=0)values[target.Table.RowidAlias]=SqlValue.FromInteger(rowid);
                    row.Parts[0].RowId=rowid;
                    if((path.ResidualOn is null || ExpressionRuntime.Truth(EvaluateBound(plan.BoundSourceOn,path.ResidualOn,row,bindings))==true) &&
                        (predicate is null || ExpressionRuntime.Truth(EvaluateBound(plan.BoundPredicate,predicate,row,bindings))==true))
                    {
                        if(states is null)
                        {
                            representative=SqlRow.Single(target.Table,rowid,(SqlValue[])values.Clone(),path.Source.Alias,outer);
                            states=CreateAggregateStates(plan,prepared.Calls,bindings,metadata,values);
                        }
                        foreach(var state in states)state.Step(row);
                    }
                }
                found=cursor.IsCurrent?cursor.Next():cursor.Seek(cells,afterPrefix:true);
            }
            representative??=SqlRow.Single(target.Table,0,new SqlValue[values.Length],path.Source.Alias,outer);
            states??=CreateAggregateStates(plan,prepared.Calls,bindings,metadata);
            representative.AggregateValues=new(ReferenceEqualityComparer.Instance);
            for(int i=0;i<states.Length;i++)representative.AggregateValues.Add(prepared.Calls[i],states[i].Value());
            foreach(var alias in prepared.Aliases)representative.AggregateValues.Add(alias.Duplicate,representative.AggregateValues[alias.Original]);
            return representative;
        }
        finally{if(states is not null)foreach(var state in states)state.Dispose();}
    }
}
