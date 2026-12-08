using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private void PrepareCorrelatedPhysicalIndex(SelectPlan plan,QueryAccess path,double invocations,bool joinedExists)
    {
        if(!_automaticIndexes || path.Automatic is not null || path.Search || path.Index is not null || path.Extremum ||
            path.Table is not {Virtual:null,View:null} || path.Source.NotIndexed || path.Source.IndexHint is not null ||
            path.Source.Query is not null || path.Source.CommonTable is not null)return;
        // wherePathSolver starts a correlated subprogram with at most 28
        // estimated invocations. Compare its repeated scans with where.c's
        // physical-table N*log2(N)*7 build and log2(N)+20 probe costs,
        // normalized to this planner's N (rather than 3*N) scan cost.
        // select.c/existsToJoin prices an eligible WHERE EXISTS as an inner
        // loop, without the correlated-subprogram 28-invocation cap. Keep our
        // first-match iterator but use that join cost for its reusable lookup.
        double rows=Math.Max(1,path.EstimatedRows),log=Math.Max(1,Math.Log2(rows)),probes=joinedExists?invocations:Math.Min(28,invocations);
        if(rows*log*7/3+probes*(log+20)/3>=probes*path.Cost)return;
        var terms=AutomaticTerms(Constraints(plan,0,AndExpression(path.Source.On,plan.Where)));
        if(terms.Length==0)return;
        path.Automatic=terms;path.Dependent=true;path.CachedAutomatic=true;
    }

    private IEnumerable<SqlRow> CorrelatedAutomaticIterator(QueryAccess path,SqlValue[] bindings,SqlRow? context,SqlRow? outer)
    {
        // where.c constructs an automatic index under OP_Once when its input
        // is independent of the correlated probe. Reuse the bounded lookup
        // implementation, owned by this execution rather than the prepared
        // plan, and keep each reader's row/probe separate.
        var execution=QueryContext??throw new EngineException(ResultCode.Internal,"Missing query execution scope.");
        var input=context??throw new EngineException(ResultCode.Internal,"Missing correlated probe row.");
        var indexes=execution.CorrelatedIndexes??=new(ReferenceEqualityComparer.Instance);
        var terms=path.Automatic!;
        var table=SourceTable(path.Source);
        if(!indexes.TryGetValue(path,out var index))
        {
            index=new(terms.Select(c=>c.Collation).ToArray(),QueryMemoryBytes,Options.Vfs);
            indexes.Add(path,index); // The execution also owns cleanup after a failed build.
            foreach(var row in SourceIterator(path.Source,bindings,outer))
            {
                var key=new SqlValue[terms.Length];bool skip=false;
                for(int i=0;i<terms.Length;i++)
                {
                    // DML expression subqueries can be planned at execution,
                    // without PrepareQueryTree's ordinal bindings. Preserve
                    // the same evaluated-key fallback as the join iterator.
                    key[i]=path.AutomaticKeys is { } keys
                        ?keys[i]<0?SqlValue.FromInteger(row.RowId):row.Values[keys[i]]
                        :ExpressionRuntime.Evaluate(this,terms[i].Key,row,bindings);
                    if(key[i].Type==StorageClass.Null && terms[i].Operator!="IS")skip=true;
                }
                Count(StatementStatus.AutomaticIndexRows);
                if(!skip)index.Add(key,[SqlValue.FromInteger(row.RowId),..row.Values]);
            }
        }
        var probe=new SqlValue[terms.Length];
        for(int i=0;i<terms.Length;i++)
        {
            var term=terms[i];
            var value=(term.BoundValue?.Evaluate(input,bindings)??ExpressionRuntime.Evaluate(this,term.Values[0],input,bindings))
                .ApplyAffinity(term.KeyAffinity??Affinity.Blob);
            if(value.Type==StorageClass.Null && term.Operator!="IS")yield break;
            probe[i]=value;
        }
        foreach(var payload in index.Find(probe))
            yield return SqlRow.Single(table,payload[0].Integer,payload[1..],path.Source.Alias,outer);
    }
}
