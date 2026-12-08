using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // OP_Column materializes only columns referenced by the prepared program.
    // Keep complete owned logical rows for retaining consumers, but leave
    // unused cells NULL instead of allocating their text/BLOB payloads.
    private void PrepareAccessColumns(SelectPlan plan,QueryAccess[] paths)
    {
        for(int source=0;source<paths.Length;source++)
        {
            var path=paths[source];var table=path.Table?.Table;
            if(table is null || path.Table!.View is not null || path.Virtual is not null || table.WithoutRowid)
            {path.RequiredColumns=null;continue;}
            var required=path.PlannedColumns??new bool[table.Columns.Count];bool all=false;
            void Visit(SqlExpression expression)
            {
                if(all)return;
                if(expression is NameExpression name)
                {
                    if(name.Parts[^1]=="*"){all=true;return;}
                    if(QuerySource(name,plan)==source){int column=name.ColumnIn(table);if(column>=0)required[column]=true;}
                    return;
                }
                // Subqueries can consume outer columns at any depth. Their
                // correlation dependencies need a separate liveness analysis.
                if(expression is SubqueryExpression or ExistsExpression or InExpression {Query:not null}){all=true;return;}
                foreach(var child in QueryChildren(expression))
                    if(expression is not CallExpression || child is not NameExpression {Parts:var parts} || parts[^1]!="*")Visit(child);
            }
            if(path.PlannedColumns is null)
            {
                foreach(var expression in QueryExpressions(plan))Visit(expression);
                foreach(var call in plan.OuterAggregates)Visit(call);
            }
            if(all)Array.Fill(required,true);
            // OP_Column evaluates virtual generated columns on demand. Extend
            // the projection mask with their dependencies before decoding;
            // unrelated callbacks must not run or fail a safe projection.
            if(RowConstraints.GeneratedOrder(table).Length!=0)
            {
                var visited=new bool[required.Length];
                void Need(int column)
                {
                    required[column]=true;
                    if(visited[column])return;
                    visited[column]=true;
                    if(table.Columns[column] is {GeneratedSql:string sql,Stored:false})Dependencies(ParsedExpression(sql));
                }
                void Dependencies(SqlExpression expression)
                {
                    if(expression is NameExpression name)
                    {int column=name.ColumnIn(table);if(column>=0)Need(column);}
                    foreach(var child in QueryChildren(expression))Dependencies(child);
                }
                for(int i=0;i<required.Length;i++)if(required[i])Need(i);
            }
            List<int>? realColumns=null;
            for(int i=0;i<required.Length;i++)if(required[i] && table.Columns[i].Affinity==Affinity.Real)(realColumns??=[]).Add(i);
            int[] real=realColumns?.ToArray()??[];
            void Set(QueryAccess access)
            {
                access.RequiredColumns=access.PlannedColumns??required;access.RealColumns=real;PrepareRowidSet(access);
                if(access.Alternatives is not null)foreach(var branch in access.Alternatives)Set(branch);
            }
            Set(path);
        }
    }

    private SqlValue[] DecodeAccessRow(QueryAccess path,ReadOnlySpan<byte> record,long rowid,TextEncoding encoding,SqlValue[]? destination=null)
    {
        var table=path.Table!.Table;
        if(path.RequiredColumns is not { } required)return DecodeRow(table,record,rowid,encoding);
        if(table.GeneratedEvaluationOrder is {Length:>0})
            return DecodeGeneratedAccessRow(table,record,rowid,encoding,required);
        var values=destination??new SqlValue[required.Length];
        int count=RecordCodec.DecodeInto(record,values,encoding,required);
        if(count!=required.Length)return DecodeRow(table,record,rowid,encoding);
        foreach(int column in path.RealColumns)if(values[column].Type==StorageClass.Integer)values[column]=SqlValue.FromReal(values[column].Integer);
        if(table.RowidAlias>=0)values[table.RowidAlias]=SqlValue.FromInteger(rowid);
        return values;
    }

    private SqlValue[] DecodeGeneratedAccessRow(TableDefinition table,ReadOnlySpan<byte> record,long rowid,
        TextEncoding encoding,bool[] required)
    {
        // Keep the evaluation closure off the ordinary row-decoding path.
        if(record.Length>Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
        return RowConstraints.FromStored(table,RecordCodec.Decode(record,encoding),rowid,
            (sql,row)=>EvalSql(sql,SqlRow.Single(table,rowid,row),[],pure:true,generated:true),required);
    }
}
