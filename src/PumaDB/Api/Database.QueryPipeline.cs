using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private static readonly SqlRow EmptyInputRow=new([]);
    internal static bool CanStreamQuery(SelectPlan plan) => plan.Compounds.Length==0 && plan.Values is null;

    internal IEnumerable<SqlValue[]> StreamQuery(SelectPlan plan,SqlValue[] bindings,SqlRow? outer=null)
    {
        // Dispatch without adding a MoveNext layer to ordinary rows. Defer
        // LIMIT evaluation, cursor ownership and callbacks to each iterator.
        if(HasQueryWindows(plan))return StreamWindowQuery(plan,bindings,outer);
        if(plan.BindingState is {AggregateShortcut:not null} or {Properties.BlockSort:true})return StreamSpecialQuery(plan,bindings,outer);
        return StreamGeneralQuery(plan,bindings,outer);
    }
    private IEnumerable<SqlValue[]> StreamSpecialQuery(SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        long limit=QueryLimit(plan.Limit,-1,bindings,outer),offset=Math.Max(0,QueryLimit(plan.Offset,0,bindings,outer));
        if(limit==0)yield break;if(plan.FirstRowOnly)limit=1;
        if(plan.BindingState!.AggregateShortcut is { } shortcut)
        {
            var value=AggregateShortcutValue(plan,shortcut,bindings,outer);
            if(offset==0)yield return [value];yield break;
        }
        var paths=QueryPaths(plan);
        if(paths[0].InputPredicate is { } predicate && predicate.Truth(outer??EmptyInputRow,bindings)!=true)yield break;
        var rows=paths.Length==1?StreamBlockSortedQuery(plan,paths[0],plan.BindingState.Properties!,bindings,outer,limit,offset):
            StreamJoinedBlockSortedQuery(plan,plan.BindingState.Properties!,bindings,outer,limit,offset);
        foreach(var row in rows)yield return row;
    }
    private IEnumerable<SqlValue[]> StreamGeneralQuery(SelectPlan plan,SqlValue[] bindings,SqlRow? outer)
    {
        long limit=QueryLimit(plan.Limit,-1,bindings,outer),offset=Math.Max(0,QueryLimit(plan.Offset,0,bindings,outer));
        if(limit==0)yield break;if(plan.FirstRowOnly)limit=1;
        // An always-false WHERE bypasses the input loops, including joins.
        // An aggregate without GROUP BY must still publish its empty result.
        if(!plan.Aggregate && plan.Where is LiteralExpression constant && ExpressionRuntime.Truth(constant.Value)!=true)yield break;
        var paths=QueryPaths(plan);bool single=paths.Length==1;var path=single?paths[0]:null;var table=single?SourceTable(path!.Source):null;
        // wherecode.c evaluates outer-only constraints before opening an
        // inner loop. Keep the original residual, and bind each execution's
        // actual outer row and parameters rather than caching its result.
        if(paths.Length!=0 && paths[0].InputPredicate is { } inputPredicate &&
            inputPredicate.Truth(outer??EmptyInputRow,bindings)!=true)yield break;
        var properties=plan.BindingState?.Properties;
        var predicate=QueryPredicate(plan,paths);
        bool aggregate=plan.Aggregate;
        if(path?.Virtual?.Info.Constraints.Any(c=>c.Operator==VirtualConstraintOperator.Offset && c.ArgumentIndex!=0 && c.Omit)==true)offset=0;
        BuiltinCollation[] collations=[];
        if(properties is not null)collations=properties.OrderCollations;
        else if(plan.Order.Length!=0)
        {
            var local=QueryMetadata(plan);var metadata=outer is null?local:new SqlRow(local.Parts,outer);
            collations=plan.Order.Select(o=>ExpressionRuntime.CollationOf(o.Expression,metadata)).ToArray();
        }
        var strategy=properties?.Distinct??DistinctStrategy.Unordered;
        using var distinct=plan.Distinct && strategy is DistinctStrategy.Unordered or DistinctStrategy.OrderedSet?new EphemeralKeySet(properties?.DistinctCollations??ResultCollations(plan),QueryMemoryBytes,Options.Vfs,QuerySpillReporter):null;
        var adjacent=plan.Distinct && strategy==DistinctStrategy.Adjacent?new QueryKeyComparer(properties!.DistinctCollations):null;
        SqlValue[]? previousDistinct=null;
        // A streaming SELECT without FROM produces at most one row. This
        // also supplies already-ordered singleton arms to the compound merge.
        bool ordered=plan.Order.Length==0 || paths.Length==0 || properties is not null && (!properties.Reverse || aggregate) && properties.OrderPrefix==plan.Order.Length ||
            !aggregate && single && properties is null && QueryOrderSatisfied(path!,plan.Order);
        if(!ordered && !single && properties is {Reverse:false} && properties.OrderPrefix==plan.Order.Length)ordered=true;
        bool reverseIndex=!ordered && !aggregate && single && (properties is not null?properties.OrderPrefix==plan.Order.Length && properties.Reverse:QueryOrderSatisfied(path!,plan.Order,true));
        // Shared ordinals pay off for bounded admission/recycling. Full sorts
        // keep direct key arrays: default-runtime comparison costs outweighed
        // their small untiered allocation/time saving in the paired controls.
        int[]? projectedKeys=limit>0 && !ordered && !reverseIndex && !plan.ExistsResult && Array.TrueForAll(plan.Order,o=>o.ResultColumn>=0)
            ?plan.Order.Select(o=>o.ResultColumn).ToArray():null;
        using var sorter=(ordered || reverseIndex || strategy==DistinctStrategy.OrderedSet)?null:new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[LimitCategory.WorkerThreads],
            projectedKeys is null?new QueryOrderComparer(plan.Order,collations,ConnectionEncoding):
                new ProjectedQueryOrderComparer(plan.Order,collations,ConnectionEncoding,projectedKeys),
            maximumRows:limit>0 && limit<=int.MaxValue-offset?(int)(limit+offset):0);
        bool storedExpressions=path?.ExpressionOutputs is not null;
        var execution=QueryContext;ProjectionProgram? projection=!single || aggregate?null:execution is null?
            storedExpressions?plan.ProjectionTemplate?.CloneRegisters():ProjectionProgram.TryCreate(plan.Columns,table,database:this):execution.RentProjection(plan,table!);projection?.Start(bindings);
        // Pure bound expressions consume the input synchronously and publish
        // owned result arrays. Constant builtin calls cannot retain row inputs;
        // application callbacks, subqueries and retaining consumers stay general.
        bool transient=!aggregate && plan.Having is null && (predicate is null || plan.BoundPredicate is not null) &&
            plan.Order.Select((term,index)=>term.ResultColumn>=0 || plan.BoundOrder?[index] is not null).All(ready=>ready) &&
            (single?(projection is not null || storedExpressions && plan.BoundColumns is { } mapped && Array.TrueForAll(mapped,c=>c is not null)) && Reusable(path!) && (path!.ResidualOn is null || plan.BoundSourceOn is not null):
                paths.Length>1 && plan.BoundColumns is { } columns && Array.TrueForAll(columns,c=>c is not null) &&
                Array.TrueForAll(paths,p=>Reusable(p) &&
                    (p.Filter is null || p.BoundFilter is not null) && (p.OnResidual is null || p.BoundOn is not null)));
        static bool Reusable(QueryAccess p)=>p.Virtual is not null?!p.Table!.Virtual!.Table.UsesManagedCallbacks:p.RequiredColumns is not null;
        bool reverse=ReverseUnorderedSelects && plan.Order.Length==0 && !aggregate;
        if(reverse)transient=false;
        // pushOntoSorter rejects losing LIMIT candidates before constructing
        // their owned result record. Evaluate the same pure expressions, but
        // borrow projection registers and one key array until admission.
        RecordSorter.Entry? candidate=sorter is not null && limit>0 && distinct is null && adjacent is null && projection is not null && !plan.ExistsResult &&
            plan.Order.Select((term,index)=>term.ResultColumn>=0 || plan.BoundOrder?[index] is not null).All(ready=>ready)
            ?new(new SqlValue[plan.Order.Length],[],long.MaxValue):null;
        long output=0;
        try
        {
            var input=aggregate?AggregateRows(plan,bindings,outer):single?AccessIterator(path!,bindings,outer,outer,transient:transient,reverseIndex:reverseIndex):QueryInputIterator(plan,bindings,outer,transient);
            foreach(var row in reverse?input.Reverse():input)
            {
                if(!aggregate && single && !path!.Search) Count(StatementStatus.FullScanSteps);
                if(!aggregate && single && path!.ResidualOn is not null && EvaluateBoundTruth(plan.BoundSourceOn,path.ResidualOn,row,bindings)!=true)continue;
                if(!aggregate && predicate is not null && EvaluateBoundTruth(plan.BoundPredicate,predicate,row,bindings)!=true)continue;
                if(plan.Having is not null && ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,plan.Having,row,bindings))!=true)continue;
                if(sorter is null && distinct is null && adjacent is null && offset>0){offset--;continue;}
                if(projection is {HasApplicationFunctions:true})projection.ReadRow=row;
                if(candidate is not null)
                {
                    var projected=projection!.ProjectRow(row.Values,row.RowId);
                    for(int i=0;i<candidate.Keys.Length;i++)candidate.Keys[i]=plan.Order[i].ResultColumn>=0?
                        projected[plan.Order[i].ResultColumn]:plan.BoundOrder![i]!.Evaluate(row,bindings);
                    if(projectedKeys is not null)sorter!.AddProjected(projected,candidate);
                    else sorter!.AddCandidate(candidate,projected);
                    continue;
                }
                SqlValue[] values;
                WorkDiagnostics.Count(WorkCounter.OwnedRows);
                if(plan.ExistsResult)values=[SqlValue.FromInteger(1)];
                else if(projection is not null)
                {values=projection.ProjectRow(row.Values,row.RowId).ToArray();}
                else
                {
                    values=new SqlValue[plan.Columns.Length];
                    for(int i=0;i<values.Length;i++)values[i]=EvaluateBound(plan.BoundColumns?[i],plan.Columns[i],row,bindings);
                }
                if(distinct is not null && !distinct.Add(values))continue;
                if(strategy==DistinctStrategy.OrderedSet)continue;
                if(adjacent is not null)
                {if(previousDistinct is not null && adjacent.Equals(previousDistinct,values))continue;previousDistinct=values;}
                if(sorter is not null)
                {
                    if(projectedKeys is not null){sorter.Add([],values);continue;}
                    row.Projected=values;row.ProjectedNames=plan.Names;
                    var keys=new SqlValue[plan.Order.Length];
                    for(int i=0;i<keys.Length;i++)keys[i]=plan.Order[i].ResultColumn>=0?values[plan.Order[i].ResultColumn]:EvaluateBound(plan.BoundOrder?[i],plan.Order[i].Expression,row,bindings);
                    sorter.Add(keys,values);continue;
                }
                if(offset>0){offset--;continue;}
                yield return values;if(limit>=0 && ++output>=limit)yield break;
            }
            if(strategy==DistinctStrategy.OrderedSet)
            {
                Count(StatementStatus.Sorts);
                foreach(var values in distinct!.Read(ordered:true)){Tick();yield return values;}
            }
            else if(sorter is not null)
            {
                Count(StatementStatus.Sorts);
                foreach(var entry in sorter.Read())
                {
                    Tick();
                    if(offset>0){offset--;continue;}yield return entry.Values;if(limit>=0 && ++output>=limit)yield break;
                }
            }
        }
        finally {if(projection is not null){if(execution is null)projection.Clear();else execution.ReturnProjection(plan,projection);}if(sorter is not null)Count(StatementStatus.SpillBytes,sorter.SpillBytes);}
    }
}
