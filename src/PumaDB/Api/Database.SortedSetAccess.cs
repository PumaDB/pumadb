using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;
using PumaDB.Storage;

namespace PumaDB.Api;

public sealed partial class Database
{
    private IEnumerable<SqlRow> AlternativeAccessIterator(QueryAccess path,SqlValue[] bindings,SqlRow? context,SqlRow? outer,bool transient)
    {
        bool withoutRowid=path.Table!.Table.WithoutRowid;
        bool filterBranches=path.EnforcedOrPredicate is not null;
        using var rowids=withoutRowid?null:new EphemeralRowidSet(QueryMemoryBytes,Options.Vfs,QuerySpillReporter);
        using var seen=withoutRowid?new EphemeralKeySet(RowIdentityCollations(path.Table.Table),QueryMemoryBytes,Options.Vfs,QuerySpillReporter):null;
        foreach(var branch in path.Alternatives!)
        {
            if(context is not null && branch.InputPredicate is { } gate &&
                ExpressionRuntime.Truth(gate.Evaluate(context,bindings))!=true)continue;
            foreach(var row in AccessIterator(branch,bindings,context,outer,transient:transient))
            {
                if(filterBranches && branch.ResidualWhere is { } residual &&
                    EvaluateBoundTruth(branch.BoundFilter,residual,row,bindings)!=true)continue;
                if(rowids is not null?rowids.Add(row.RowId):seen!.Add(RowIdentity(path.Table.Table,row)))yield return row;
            }
        }
    }
    private static void PrepareRowidSet(QueryAccess path)
    {
        if(path.Index is not null || path.Virtual is not null || path.Alternatives is not null || path.Table!.Table.WithoutRowid ||
            path.Lower is not null || path.Upper is not null ||
            path.Equality is not [{Operator:"IN",Query:null,Values.Length:>=2 and <=64} set])return;
        long previous=0;
        for(int i=0;i<set.Values.Length;i++)
        {
            if(set.Values[i] is not LiteralExpression {Value.Type:StorageClass.Integer} literal || i!=0 && literal.Value.Integer<=previous)return;
            previous=literal.Value.Integer;
        }
        var keys=new long[set.Values.Length];for(int i=0;i<keys.Length;i++)keys[i]=((LiteralExpression)set.Values[i]).Value.Integer;
        path.RowidSet=keys;
    }
    private IEnumerable<SqlRow> SortedSetAccessIterator(QueryAccess path,long[] keys,SqlRow? outer,bool transient)
    {
        var target=path.Table!;MarkSchemaRead(target.Schema);var tree=target.Schema.Tree;var encoding=tree.Encoding;
        var cursor=tree.CreateTableSetCursor(target.Table.RootPage,keys);
        var row=transient?SqlRow.Single(target.Table,0,new SqlValue[target.Table.Columns.Count],path.Source.Alias,outer):null;
        while(cursor.Next())
        {
            Tick();var record=cursor.CurrentRecord(out long id);var values=DecodeAccessRow(path,record,id,encoding,row?.Values);
            if(row is null)yield return SqlRow.Single(target.Table,id,values,path.Source.Alias,outer);
            else{row.Parts[0].RowId=id;if(!ReferenceEquals(values,row.Values))values.CopyTo(row.Values,0);yield return row;}
        }
    }
}
