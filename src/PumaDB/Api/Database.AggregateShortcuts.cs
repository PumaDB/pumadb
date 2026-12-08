using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal record AggregateShortcut(CallExpression Call,uint CountRoot,bool Reverse,int Column=-1);
    internal readonly record struct CountSource(DatabaseSchema Schema,uint Root,string Name);
    internal sealed record CountViewShortcut(CallExpression CountCall,CountSource[] Sources):AggregateShortcut(CountCall,0,false);
    internal sealed record DeferredAggregateShortcut(CallExpression Aggregate,DeferredRecordProjection Input):AggregateShortcut(Aggregate,0,false);
    private Action? _countTick;
    private CallExpression? ShortcutCall(SelectPlan plan)
    {
        if(!plan.Aggregate || plan.GroupBy.Length!=0 || plan.Having is not null || plan.OuterAggregates.Length!=0 ||
            plan.Columns is not [CallExpression {Function:null,Filter:null,IsWindow:false,AggregateOwnerDepth:0} call] ||
            call.AggregateOrder is {Length:>0} || plan.Sources.Length!=1 || HasQueryWindows(plan))return null;
        return call;
    }
    private CallExpression? OrderedAggregateCall(SelectPlan plan)
    {
        // select.c selects min/max ordering from the single accumulator,
        // even when the result also contains bare columns or scalar wrappers.
        // Keep the one-value shortcut separate from general result projection.
        if(!plan.Aggregate || plan.GroupBy.Length!=0 || plan.Having is not null ||
            plan.OuterAggregates.Length!=0 || plan.Sources.Length!=1 || HasQueryWindows(plan))return null;
        return PrepareAggregates(plan).Calls is [CallExpression {Function:null,Filter:null} call] &&
            call.AggregateOrder is not {Length:>0}?call:null;
    }
    private static bool CountStar(CallExpression call)=>SchemaNames.Equal(call.Name,"count") && !call.Distinct &&
        (call.Arguments.Count==0 || call.Arguments is [NameExpression {Parts:var parts}] && parts[^1]=="*");
    private bool IsExtremum(SelectPlan plan,CallExpression? call)
    {
        if(call is null || !SchemaNames.Equal(call.Name,"min") && !SchemaNames.Equal(call.Name,"max") || call.Arguments.Count!=1 ||
            plan.Where is not null && UnsafeRewrite(plan.Where) || plan.Sources[0].On is { } on && UnsafeRewrite(on))return false;
        return true;
    }
    private bool SelectExtremum(QueryAccess path,CallExpression call,BuiltinCollation collation)
    {
        if(path.Alternatives is not null || path.SkipColumns!=0 || path.Equality.Any(c=>c.Operator=="IN"))return false;
        var table=path.Table!;var argument=call.Arguments[0];bool maximum=SchemaNames.Equal(call.Name,"max");
        int expressionKey=-1;
        if(StripCollation(argument) is not NameExpression)
        {
            // Covering-expression preparation already proved locality and
            // exact expression identity. Reuse that key instead of walking
            // and comparing the same expression for every index candidate.
            if(!path.Covering || path.ExpressionOutputs is not { } outputs)return false;
            foreach(var output in outputs)
                if(ReferenceEquals(output.Expression,argument)){expressionKey=output.Key;break;}
            if(expressionKey<0)return false;
        }
        else if(!LocalOrder(argument,table,path.Source))return false;
        if(path.Index is null)
        {
            if(table.Table.WithoutRowid || StripCollation(argument) is not NameExpression name || !IsRowid(table.Table,name.Parts[^1]))return false;
            path.ExtremumReverse=maximum;return path.Extremum=true;
        }
        if(Statistics(table.Schema).Unordered.Contains(path.Index.Name))return false;
        for(int i=0;i<path.Index.Terms.Count && i<=path.Equality.Length;i++)
        {
            var key=path.Index.Terms[i];
            if((expressionKey>=0?expressionKey==i:IndexMatches(key,argument,table,path.Source)) && key.ResolvedCollation==collation)
            {
                // select.c/minMaxQuery can order by a stored expression too.
                // Reuse the existing stored-value register, never reevaluate
                // a deterministic callback to obtain the extremum. Other
                // expression paths retain the general aggregate evaluator.
                path.ExtremumReverse=i>=path.Equality.Length && key.Descending!=maximum;
                return path.Extremum=true;
            }
        }
        return false;
    }
    private void PrepareAggregateShortcut(SelectPlan plan)
    {
        var call=ShortcutCall(plan);
        if(call is null)
        {
            if(!plan.Aggregate || plan.Sources.Length!=1)return;
            var path=QueryPaths(plan)[0];
            if(!path.Extremum)return;
            var extremum=OrderedAggregateCall(plan)!;
            // The two-pass NULL order retains a real all-NULL input row for
            // bare columns. Skipping NULLs entirely would synthesize a NULL
            // label even though a qualifying physical row exists.
            if(SchemaNames.Equal(extremum.Name,"min") && path.Index is { } index &&
                path.Equality.Length<index.Terms.Count && path.Lower is null && path.Upper is null &&
                IndexMatches(index.Terms[path.Equality.Length],extremum.Arguments[0],path.Table!,path.Source))
                path.SplitNullOrder=true;
            return;
        }
        var paths=QueryPaths(plan);var current=paths[0];
        if(CountStar(call) && plan.Where is null && plan.Order.Length==0 && plan.CorrelationDepth==0 &&
            current.Source.On is null && current.Source.CommonTable is null && current.Source.Query is {Compounds.Length:>0} query &&
            CountableUnionArm(query))
        {
            bool eligible=true;
            foreach(var term in query.Compounds)
                if(term.Operator!="UNION ALL" || term.Query.Compounds.Length!=0 || !CountableUnionArm(term.Query)){eligible=false;break;}
            if(eligible)
            {
                // select.c/countOfViewOptimization replaces count(*) over
                // UNION ALL with a sum of independent counts. Store only the
                // page-count sources; no result rows or payloads are decoded.
                var sources=new CountSource[query.Compounds.Length+1];
                sources[0]=CountTarget(query);
                for(int i=0;i<query.Compounds.Length;i++)sources[i+1]=CountTarget(query.Compounds[i].Query);
                (plan.BindingState??=new()).AggregateShortcut=new CountViewShortcut(call,sources);return;
            }
        }
        if(current.Table is not {View:null,Virtual:null} table || current.Source.Query is not null || current.Source.CommonTable is not null)return;
        if(!call.Distinct && plan.Where is null && current.Source.On is null && current.Index is null &&
            !table.Table.WithoutRowid && !table.Table.Columns.Any(c=>c.GeneratedSql is not null) &&
            call.Name.ToLowerInvariant() is "sum" or "avg" or "total" or "count" && call.Arguments is [CallExpression argument] &&
            DeferredRecordProjection.TryCreate([argument],table.Table) is { } input)
        {
            (plan.BindingState??=new()).AggregateShortcut=new DeferredAggregateShortcut(call,input);return;
        }
        bool count=CountStar(call);
        if(count && plan.Where is null && current.Source.On is null && current.Index?.WhereSql is null)
        {
            (plan.BindingState??=new()).AggregateShortcut=new(call,current.Index?.RootPage??table.Table.RootPage,false);return;
        }
        if(!current.Extremum)return;
        current.SkipInitialNulls=!SchemaNames.Equal(call.Name,"max") && current.Index is { } chosen && current.Equality.Length<chosen.Terms.Count &&
            IndexMatches(chosen.Terms[current.Equality.Length],call.Arguments[0],table,current.Source);
        int column=StripCollation(call.Arguments[0]) is NameExpression name?table.Table.FindColumn(name.Parts[^1]):
            current.ExpressionOutputs!.First(o=>ReferenceEquals(o.Expression,call.Arguments[0])).Column;
        (plan.BindingState??=new()).AggregateShortcut=new(call,0,current.ExtremumReverse,column);
    }
    private static bool CountableUnionArm(SelectPlan plan)=>!plan.Aggregate && !plan.Distinct && plan.Where is null &&
        plan.GroupBy.Length==0 && plan.Having is null && plan.Order.Length==0 && plan.Limit is null && plan.Offset is null &&
        plan.Values is null && plan.With.Length==0 && !HasQueryWindows(plan) &&
        plan.Sources is [{Query:null,CommonTable:null,On:null,Resolved:{View:null,Virtual:null}}];
    private CountSource CountTarget(SelectPlan plan)
    {
        var path=QueryPaths(plan)[0];var table=path.Table!;
        uint root=path.Index is {WhereSql:null} index?index.RootPage:table.Table.RootPage;
        return new(table.Schema,root,path.Source.Alias);
    }
    private SqlRow ReadAggregateShortcut(SelectPlan plan,AggregateShortcut shortcut,SqlValue[] bindings,SqlRow? outer)
        => new([],outer){AggregateValues=new(ReferenceEqualityComparer.Instance){[shortcut.Call]=AggregateShortcutValue(plan,shortcut,bindings,outer)}};
    private SqlValue AggregateShortcutValue(SelectPlan plan,AggregateShortcut shortcut,SqlValue[] bindings,SqlRow? outer)
    {
        if(shortcut is DeferredAggregateShortcut deferred)return ReadDeferredAggregate(plan,deferred,bindings,outer);
        if(shortcut is CountViewShortcut view)
        {
            long count=0;
            foreach(var source in view.Sources)
            {MarkSchemaRead(source.Schema);count+=source.Schema.Tree.CountEntries(source.Root,_countTick??=Tick);}
            return SqlValue.FromInteger(count);
        }
        var path=QueryPaths(plan)[0];var table=path.Table!;SqlValue value=SqlValue.Null;
        if(shortcut.CountRoot!=0)
        {
            MarkSchemaRead(table.Schema);
            value=SqlValue.FromInteger(table.Schema.Tree.CountEntries(shortcut.CountRoot,_countTick??=Tick));
        }
        else
        {
            foreach(var row in AccessIterator(path,bindings,outer,outer,transient:path.RequiredColumns is not null,reverseIndex:shortcut.Reverse))
            {
                if(!path.Search)Count(StatementStatus.FullScanSteps);
                if(path.ResidualOn is not null && ExpressionRuntime.Truth(EvaluateBound(plan.BoundSourceOn,path.ResidualOn,row,bindings))!=true)continue;
                if(path.ResidualWhere is not null && ExpressionRuntime.Truth(EvaluateBound(plan.BoundPredicate,path.ResidualWhere,row,bindings))!=true)continue;
                value=shortcut.Column>=0?row.Values[shortcut.Column]:SqlValue.FromInteger(row.RowId);
                if(value.Type!=StorageClass.Null){value=value.OwnedCopy();break;}
                if(SchemaNames.Equal(shortcut.Call.Name,"max"))break;
            }
        }
        return value;
    }
    private SqlValue ReadDeferredAggregate(SelectPlan plan,DeferredAggregateShortcut shortcut,SqlValue[] bindings,SqlRow? outer)
    {
        var target=QueryPaths(plan)[0].Table!;MarkSchemaRead(target.Schema);
        var tree=target.Schema.Tree;var encoding=tree.Encoding;
        var state=new AggregateAccumulator(shortcut.Call.Name.ToLowerInvariant(),BuiltinCollation.Binary,Limits.ValueLength,encoding);
        var cursor=tree.CreateReadCursor(target.Table.RootPage);
        Span<SqlValue> value=new SqlValue[1];
        bool found=cursor.SeekPosition(long.MinValue);
        while(found)
        {
            Tick();Count(StatementStatus.FullScanSteps);
            var prefix=cursor.CurrentRecordPrefix(out long rowid,out int length);
            if(length>Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
            if(!shortcut.Input.Evaluate(prefix,rowid,encoding,value,length))
            {
                var record=cursor.CurrentRecord(out rowid);
                if(!shortcut.Input.Evaluate(record,rowid,encoding,value))
                {
                    // ALTER ADD COLUMN may leave short physical records.
                    var row=SqlRow.Single(target.Table,rowid,DecodeRow(target.Table,record,rowid,encoding),plan.Sources[0].Alias,outer);
                    value[0]=ExpressionRuntime.Evaluate(this,shortcut.Call.Arguments[0],row,bindings);
                }
            }
            state.Step(value[0],SqlValue.Null);found=cursor.NextPosition();
        }
        return state.Value();
    }
}
