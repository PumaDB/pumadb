using PumaDB.Platform;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private IEnumerable<SqlValue[]> StreamJoinedBlockSortedQuery(SelectPlan plan,QueryProperties properties,
        SqlValue[] bindings,SqlRow? outer,long limit,long offset)
    {
        var predicate=QueryPredicate(plan,QueryPaths(plan));
        var values=new SqlValue[plan.Columns.Length];var keys=new SqlValue[plan.Order.Length];
        var suffix=new SqlValue[plan.Order.Length-properties.OrderPrefix];SqlValue[]? prefix=null;
        var comparer=new QueryOrderComparer(plan.Order[properties.OrderPrefix..],properties.OrderCollations[properties.OrderPrefix..],ConnectionEncoding);
        RecordSorter? sorter=null;long output=0;
        var candidate=new RecordSorter.Entry(suffix,values,long.MaxValue);
        bool SamePrefix()
        {for(int i=0;i<properties.OrderPrefix;i++)if(SqlValue.Compare(prefix![i],keys[i],properties.OrderCollations[i],ConnectionEncoding)!=0)return false;return true;}
        try
        {
            foreach(var row in QueryInputIterator(plan,bindings,outer))
            {
                if(predicate is not null && EvaluateBoundTruth(plan.BoundPredicate,predicate,row,bindings)!=true)continue;
                for(int i=0;i<values.Length;i++)values[i]=plan.BoundColumns![i]!.Evaluate(row,bindings);
                for(int i=0;i<keys.Length;i++)keys[i]=plan.Order[i].ResultColumn>=0?values[plan.Order[i].ResultColumn]:plan.BoundOrder![i]!.Evaluate(row,bindings);
                if(prefix is not null && !SamePrefix())
                {
                    // A joined lookahead owns every source part, not only the
                    // first table's values. Reserve it while draining this run.
                    long lookahead=128+QueryMemory.ValueBytes(values)+QueryMemory.ValueBytes(keys);
                    foreach(var part in row.Parts)lookahead+=64+QueryMemory.ValueBytes(part.Values);
                    sorter!.ReserveLookahead(lookahead);
                    Count(StatementStatus.Sorts);
                    foreach(var entry in sorter.Read())
                    {Tick();if(offset>0){offset--;continue;}yield return entry.Values;if(limit>=0 && ++output>=limit)yield break;}
                    Count(StatementStatus.SpillBytes,sorter.SpillBytes);
                    keys.AsSpan(0,properties.OrderPrefix).CopyTo(prefix);
                    long remaining=limit<0?0:limit-output+offset;
                    sorter.Reset(Math.Max(1024,QueryMemoryBytes-QueryMemory.ValueBytes(prefix)),Limits[Core.LimitCategory.WorkerThreads],
                        maximumRows:remaining is >0 and <=int.MaxValue?(int)remaining:0);
                }
                if(prefix is null)
                {
                    prefix=keys[..properties.OrderPrefix];long maximum=limit<0?0:limit+offset;
                    sorter=new(Options.Vfs??PlatformVfs.Default,Math.Max(1024,QueryMemoryBytes-QueryMemory.ValueBytes(prefix)),Limits[Core.LimitCategory.WorkerThreads],comparer,
                        maximumRows:maximum is >0 and <=int.MaxValue?(int)maximum:0);
                }
                keys.AsSpan(properties.OrderPrefix).CopyTo(suffix);
                sorter!.AddCandidate(candidate,values);
            }
            if(sorter is not null)
            {
                Count(StatementStatus.Sorts);
                foreach(var entry in sorter.Read())
                {Tick();if(offset>0){offset--;continue;}yield return entry.Values;if(limit>=0 && ++output>=limit)yield break;}
            }
        }
        finally{if(sorter is not null){Count(StatementStatus.SpillBytes,sorter.SpillBytes);sorter.Dispose();}}
    }

    // select.c nOBSat: sort one equal-prefix group and retain at most one
    // lookahead input frame. Use the same bounded PMA/top-K implementation.
    private IEnumerable<SqlValue[]> StreamBlockSortedQuery(SelectPlan plan,QueryAccess path,QueryProperties properties,
        SqlValue[] bindings,SqlRow? outer,long limit,long offset)
    {
        var execution=QueryContext;
        var projection=execution is null?plan.ProjectionTemplate!.CloneRegisters():execution.RentProjection(plan,path.Table!.Table)!;
        projection.Start(bindings);
        var keys=new SqlValue[plan.Order.Length];SqlValue[]? prefix=null;
        // Equal prefix cells need neither comparison nor a copy in every
        // sorter record. SQLite's block sorter stores only the remaining keys.
        var suffix=new SqlValue[plan.Order.Length-properties.OrderPrefix];
        var comparer=new QueryOrderComparer(plan.Order[properties.OrderPrefix..],properties.OrderCollations[properties.OrderPrefix..],ConnectionEncoding);
        RecordSorter? sorter=null;RecordSorter.Entry? candidate=null;long output=0;
        bool SamePrefix()
        {for(int i=0;i<properties.OrderPrefix;i++)if(SqlValue.Compare(prefix![i],keys[i],properties.OrderCollations[i],ConnectionEncoding)!=0)return false;return true;}
        void Retire()
        {if(sorter is null)return;Count(StatementStatus.SpillBytes,sorter.SpillBytes);sorter.Dispose();sorter=null;}
        try
        {
            foreach(var row in AccessIterator(path,bindings,outer,outer,transient:true,reverseIndex:properties.Reverse))
            {
                if(!path.Search)Count(StatementStatus.FullScanSteps);
                if(path.ResidualOn is not null && ExpressionRuntime.Truth(EvaluateBound(plan.BoundSourceOn,path.ResidualOn,row,bindings))!=true)continue;
                if(path.ResidualWhere is not null && ExpressionRuntime.Truth(EvaluateBound(plan.BoundPredicate,path.ResidualWhere,row,bindings))!=true)continue;
                row.Values.AsSpan().CopyTo(projection.Columns);projection.SetRowid(row.RowId);
                if(projection.HasApplicationFunctions)projection.ReadRow=row;
                // Evaluate returns this frame's reusable array. No span lives
                // across a yield; nested executions rent independent frames.
                var values=projection.Evaluate();
                for(int i=0;i<keys.Length;i++)keys[i]=plan.Order[i].ResultColumn>=0?values[plan.Order[i].ResultColumn]:plan.BoundOrder![i]!.Evaluate(row,bindings);
                if(prefix is not null && !SamePrefix())
                {
                    sorter!.ReserveLookahead(128+QueryMemory.ValueBytes(row.Values)+QueryMemory.ValueBytes(values)+QueryMemory.ValueBytes(keys));
                    Count(StatementStatus.Sorts);
                    foreach(var entry in sorter.Read())
                    {Tick();if(offset>0){offset--;continue;}yield return entry.Values;if(limit>=0 && ++output>=limit)yield break;}
                    Count(StatementStatus.SpillBytes,sorter.SpillBytes);
                    keys.AsSpan(0,properties.OrderPrefix).CopyTo(prefix);
                    long remaining=limit<0?0:limit-output+offset;
                    sorter.Reset(Math.Max(1024,QueryMemoryBytes-QueryMemory.ValueBytes(prefix)),Limits[Core.LimitCategory.WorkerThreads],
                        maximumRows:remaining is >0 and <=int.MaxValue?(int)remaining:0);
                }
                if(prefix is null)
                {
                    prefix=keys[..properties.OrderPrefix];
                    long maximum=limit<0?0:limit-output+offset;
                    sorter=new(Options.Vfs??PlatformVfs.Default,Math.Max(1024,QueryMemoryBytes-QueryMemory.ValueBytes(prefix)),Limits[Core.LimitCategory.WorkerThreads],comparer,
                        maximumRows:maximum is >0 and <=int.MaxValue?(int)maximum:0);
                }
                keys.AsSpan(properties.OrderPrefix).CopyTo(suffix);
                candidate??=new RecordSorter.Entry(suffix,values,long.MaxValue);
                sorter!.AddCandidate(candidate,values);
            }
            if(sorter is not null)
            {
                Count(StatementStatus.Sorts);
                foreach(var entry in sorter.Read())
                {Tick();if(offset>0){offset--;continue;}yield return entry.Values;if(limit>=0 && ++output>=limit)yield break;}
            }
        }
        finally{Retire();if(execution is null)projection.Clear();else execution.ReturnProjection(plan,projection);}
    }
}
