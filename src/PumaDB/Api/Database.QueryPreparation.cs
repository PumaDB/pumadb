using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SqlRow QueryMetadata(SelectPlan plan)
    {
        // Rewritten/reordered plans may share the original record's fields.
        // Metadata is valid only for the exact source array it describes.
        if(plan.BindingState is { } state && ReferenceEquals(state.MetadataSources,plan.Sources) && state.Metadata is { } existing)return existing;
        PumaDB.Core.PreparationDiagnostics.Count("metadata-row-arrays");
        var parts=new RowPart[plan.Sources.Length];
        for(int i=0;i<parts.Length;i++){var source=plan.Sources[i];parts[i]=new(SourceTable(source),source.Alias,0,[]);}
        var metadata=new SqlRow(parts);
        plan.BindingState=new(){MetadataSources=plan.Sources,Metadata=metadata};return metadata;
    }
    private PumaDB.Values.SqlValue[]? _planningBindings;
    // whereBegin/select.c choose loops before sqlite3_prepare returns. Cache
    // immutable access decisions; a statement execution owns only its cursors.
    internal bool SingleSourceProjectionLocal(SelectPlan plan)
    {
        // The resolved scope already proves that a scalar expression without
        // outer references belongs to its only source. Row vectors/subqueries
        // and unvalidated trees keep the full recursive locality check.
        // OLD/NEW are constant within a trigger invocation, so they have no
        // SELECT correlation depth. They still belong to its trigger frame,
        // not to this SELECT's single source or projection registers.
        if(TriggerDepth==0 && plan.Sources.Length==1 && plan.OnlyScalarValues && plan.CorrelationDepth==0)return true;
        return plan.Columns.All(e=>LocalExpression(e,plan,0));
    }
    internal TableSelect.Binding? PrepareQuery(SelectPlan plan)
    {
        var fast=TableSelect.TryBind(this,plan);
        if(fast is not null)
        {
            // where.c may prefer a smaller covering index even without a
            // WHERE/ORDER BY clause. Resolve that choice before committing to
            // the table-only executor; point seeks keep their existing path.
            if(fast.Key is null && plan.Order.Length==0 && fast.Target.Schema.Catalog.Indexes.Count!=0 &&
                OptimizationEnabled(TestOptimizations.CoveringIndexScan))
            {
                var scan=PlanCoveringScan(plan.Sources[0],fast.Target,fast.Projection.RequiredColumns);
                plan.AccessPaths=[scan];
                // The binding is private to compilation until it is published.
                // Keep the existing projection registers for either cursor.
                if(scan.Index is not null)fast.Index=scan;
                return fast;
            }
            var source=plan.Sources[0];var access=new QueryAccess(source,fast.Target){ResidualWhere=plan.Where,ResidualOn=source.On};
            if(fast.Key is not null)
            {access.Rowid=true;access.Equality=[new(((BinaryExpression)plan.Where!).Left,"=",[fast.Key])];access.Cost=4;access.EstimatedRows=1;}
            plan.AccessPaths=[access];return fast;
        }
        PrepareQueryTree(plan,new());return null;
    }
    private void PrepareQueryTree(SelectPlan plan,SmallReferenceSet<SelectPlan> visited,SqlRow? outer=null,double invocations=1,bool joinedExists=false)
    {
        PumaDB.Core.PreparationDiagnostics.Count("prepare-query-tree-visits");
        if(!visited.Add(plan))return;
        if(plan.Compounds.Length!=0 && plan.Limit is null && plan.Offset is null &&
            PrepareCompound(plan).OrderedArms is { } arms)
        {
            // multiSelectOrderBy prepares the arm coroutines that will run.
            // Planning their discarded unordered originals first invokes
            // xBestIndex twice and leaves the real ordering until execution.
            foreach(var arm in arms)
            {PrepareQueryTree(arm,visited,outer,invocations);plan.BindingSensitive|=arm.BindingSensitive;}
            return;
        }
        var paths=QueryPaths(plan);
        var local=QueryMetadata(plan);var metadata=outer is null?local:new SqlRow(local.Parts,outer);
        PrepareAggregateShortcut(plan);paths=QueryPaths(plan);
        if(plan.BindingState?.AggregateShortcut is {CountRoot:>0} or CountViewShortcut)return;
        if(invocations>1 && plan.CorrelationDepth!=0 && paths.Length==1)
            PrepareCorrelatedPhysicalIndex(plan,paths[0],invocations,joinedExists);
        var stored=StoredExpressionBindings(paths);
        PrepareOuterInputPredicate(plan,paths,outer);
        for(int i=0;i<paths.Length;i++)
        {
            var path=paths[i];if(!path.Dependent && path.Alternatives is null)continue;
            // AccessIterator sees the already-produced left prefix for a
            // nested join, and the outer scope itself for a correlated scan.
            // Binding against the full row would give the wrong outer depth.
            var context=i==0?outer:new SqlRow(local.Parts[..i],outer);
            if(context is null)continue;
            void BindAccess(QueryAccess access)
            {
                void BindKey(QueryConstraint? term)
                {if(term is {Values.Length:1})term.BoundValue=stored is null?
                    BoundExpression.TryCreate(term.Values[0],context,encoding:ConnectionEncoding):
                    BindStoredExpression(term.Values[0],context,false,stored);}
                foreach(var term in access.Equality)BindKey(term);BindKey(access.Lower);BindKey(access.Upper);
                if(access.Automatic is { } automatic)foreach(var term in automatic)BindKey(term);
                if(access.Alternatives is not null)foreach(var branch in access.Alternatives)
                {
                    // wherecode.c compiles each OR arm as its own WHERE
                    // loop. Pure terms using only the available left prefix
                    // can reject that arm before any index seek or row visit.
                    SqlExpression? gate=null;
                    foreach(var term in Conjuncts(branch.ResidualWhere))
                        if(PureConstraint(term) && AvailableThrough(term,plan,i-1) &&
                            BoundExpression.TryCreate(term,context,encoding:ConnectionEncoding) is not null)
                            gate=AndExpression(gate,term);
                    if(gate is not null)
                    {
                        branch.InputPredicate=BoundExpression.TryCreate(gate,context,encoding:ConnectionEncoding);
                        path.Dependent=true;
                    }
                    BindAccess(branch);
                }
            }
            BindAccess(path);
        }
        foreach(var source in plan.Sources)
        {
            if(source.Query is { } query){PrepareQueryTree(query,visited,outer,invocations);plan.BindingSensitive|=query.BindingSensitive;}
            if(source.CommonTable is { } cte){PrepareQueryTree(cte.Query,visited,outer,invocations);plan.BindingSensitive|=cte.Query.BindingSensitive;}
        }
        foreach(var term in plan.Compounds){PrepareQueryTree(term.Query,visited,outer,invocations);plan.BindingSensitive|=term.Query.BindingSensitive;}
        void Expression(SqlExpression expression,bool joinExists=false)
        {
            PreparationDiagnostics.Count("query-tree-expression-visits");
            if(expression is LikeExpression {Pattern:ParameterExpression})plan.BindingSensitive=true;
            if(expression is SubqueryExpression subquery && SqlSemanticValidator.TryGetQuery(subquery,out var query))
            {
                double probes=1;
                if(query!.CorrelationDepth!=0)
                {
                    probes=invocations;
                    foreach(var path in paths)probes=Math.Min(1e150,probes*Math.Max(1,path.EstimatedRows));
                }
                PrepareQueryTree(query,visited,metadata,probes,joinExists);plan.BindingSensitive|=query.BindingSensitive;
            }
            if(expression is ExistsExpression exists)Expression(exists.Query,joinExists && !HasCustomFunctions &&
                OptimizationEnabled(TestOptimizations.ExistsLookup) &&
                exists.Query.PreparedQuery is {Limit:null,Offset:null} && SimpleSubqueryDependencies(exists.Query,plan,out _));
            if(expression is InExpression {Query: { } included})Expression(included);
            foreach(var child in QueryChildren(expression))Expression(child,joinExists && expression is BinaryExpression {Operator:"AND"});
        }
        // Resolution has already found parameter-sensitive LIKE patterns.
        // Its scalar-value proof excludes subqueries; those trees need no
        // second expression walk merely to discover that there is no child.
        if(!plan.OnlyScalarValues)foreach(var expression in QueryExpressions(plan))Expression(expression,
            ReferenceEquals(expression,plan.Where) && plan.Offset is null && plan.Sources is [{On:null}]);
        bool windows=HasQueryWindows(plan);
        if(windows)_=PrepareWindows(plan,metadata);
        if(!windows && !plan.Aggregate && plan.Sources.Length==1 && CanStreamQuery(plan))
        {plan.ProjectionTemplate=SingleSourceProjectionLocal(plan)?ProjectionProgram.TryCreate(plan.Columns,SourceTable(plan.Sources[0]),template:true,database:this,
            stored:stored,inputColumns:stored is null?0:paths[0].ValueCount):null;plan.ProjectionPrepared=true;}
        PrepareAccessColumns(plan,paths);
        foreach(var path in paths)if(path.Automatic is { } automatic)
        {
            var table=SourceTable(path.Source);
            path.AutomaticKeys=automatic.Select(c=>table.FindColumn(((NameExpression)StripCollation(c.Key)).Parts[^1])).ToArray();
            if(path.RequiredColumns is { } required)path.AutomaticColumns=Enumerable.Range(0,required.Length).Where(i=>required[i] || i==table.RowidAlias).ToArray();
        }
        if(!windows && CanStreamQuery(plan) && paths.Length==1)
        {
            PrepareResidualPredicates(plan,paths[0],metadata);
            if(paths[0].EnforcedOrPredicate is not null)
                foreach(var branch in paths[0].Alternatives!)
                {
                    PrepareResidualPredicates(plan,branch,metadata);
                    if(branch.Virtual is null && branch.ResidualWhere is { } residual)
                        branch.BoundFilter=BoundExpression.TryCreate(residual,metadata,encoding:ConnectionEncoding,database:this);
                }
        }
        // Built-in virtual cursors enforce their selected constraints, just
        // like VFilter/VColumn. Bind the remaining pure expressions once.
        // Any expression still containing an omitted term must retain the
        // interpreter's per-row omission rules (including outer joins).
        if(!windows && !paths.Any(p=>p.Virtual is not null && p.Table!.Virtual!.Table.UsesManagedCallbacks))
        {
            // OP_Column addresses the final loop's fixed cursor register.
            // JoinLoop builds each prefix in access-path order, including
            // NULL-extension. Prove that this is exactly the bound source
            // order before omitting per-cell table/alias resolution. Views,
            // derived/recursive sources and outer-scope columns stay general.
            bool fixedLayout=paths.Length==plan.Sources.Length;
            for(int i=0;fixedLayout && i<paths.Length;i++)
                fixedLayout=ReferenceEquals(paths[i].Source,plan.Sources[i]) && paths[i].Table is {View:null};
            SmallReferenceMap<SqlExpression,BoundExpression?>? operands=null;
            SmallReferenceSet<SqlExpression>? omitted=null;
            foreach(var path in paths)if(path.Virtual is { } v)
            {(omitted??=new()).UnionWith(v.Omitted);}
            // A recursive delegate here would heap-allocate the captured
            // binding frame even for ordinary queries without virtual tables.
            static bool HasOmitted(SqlExpression expression,SmallReferenceSet<SqlExpression> omitted)
            {
                if(omitted.Contains(expression))return true;
                foreach(var child in QueryChildren(expression))if(HasOmitted(child,omitted))return true;
                return false;
            }
            BoundExpression? Bind(SqlExpression? expression)
            {
                if(expression is null)return null;
                if(omitted is not null && HasOmitted(expression,omitted))return null;
                operands??=plan.BoundOperands=new();
                if(!operands.TryGetValue(expression,out var result))operands.Add(expression,result=stored is null?
                    BoundExpression.TryCreate(expression,metadata,encoding:ConnectionEncoding,fixedLayout:fixedLayout,database:this):
                    BindStoredExpression(expression,metadata,fixedLayout,stored));
                return result;
            }
            plan.BoundPredicate=Bind(QueryPredicate(plan,paths));
            plan.BoundSourceOn=paths.Length==1?Bind(paths[0].ResidualOn):null;
            if(plan.ProjectionTemplate is null && plan.Columns.Length!=0 && plan.BindingState?.AggregateShortcut is null)
            {plan.BoundColumns=new BoundExpression?[plan.Columns.Length];for(int i=0;i<plan.Columns.Length;i++)plan.BoundColumns[i]=Bind(plan.Columns[i]);}
            if(plan.GroupBy.Length!=0)
            {plan.BoundGroup=new BoundExpression?[plan.GroupBy.Length];for(int i=0;i<plan.GroupBy.Length;i++)plan.BoundGroup[i]=Bind(plan.GroupBy[i]);}
            for(int i=0;i<plan.Order.Length;i++)if(plan.Order[i].ResultColumn<0)
            {(plan.BoundOrder??=new BoundExpression?[plan.Order.Length])[i]=Bind(plan.Order[i].Expression);}
            if(paths.Length>1)for(int i=0;i<paths.Length;i++)
            {
                var path=paths[i];
                if(i>0)PrepareJoinLocalFilter(plan,path,i);
                path.BoundFilter=Bind(path.Filter);path.BoundOn=Bind(path.OnResidual);
            }
            if(plan.Aggregate && plan.BindingState?.AggregateShortcut is null)foreach(var call in PrepareAggregates(plan).Calls)
            {foreach(var argument in call.Arguments)Bind(argument);Bind(call.Filter);}
        }
        PrepareQueryProperties(plan,paths,metadata,windows);
        if(plan.Aggregate)PrepareAggregateDistinct(plan,paths,metadata,windows);
    }
    private PumaDB.Values.SqlValue EvaluateBound(BoundExpression? bound,SqlExpression expression,SqlRow row,PumaDB.Values.SqlValue[] bindings)
        =>bound is not null?bound.Evaluate(row,bindings):ExpressionRuntime.Evaluate(this,expression,row,bindings);
    // VDBE comparisons branch on SQL truth without materializing a result
    // register. Preserve the interpreter for callbacks and omitted VT terms.
    private bool? EvaluateBoundTruth(BoundExpression? bound,SqlExpression expression,SqlRow row,PumaDB.Values.SqlValue[] bindings)
        =>bound is not null?bound.Truth(row,bindings):ExpressionRuntime.Truth(ExpressionRuntime.Evaluate(this,expression,row,bindings));
    internal void PrepareQueryOperands(SqlCommand command)
    {
        switch(command)
        {
            case WithCommand with:PrepareQueryOperands(with.Command);break;
            case InsertCommand {Select: { } query}:_=PrepareQuery(query);break;
            case UpdateCommand {FromPlan: { } from}:_=PrepareQuery(from);break;
            case DeleteCommand {Where:BinaryExpression {Operator:"=" or "==",Right:SubqueryExpression scalar}}:
                // Bind a pure aggregate rowid target once, as select.c/expr.c
                // do for a scalar subquery feeding OP_SeekRowid. This is only
                // preparation; runtime bindings and the current image remain
                // owned by the executing statement.
                if(SqlSemanticValidator.TryGetQuery(scalar,out var nested) && nested!.CorrelationDepth==0 &&
                    nested.Sources is [{Resolved:{Virtual:null,View:null},Query:null,CommonTable:null}] && ShortcutCall(nested) is not null)
                    _=PrepareQuery(nested);
                break;
        }
    }
}
