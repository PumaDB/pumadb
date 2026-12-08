using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Vm;
using PumaDB.Sql;

namespace PumaDB.Api;

/// <summary>Managed execution counters. VmSteps counts driver instructions or fused fast-path steps,
/// not SQLite opcode counts. SpillBytes counts encoded payload bytes written to temporary stores.</summary>
public enum StatementStatus { FullScanSteps, Sorts, AutomaticIndexRows, VmSteps, Reprepares, Runs, Rows, SpillBytes }
public sealed record QueryPlanEntry(int Id,int Parent,string Detail);

public sealed partial class Database
{
    internal Statement? CurrentStatement;
    private Action<long>? _querySpillReporter;
    internal Action<long> QuerySpillReporter=>_querySpillReporter??=bytes=>Count(StatementStatus.SpillBytes,bytes);
    internal void Count(StatementStatus status,long count=1) => CurrentStatement?.Count(status,count);
    internal IReadOnlyList<QueryPlanEntry> QueryPlan(SqlProgram program)
    {
        List<QueryPlanEntry> result=[];
        var visited=new HashSet<SelectPlan>(ReferenceEqualityComparer.Instance);
        void Add(SelectPlan plan,int parent)
        {
            if(!visited.Add(plan))return;
            if(plan.BindingState?.Compound is {OrderedArms:{ } arms} compound && ReferenceEquals(compound.Owner,plan))
            {
                // multiSelectOrderBy executes these prepared coroutines.
                // Inspecting discarded unordered plans can call xBestIndex
                // again and overwrite the compound's preparation state.
                Add(arms[0],parent);
                int id=result.Count+1;
                result.Add(new(id,parent,plan.Compounds[0].Operator));
                Add(arms[1],id);
                return;
            }
            if(plan.BindingState?.AggregateShortcut is CountViewShortcut countView)
            {
                foreach(var source in countView.Sources)result.Add(new(result.Count+1,parent,"COUNT B-TREE CELLS "+source.Name));
                return;
            }
            foreach(var path in QueryPaths(plan))
            {
                int id=result.Count+1;
                string detail=path.Source.Query is not null && path.Automatic is null?"CO-ROUTINE "+path.Source.Alias:path.Description;
                if(path.Source.Join=="LEFT")detail+=" LEFT-JOIN";
                result.Add(new(id,parent,detail));
                if(path.Alternatives is { } alternatives)
                    for(int branch=0;branch<alternatives.Length;branch++)
                    {
                        int arm=result.Count+1;
                        result.Add(new(arm,id,"INDEX "+(branch+1)));
                        result.Add(new(result.Count+1,arm,alternatives[branch].Description));
                    }
                if(path.Source.Query is { } query) Add(query,id);
                if(path.Source.CommonTable is { Recursive:false } cte)
                {int c=result.Count+1;result.Add(new(c,id,(cte.ShareMaterialization || cte.Materialized==true || cte.Materialized is null && cte.Uses>1?"MATERIALIZE ":"CO-ROUTINE ")+cte.Name));Add(cte.Query,c);}
                if(path.Source.CommonTable is { Recursive:true } recursive) result.Add(new(result.Count+1,id,"RECURSIVE STEP "+recursive.Name));
            }
            if(plan.GroupBy.Length!=0 && (plan.Sources.Length!=1 || !QueryGroupContiguous(QueryPaths(plan)[0],plan.GroupBy))) result.Add(new(result.Count+1,parent,"USE TEMP B-TREE FOR GROUP BY"));
            var properties=plan.BindingState?.Properties;
            if(plan.Distinct && (properties?.Distinct??DistinctStrategy.Unordered)==DistinctStrategy.Unordered) result.Add(new(result.Count+1,parent,"USE TEMP B-TREE FOR DISTINCT"));
            if(plan.BindingState is {AggregateShortcut:null,Aggregates:{ } aggregates})
                for(int i=0;i<aggregates.Calls.Length;i++)
                    if(aggregates.Calls[i].Distinct && (aggregates.Distinct?[i]??DistinctStrategy.Unordered)==DistinctStrategy.Unordered)
                        result.Add(new(result.Count+1,parent,$"USE TEMP B-TREE FOR {aggregates.Calls[i].Name.ToLowerInvariant()}(DISTINCT)"));
            if(plan.BindingState?.AggregateShortcut is { } aggregate)result.Add(new(result.Count+1,parent,aggregate.CountRoot!=0?"COUNT B-TREE CELLS":"ORDERED EXTREMUM"));
            else if(HasQueryWindows(plan))
            {
                var windows=PrepareWindows(plan,QueryMetadata(plan));
                PrepareWindowOrdering(plan,windows,plan.Sources.Length==1?QueryPaths(plan)[0]:null);
                for(int i=windows.Length-1;i>=0;i--)
                    if(windows[i].NeedsSort)result.Add(new(result.Count+1,parent,"USE TEMP B-TREE FOR ORDER BY"));
                if(plan.Order.Length!=0 && !WindowOutputOrdered(plan,windows))result.Add(new(result.Count+1,parent,"USE TEMP B-TREE FOR ORDER BY"));
                result.Add(new(result.Count+1,parent,"WINDOW PARTITION"));
            }
            else if(plan.Order.Length!=0 && !ConstantQueryOrder(plan) && properties?.OrderPrefix!=plan.Order.Length && (plan.Aggregate || plan.Sources.Length!=1 || !QueryOrderSatisfied(QueryPaths(plan)[0],plan.Order) && !QueryOrderSatisfied(QueryPaths(plan)[0],plan.Order,true)))
            {
                int remaining=plan.Order.Length-(properties?.OrderPrefix??0);
                string detail=properties is {BlockSort:true}?remaining==1?"USE TEMP B-TREE FOR LAST TERM OF ORDER BY":
                    $"USE TEMP B-TREE FOR LAST {remaining} TERMS OF ORDER BY":"USE TEMP B-TREE FOR ORDER BY";
                result.Add(new(result.Count+1,parent,detail));
            }
            foreach(var expression in QueryExpressions(plan))Subqueries(expression,plan,parent);
            if(plan.Sources.Length==0) result.Add(new(result.Count+1,parent,plan.Values is {Length:>1} values
                ?$"SCAN {values.Length}-ROW VALUES CLAUSE":"SCAN CONSTANT ROW"));
            foreach(var term in plan.Compounds) {int id=result.Count+1;result.Add(new(id,parent,term.Operator));Add(term.Query,id);}
        }
        void Subqueries(SqlExpression expression,SelectPlan? owner,int parent)
        {
            if(expression is SubqueryExpression subquery && SqlSemanticValidator.TryGetQuery(subquery,out var nested))
            {int id=result.Count+1;result.Add(new(id,parent,(nested!.CorrelationDepth==0?"":"CORRELATED ")+"SUBQUERY"));Add(nested,id);return;}
            if(expression is ExistsExpression exists)Subqueries(exists.Query,owner,parent);
            if(expression is InExpression {Query:{ } included} membership)
            {
                if(owner is not null && TryInIndexDescription(membership,owner,out var direct))result.Add(new(result.Count+1,parent,direct));
                else Subqueries(included,owner,parent);
            }
            foreach(var child in QueryChildren(expression))Subqueries(child,owner,parent);
        }
        SqlCommand command=program.Command is ExplainCommand explain?explain.Program.Command:program.Command;
        if(command is WithCommand with)command=with.Command;
        if(command is SelectCommand select) Add(select.Plan,0);
        else if(command is InsertCommand { Select: { } query }) Add(query,0);
        else if(command is InsertCommand { Rows: { } values })
            result.Add(new(1,0,values.Count>1?$"SCAN {values.Count}-ROW VALUES CLAUSE":"SCAN CONSTANT ROW"));
        else if(command is UpdateCommand update)
        {
            var target=update.Binding?.Target??ResolveTable(update.Table);
            var access=update.TargetAccess??new SelectSource(update.Table,update.Alias??target.Table.Name,"",null);
            // These are the actual candidate access decisions. Candidate rows
            // are queued before mutation, then reloaded for assignments.
            var path=PlanMutationAccess(target,access,update.Where,update.From,identityOnly:update.From.Length==0);
            result.Add(new(1,0,path.Description));
            if(update.FromPlan is { } from)Add(from,0);
            else
            {
                // update.c reports scalar SET/WHERE query work as well as
                // the target access. These are the owned executable plans,
                // including any shared window materialization and lookup.
                if(update.Where is { } predicate)Subqueries(predicate,null,0);
                foreach(var expression in update.Assignments.Values)Subqueries(expression,null,0);
            }
        }
        else if(command is DeleteCommand delete)
        {
            var target=ResolveTable(delete.Table);
            var access=delete.TargetAccess??new SelectSource(delete.Table,delete.Alias??target.Table.Name,"",null);
            result.Add(new(1,0,PlanMutationAccess(target,access,delete.Where).Description));
        }
        else result.Add(new(1,0,command.GetType().Name.Replace("Command","",StringComparison.Ordinal).ToUpperInvariant()));
        return result;
    }
    private static bool ConstantQueryOrder(SelectPlan plan)
    {
        if(plan.Sources.Length!=0 || plan.Values is not null)return false;
        if(plan.Compounds.Length==0)return true;
        // StreamCompound merges two singleton arm coroutines directly. A
        // different set/ORDER collation still uses its general sort path.
        return plan.Compounds is [{Query:{Sources.Length:0,Values:null,Compounds.Length:0,Order.Length:0,Limit:null,Offset:null}}] &&
            (plan.Compounds[0].Operator=="UNION ALL" || Array.TrueForAll(plan.Order,o=>o.Expression is not CollateExpression));
    }
    internal IReadOnlyList<SqlValue[]> Explain(ExplainCommand command)
    {
        if(command.QueryPlan) return QueryPlan(command.Program).Select(p=>new[]{SqlValue.FromInteger(p.Id),SqlValue.FromInteger(p.Parent),SqlValue.FromInteger(0),SqlValue.FromText(p.Detail)}).ToArray();
        string? pipeline=null;
        if(command.Program.Instructions.Any(op=>op.Code==OpCode.InitCoroutine))pipeline=string.Join("; ",QueryPlan(command.Program).Select(p=>p.Detail));
        return command.Program.Instructions.Select((op,address)=>new[]{SqlValue.FromInteger(address),SqlValue.FromText(op.Code.ToString()),SqlValue.FromInteger(op.P1),SqlValue.FromInteger(op.P2),SqlValue.FromInteger(op.P3),op.Code==OpCode.InitCoroutine?SqlValue.FromText(pipeline!):SqlValue.Null,SqlValue.FromInteger(0),SqlValue.Null}).ToArray();
    }
}
