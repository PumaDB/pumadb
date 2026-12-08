using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SqlExpression? AggregateDistinctOrder(SelectPlan plan)
    {
        // select.c asks WHERE_WANT_DISTINCT for a single DISTINCT accumulator.
        // Other aggregates may depend on their input order; keep their costing.
        if(!plan.Aggregate || plan.GroupBy.Length!=0 || plan.OuterAggregates.Length!=0 ||
            plan.Columns is not [CallExpression {Distinct:true,Arguments:[var argument]} call])return null;
        foreach(var source in plan.Sources)if(source.Join is "RIGHT" or "FULL")return null;
        if(StripCollation(argument) is not NameExpression || !AggregateCall(call))return null;
        // The single result owns the sole accumulator when no other clause can
        // introduce one. Do not rebuild aggregate metadata for rejected join
        // candidates merely to establish this fact.
        if(plan.Order.Length==0 && plan.Having is null)return argument;
        return !HasQueryWindows(plan) && PrepareAggregates(plan).Calls.Length==1?argument:null;
    }

    private void PrepareAggregateDistinct(SelectPlan plan,QueryAccess[] paths,SqlRow metadata,bool windows)
    {
        if(windows || plan.BindingState is not {AggregateShortcut:null,Aggregates:{ } prepared} || paths.Length==0)return;
        bool needed=false;foreach(var call in prepared.Calls)needed|=call.Distinct;
        if(!needed)return;
        var path=paths[0];
        if(path.Table is not {View:null,Virtual:null} table || path.Alternatives is not null || path.Automatic is not null)return;
        foreach(var source in plan.Sources)if(source.Join is "RIGHT" or "FULL")return;
        // A group sorter changes the input sequence; adjacency in the original
        // index is useful only when groups already arrive together.
        if(plan.GroupBy.Length!=0 && (paths.Length!=1 || plan.BindingState.Properties?.GroupContiguous!=true))return;
        for(int i=0;i<prepared.Calls.Length;i++)
        {
            var call=prepared.Calls[i];
            if(!call.Distinct || call.Arguments.Count!=1)continue;
            var argument=call.Arguments[0];var bare=StripCollation(argument);
            if(bare is not (LiteralExpression or ParameterExpression) &&
                (bare is not NameExpression name || !IsLocalSeekColumn(table,path.Source,name)))continue;
            var strategy=DistinctStrategy.Unordered;
            if(bare is NameExpression rowid && !table.Table.WithoutRowid && IsRowid(table.Table,rowid.Parts[^1]))
            {
                // One outer row may repeat through inner/LEFT loops, but its
                // copies remain adjacent. A single source has unique rowids.
                strategy=paths.Length==1?DistinctStrategy.Unique:DistinctStrategy.Adjacent;
            }
            else
            {
                ReadOnlySpan<SqlExpression> grouping=plan.GroupBy.Length==0?[argument]:[..plan.GroupBy,argument];
                if(QueryGroupContiguous(path,grouping,metadata))strategy=DistinctStrategy.Adjacent;
            }
            if(strategy!=DistinctStrategy.Unordered)
                (prepared.Distinct??=new DistinctStrategy[prepared.Calls.Length])[i]=strategy;
        }
    }

    private sealed class AdjacentAggregateDistinct(BuiltinCollation collation,TextEncoding encoding):IDisposable
    {
        private SqlValue _previous;
        private bool _seen;
        internal bool Add(SqlValue value)
        {
            // select.c's ordered DISTINCT compares the prior argument register.
            // Keep one owned value: input registers may change at the next row,
            // and managed aggregate callbacks must see the first NULL too.
            if(_seen && SqlValue.Compare(_previous,value,collation,encoding)==0)return false;
            _previous=value.OwnedCopy();_seen=true;return true;
        }
        public void Dispose(){_previous=default;_seen=false;}
    }
}
