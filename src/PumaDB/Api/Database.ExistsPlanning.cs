using PumaDB.Sql;
using PumaDB.Schema;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private bool SimpleSubqueryDependencies(SubqueryExpression expression,SelectPlan parent,out ulong dependencies,bool allowAggregate=false,bool allowVolatile=false)
    {
        dependencies=0;
        if(!SqlSemanticValidator.TryGetQuery(expression,out var query) || query is null || !allowAggregate && query.Aggregate ||
            query.With.Length!=0 || query.Compounds.Length!=0 || query.Sources.Length>1 || HasQueryWindows(query))return false;
        foreach(var source in parent.Sources)
            if(source.ResultTable is not null || source.Resolved is not {View:null,Virtual:null})return false;
        foreach(var source in query.Sources)
            if(source.Query is not null || source.CommonTable is not null || source.TableArguments is not null ||
                source.ResultTable is not null || source.Resolved is not {View:null,Virtual:null})return false;
        // whereexpr.c records the outer cursors used by each subquery. Prove
        // this small resolved-query shape without giving all correlated names
        // the same dependency or walking through a shadowed local alias.
        foreach(var item in QueryExpressions(query))if(!Visit(item,ref dependencies))return false;
        if(query.Limit is not null && !Visit(query.Limit,ref dependencies) ||
            query.Offset is not null && !Visit(query.Offset,ref dependencies))return false;
        return true;

        bool Visit(SqlExpression item,ref ulong mask)
        {
            if(item is NameExpression name)
            {
                if(SourceOf(name,query)>=0)return true;
                int source=SourceOf(name,parent);
                if(source>=0)mask|=1UL<<source;
                // A reference beyond parent belongs to the already available
                // enclosing execution. Binding has validated that scope.
                return name.BoundColumn is not null || name.Parts.Count==1 &&
                    (SchemaNames.Equal(name.Parts[0],"true") || SchemaNames.Equal(name.Parts[0],"false"));
            }
            if(item is SubqueryExpression or ExistsExpression or InExpression {Query:not null} or RaiseExpression)return false;
            // Filter placement follows correlated cursor dependencies even
            // with volatile callbacks. Access keys and selectivity proofs
            // retain the deterministic-only boundary.
            if(item is CallExpression call && (call.VirtualFunction is not null || call.IsWindow ||
                call.FunctionInfo is not {Scalar:true,Deterministic:true} &&
                !(allowVolatile && call.FunctionInfo is {Scalar:true}) &&
                !(allowAggregate && call.Function is null && call.AggregateOwnerDepth==0 && AggregateCall(call))))return false;
            foreach(var child in QueryChildren(item))if(!Visit(child,ref mask))return false;
            return true;
        }
        static int SourceOf(NameExpression name,SelectPlan plan)
        {
            // A renamed local alias uses its binding expression instead of
            // copying a column symbol. Match that exact qualified reference;
            // unqualified names still require their resolved table identity.
            var column=name.BoundColumn;
            string? alias=column?.Binding is NameExpression binding?binding.Parts[^2]:column?.Alias??column?.Table;
            for(int i=0;i<plan.Sources.Length;i++)
            {
                var source=plan.Sources[i];
                if(column?.Definition is not null)
                {
                    if(ReferenceEquals(column.Definition,source.Resolved?.Table) && SchemaNames.Equal(alias!,source.Alias))return i;
                }
                else if(name.Parts.Count>=2 && SchemaNames.Equal(name.Parts[^2],source.Alias) &&
                    (name.Parts.Count==2 || SchemaNames.Equal(name.Parts[0],source.Resolved!.Schema.Name)))return i;
            }
            return -1;
        }
    }

    private void AdjustExistsOutput(QueryAccess access,SelectPlan plan,int source,SqlExpression? predicate)
    {
        if(predicate is BinaryExpression {Operator:"AND"} and)
        {AdjustExistsOutput(access,plan,source,and.Left);AdjustExistsOutput(access,plan,source,and.Right);return;}
        if(predicate is not ExistsExpression exists || !SimpleSubqueryDependencies(exists.Query,plan,out ulong mask))return;
        ulong own=1UL<<source,available=source>=63?ulong.MaxValue:(own<<1)-1;
        if((mask&own)==0 || (mask&~available)!=0)return;
        // whereLoopOutputAdjust applies its default -1 LogEst residual
        // selectivity (approximately 93.75%) to loop output, not access cost.
        access.EstimatedRows*=.9375;
    }
}
