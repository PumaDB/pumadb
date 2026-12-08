using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private readonly struct ColumnPercentile(int column,PercentileAccumulator state,SqlValue fraction)
    {
        internal readonly int Column=column;
        internal readonly PercentileAccumulator State=state;
        internal readonly SqlValue Fraction=fraction;
    }

    private static ColumnPercentile[]? BindColumnPercentiles(SelectPlan plan,QueryAccess path,PreparedAggregates prepared,SqlRow metadata,SqlValue[] bindings)
    {
        ColumnPercentile[]? result=null;
        for(int i=0;i<prepared.Calls.Length;i++)
        {
            var call=prepared.Calls[i];string name=call.Name.ToLowerInvariant();
            if(call.Function is not null || !PercentileAccumulator.IsFunction(name) || call.Distinct ||
                call.Filter is not null || call.AggregateOrder is {Length:>0})return null;
            int column=plan.BoundOperands?.GetValueOrDefault(call.Arguments[0])?.SingleColumn(metadata)??-1;
            if(column<0)return null;
            if(path.Index is not null)column=Array.IndexOf(path.IndexColumns,column);
            if(column<0)return null;
            SqlValue fraction=default;
            if(name!="median" && plan.BoundOperands?.GetValueOrDefault(call.Arguments[1])?.TryConstant(bindings,out fraction)!=true)return null;
            (result??=new ColumnPercentile[prepared.Calls.Length])[i]=new(column,new(name),fraction);
        }
        return result;
    }

    private static int[]? BindPercentileGroups(SelectPlan plan,QueryAccess path,SqlRow metadata)
    {
        var columns=new int[plan.GroupBy.Length];
        for(int i=0;i<columns.Length;i++)
        {
            int ordinal=plan.BoundGroup?[i]?.SingleColumn(metadata)??-1;
            if(ordinal<0 || (columns[i]=Array.IndexOf(path.IndexColumns,ordinal))<0)return null;
        }
        return columns;
    }

    private SqlRow AggregateColumnPercentileScan(QueryAccess path,PreparedAggregates prepared,SqlRow? outer,ColumnPercentile[] states)
    {
        var target=path.Table!;MarkSchemaRead(target.Schema);var encoding=target.Schema.EncodingCache;
        var cursor=target.Schema.Tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
        var cells=new SqlValue[path.Fields.Length];var values=new SqlValue[target.Table.Columns.Count];
        bool first=true,found=cursor.Seek([]);long firstRowid=0;
        int shared=states[0].Column;
        for(int i=1;i<states.Length;i++)if(states[i].Column!=shared){shared=-1;break;}
        while(found)
        {
            Tick();Count(StatementStatus.FullScanSteps);
            var record=cursor.CurrentRecord();
            if(!first && shared>=0)
            {
                SqlValue value=RecordCodec.DecodeColumn(record,shared,encoding,out int count);
                if(count!=cells.Length)throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
                foreach(ref readonly var state in states.AsSpan())state.State.StepConstant(in value,in state.Fraction);
            }
            else
            {
                if(RecordCodec.DecodeIndexInto(record,cells,encoding)!=cells.Length)
                    throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
                if(first)
                {
                    first=false;firstRowid=cells[^1].ToInteger();
                    CopyPercentileCoveringRow(path,cells,values,firstRowid);
                }
                foreach(ref readonly var state in states.AsSpan())state.State.StepConstant(in cells[state.Column],in state.Fraction);
            }
            // No application expression can mutate this source during the
            // loop; progress callbacks have the usual restricted API contract.
            found=cursor.Next();
        }
        return FinishColumnPercentiles(SqlRow.Single(target.Table,firstRowid,values,path.Source.Alias,outer),prepared,states);
    }

    private SqlRow AggregateTableColumnPercentiles(QueryAccess path,PreparedAggregates prepared,SqlRow? outer,ColumnPercentile[] states)
    {
        var target=path.Table!;MarkSchemaRead(target.Schema);var encoding=target.Schema.EncodingCache;
        var cursor=target.Schema.Tree.CreateReadCursor(target.Table.RootPage);
        var values=new SqlValue[target.Table.Columns.Count];SqlRow? representative=null;
        int shared=states[0].Column;
        for(int i=1;i<states.Length;i++)if(states[i].Column!=shared){shared=-1;break;}
        bool found=cursor.SeekPosition(long.MinValue);
        while(found)
        {
            Tick();Count(StatementStatus.FullScanSteps);
            var record=cursor.CurrentRecord(out long rowid);
            if(representative is not null && shared>=0)
            {
                var value=RecordCodec.DecodeColumn(record,shared,encoding,out int count);
                if(count==values.Length)
                {
                    if(shared==target.Table.RowidAlias)value=SqlValue.FromInteger(rowid);
                    else if(target.Table.Columns[shared].Affinity==Affinity.Real && value.Type==StorageClass.Integer)value=SqlValue.FromReal(value.Integer);
                    foreach(ref readonly var state in states.AsSpan())state.State.StepConstant(in value,in state.Fraction);
                    found=cursor.NextAfter(rowid);continue;
                }
                // ALTER TABLE defaults and shortened historical records still
                // require the logical-row decoder. DecodeColumn validates the
                // entire physical record, including unselected corrupt fields.
            }
            var decoded=DecodeAccessRow(path,record,rowid,encoding,values);
            if(!ReferenceEquals(decoded,values))decoded.CopyTo(values,0);
            representative??=SqlRow.Single(target.Table,rowid,(SqlValue[])values.Clone(),path.Source.Alias,outer);
            foreach(ref readonly var state in states.AsSpan())state.State.StepConstant(in values[state.Column],in state.Fraction);
            found=cursor.IsCurrent?cursor.NextPosition():rowid!=long.MaxValue && cursor.SeekPosition(rowid+1);
        }
        representative??=SqlRow.Single(target.Table,0,values,path.Source.Alias,outer);
        return FinishColumnPercentiles(representative,prepared,states);
    }

    private static void CopyPercentileCoveringRow(QueryAccess path,SqlValue[] cells,SqlValue[] values,long rowid)
    {
        for(int i=0;i<path.IndexColumns.Length;i++)if(path.IndexColumns[i]>=0)values[path.IndexColumns[i]]=cells[i];
        CopyIndexExpressions(path,cells,values);
        foreach(int i in path.RealColumns)if(values[i].Type==StorageClass.Integer)values[i]=SqlValue.FromReal(values[i].Integer);
        if(path.Table!.Table.RowidAlias>=0)values[path.Table.Table.RowidAlias]=SqlValue.FromInteger(rowid);
    }

    private static SqlRow FinishColumnPercentiles(SqlRow row,PreparedAggregates prepared,ColumnPercentile[] states)
    {
        row.AggregateValues=new(ReferenceEqualityComparer.Instance);
        for(int i=0;i<states.Length;i++)row.AggregateValues.Add(prepared.Calls[i],states[i].State.Value());
        foreach(var alias in prepared.Aliases)row.AggregateValues.Add(alias.Duplicate,row.AggregateValues[alias.Original]);
        return row;
    }

    private IEnumerable<SqlRow> AggregateColumnPercentiles(QueryAccess path,PreparedAggregates prepared,SqlRow? outer,
        ColumnPercentile[] states,int[] groupColumns,QueryKeyComparer groups,bool reverse)
    {
        // The VDBE feeds OP_Column's register directly to AggStep. Plain
        // column percentiles need neither a logical row nor generic expression
        // dispatch for each input. Keep full record validation and decode the
        // first representative row for SQLite's bare-column result contract.
        var target=path.Table!;MarkSchemaRead(target.Schema);var encoding=target.Schema.EncodingCache;
        var cursor=target.Schema.Tree.CreateIndexReadCursor(path.Index!.RootPage,path.Fields);
        var cells=new SqlValue[path.Fields.Length];
        var group=new SqlValue[groupColumns.Length];var previous=new SqlValue[groupColumns.Length];
        SqlRow? representative=null;
        bool found=reverse?cursor.SeekReverse([]):cursor.Seek([]);
        while(found)
        {
            Tick();Count(StatementStatus.FullScanSteps);
            if(RecordCodec.DecodeIndexInto(cursor.CurrentRecord(),cells,encoding)!=cells.Length)
                throw new EngineException(ResultCode.Corrupt,"Invalid index record width.");
            for(int i=0;i<group.Length;i++)group[i]=cells[groupColumns[i]];
            if(representative is null || !groups.Equals(previous,group))
            {
                if(representative is not null)
                {
                    yield return FinishColumnPercentiles(representative,prepared,states);
                    foreach(var state in states)state.State.ResetGroup();
                }
                group.CopyTo(previous,0);
                var values=new SqlValue[target.Table.Columns.Count];long rowid=cells[^1].ToInteger();
                CopyPercentileCoveringRow(path,cells,values,rowid);
                representative=SqlRow.Single(target.Table,rowid,values,path.Source.Alias,outer);
            }
            foreach(ref readonly var state in states.AsSpan())state.State.StepConstant(in cells[state.Column],in state.Fraction);
            // A grouped result can yield to another statement. Retain the
            // complete owned key and restore after changes to the pager image.
            found=group.Length==0 || cursor.IsCurrent?(reverse?cursor.Previous():cursor.Next()):
                reverse?cursor.SeekReverse(cells,beforePrefix:true):cursor.Seek(cells,afterPrefix:true);
        }
        if(representative is null && group.Length==0)
            representative=SqlRow.Single(target.Table,0,new SqlValue[target.Table.Columns.Count],path.Source.Alias,outer);
        if(representative is not null)yield return FinishColumnPercentiles(representative,prepared,states);
    }
}
