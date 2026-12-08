using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private List<SqlValue[]> UpdateWindowFrom(UpdateCommand command,UpdateBinding prepared,SelectPlan plan,SqlValue[] bindings)
    {
        var target=prepared.Target;var table=target.Table;
        if(target.Schema.Pager.ReadOnly)throw new EngineException(ResultCode.ReadOnly,"attempt to write a readonly database");
        bool identity=target.View is null && !table.WithoutRowid;
        int width=table.Columns.Count,assignmentStart=width+(identity?1:0);
        var module=target.Virtual?.Table;
        if(module is not null)
        {
            EnlistVirtual(module);
            foreach(var path in QueryPaths(plan))
                if(path.Virtual is { } access && ReferenceEquals(path.Table?.Table,table) && SchemaNames.Equal(path.Source.Alias,command.Alias??table.Name))
                    access.ReadRowId=true;
        }
        // updateFromSelect buffers all RHS values before writing. Ordinary
        // targets replace duplicate identities (SRT_Upfrom); views and virtual
        // tables preserve every result (SRT_Table). Reuse the normal bounded
        // window pipeline, spill store and stable sorter for those two sinks.
        bool unique=target.View is null && module is null;
        var collations=unique?RowIdentityCollations(table):[];
        var comparer=unique?new QueryKeyComparer(collations,ConnectionEncoding):null;
        using var sorter=unique?new RecordSorter(Options.Vfs??PlatformVfs.Default,QueryMemoryBytes,Limits[LimitCategory.WorkerThreads],
            Comparer<RecordSorter.Entry>.Create((a,b)=>{int order=comparer!.Compare(a.Keys,b.Keys);return order!=0?order:a.Sequence.CompareTo(b.Sequence);})):null;
        using var rows=unique?null:new EphemeralRowStore(QueryMemoryBytes,Options.Vfs);
        try
        {
            foreach(var values in StreamQuery(plan,bindings))
            {
                if(sorter is null){rows!.Add(values);continue;}
                var key=identity?[values[width]]:RowIdentity(table,SqlRow.Single(table,0,values[..width]));
                if(key[0].Type==StorageClass.Null)continue;
                sorter.Add(key,values);
            }
            IEnumerable<SqlValue[]> Inputs()
            {
                if(sorter is null){foreach(var values in rows!)yield return values;yield break;}
                RecordSorter.Entry? previous=null;
                foreach(var entry in sorter.Read())
                {
                    if(previous is not null && !comparer!.Equals(previous.Keys,entry.Keys))yield return previous.Values;
                    previous=entry;
                }
                if(previous is not null)yield return previous.Values;
            }
            List<SqlValue[]> output=[];
            foreach(var values in Inputs())
            {
                long rowid=identity?values[width].ToInteger():0;
                var original=SqlRow.Single(table,rowid,values[..width],command.Alias);
                var assigned=new Dictionary<string,SqlValue>(SchemaNames.Comparer);
                for(int i=0;i<prepared.Names.Length;i++)assigned.Add(prepared.Names[i],values[assignmentStart+i]);
                Tick();
                if(module is not null)
                {
                    bool empty=identity && values[width].Type==StorageClass.Null;
                    var replacement=original.Values;var unchanged=Enumerable.Repeat(!empty,width).ToArray();long? newRowid=empty?null:rowid;
                    for(int i=0;i<prepared.Columns.Length;i++)
                    {
                        int column=prepared.Columns[i];var value=values[assignmentStart+i];
                        if(column<0)newRowid=Rowid(value);else{replacement[column]=value;unchanged[column]=false;}
                    }
                    for(int i=0;i<width;i++)if(unchanged[i])replacement[i]=replacement[i].WithNoChange();
                    var update=new VirtualTableUpdate(empty?null:rowid,newRowid,replacement,command.Conflict,unchanged);
                    if(table.WithoutRowid)
                    {
                        int key=table.RequireColumn(table.PrimaryKey!.Columns[0].ColumnName!);
                        update=update with {OldRowId=null,NewRowId=null,OldKey=values[key],NewKey=replacement[key]};
                    }
                    if(TryVirtualUpdate(module,update,out _))_pendingChanges++;
                    continue;
                }
                // Earlier triggers may have deleted or modified a queued row.
                if(unique)
                {
                    var queue=new MutationRows(target,1);queue.Add(original);
                    original=queue.Reload(this,0,command.Alias);if(original is null)continue;
                }
                try
                {
                    var current=ApplyUpdate(command,prepared,original,assigned,bindings);
                    if(command.Returning.Length!=0)output.Add(Project(command.Returning,current,bindings));
                }
                catch(EngineException error) when(RowConstraints.GetConflictAction(error)==ConflictAction.Ignore){ }
            }
            return output;
        }
        finally{Count(StatementStatus.SpillBytes,(sorter?.SpillBytes??0)+(rows?.SpillBytes??0));}
    }
}
