using System.Buffers;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal sealed record GeneratedTransfer(ResolvedTable Source,(IndexDefinition Source,IndexDefinition Destination)[] Indexes);

    internal GeneratedTransfer? BindGeneratedTransfer(InsertCommand original,InsertCommand bound,ResolvedTable target)
    {
        // insert.c/xferOptimization accepts SELECT * with generated columns
        // only when its raw-record transfer needs no ordinary INSERT fallback.
        var dest=target.Table;var select=original.Select;
        if(select is null || original.Columns is not null || original.Upsert is not null || original.Returning.Length!=0 ||
            target.Virtual is not null || target.View is not null || dest.WithoutRowid || !dest.Columns.Any(c=>c.GeneratedSql is not null) ||
            select.Advanced || select.Sources.Length!=1 || select.Sources[0].On is not null || select.Where is not null || select.Order.Length!=0 ||
            select.GroupBy.Length!=0 || select.Having is not null || select.Limit is not null || select.Offset is not null || select.Distinct ||
            select.Columns is not [NameExpression {Parts.Count:1} star] || star.Parts[0]!="*" ||
            original.Conflict is not (ConflictAction.Abort or ConflictAction.Rollback) || ForeignKeys && dest.ForeignKeys.Count!=0)
            return null;
        for(int timing=0;timing<3;timing++)if(BoundTriggers(target,TriggerEvent.Insert,(TriggerTiming)timing).Length!=0)return null;
        var source=bound.Select!.Sources[0].Resolved;
        if(source is null || source.Virtual is not null || source.View is not null)return null;
        var src=source.Table;
        if(source.Schema==target.Schema && src.RootPage==dest.RootPage || src.WithoutRowid || src.Columns.Count!=dest.Columns.Count ||
            src.RowidAlias!=dest.RowidAlias || dest.Strict && !src.Strict || source.Schema.EncodingCache!=target.Schema.EncodingCache)return null;
        bool Same(string? a,string? b)
        {
            if(a is null || b is null)return a is null && b is null;
            SqlExpression Normalize(string sql,TableDefinition table)=>MapExpression(ParsedExpression(sql),n=>
                new NameExpression(["#"+table.RequireColumn(n.Parts[^1]).ToString(System.Globalization.CultureInfo.InvariantCulture)]));
            return SameAggregateExpression(Normalize(a,src),Normalize(b,dest),bound.Select);
        }
        for(int i=0;i<dest.Columns.Count;i++)
        {
            var a=src.Columns[i];var b=dest.Columns[i];
            if(a.Affinity!=b.Affinity || !SchemaNames.Equal(a.Collation,b.Collation) || b.NotNull && !a.NotNull ||
                a.Stored!=b.Stored || !Same(a.GeneratedSql,b.GeneratedSql) ||
                dest.Strict && !b.IsAnyType && a.StrictStorageMask!=b.StrictStorageMask ||
                i>0 && b.GeneratedSql is null && a.DefaultSql!=b.DefaultSql)return null;
        }
        if(dest.Checks.Any(b=>!src.Checks.Any(a=>Same(a.ExpressionSql,b.ExpressionSql))))return null;
        var pairs=new List<(IndexDefinition,IndexDefinition)>();
        foreach(var index in target.Schema.Catalog.Indexes.Values)
        {
            if(!SchemaNames.Equal(index.TableName,dest.Name))continue;
            // These need the empty-destination fallback in SQLite. That
            // fallback rejects SELECT *'s generated-column count at prepare.
            if(dest.RowidAlias<0 || index.Unique)return null;
            bool Compatible(IndexDefinition candidate)
            {
                if(!SchemaNames.Equal(candidate.TableName,src.Name) || candidate.Terms.Count!=index.Terms.Count ||
                    candidate.Unique!=index.Unique || !Same(candidate.WhereSql,index.WhereSql))return false;
                for(int i=0;i<index.Terms.Count;i++)
                {
                    var a=candidate.Terms[i];var b=index.Terms[i];
                    if(a.Descending!=b.Descending || !SchemaNames.Equal(a.Collation,b.Collation) || !Same(a.ExpressionSql,b.ExpressionSql))return false;
                }
                return true;
            }
            var match=source.Schema.Catalog.Indexes.Values.FirstOrDefault(Compatible);if(match is null)return null;
            pairs.Add((match,index));
        }
        return new(source,pairs.ToArray());
    }

    private List<SqlValue[]> InsertGeneratedTransfer(InsertCommand command,ResolvedTable target,GeneratedTransfer transfer)
    {
        var source=transfer.Source;MarkSchemaRead(source.Schema);EnlistWrite(target.Schema);
        var cursor=source.Schema.Tree.CreateReadCursor(source.Table.RootPage);long maximum=0;
        long? destinationMaximum=target.Schema.Tree.LastRowId(target.Table.RootPage);
        byte[]? scratch=null;
        try
        {
        if(cursor.SeekPosition(long.MinValue))do
        {
            Tick();var cell=CopyTransferRecord(cursor.CurrentTransferCell(ref scratch,out long rowid,out int recordOffset,out int recordLength),ref scratch);
            long sourceRowid=rowid;var record=cell.Slice(recordOffset,recordLength);
            if(target.Table.RowidAlias<0)rowid=destinationMaximum==long.MaxValue?NextRowid(target):(destinationMaximum??0)+1;
            // Source rowids arrive in order. Once past the destination's old
            // maximum, OP_NotExists is known to succeed; preserve the table's
            // append cursor instead of seeking each new row a second time.
            else if(destinationMaximum is long last && rowid<=last && target.Schema.Tree.SeekTable(target.Table.RootPage,rowid) is not null)
                ThrowUnique(target.Table,null,command.Conflict);
            if(recordOffset!=0 && rowid==sourceRowid)
                target.Schema.Tree.UpsertTransferredTableCell(target.Table.RootPage,rowid,cell,recordOffset,recordLength);
            else target.Schema.Tree.UpsertTable(target.Table.RootPage,rowid,record);
            MarkRowChanged(target.Schema,target.Table.Name,rowid);_pendingChanges++;LastInsertRowId=rowid;maximum=Math.Max(maximum,rowid);
            if(destinationMaximum is null || rowid>destinationMaximum)destinationMaximum=rowid;
            NotifyUpdate(UpdateOperation.Insert,target,rowid);
        }while(cursor.NextPosition());
        foreach(var (from,to) in transfer.Indexes)
        {
            var fields=IndexFields(to,target.Table);var key=new SqlValue[fields.Length];
            var index=source.Schema.Tree.CreateIndexReadCursor(from.RootPage,fields);
            if(index.Seek([]))do
            {
                var record=CopyTransferRecord(index.CurrentTransferRecord(ref scratch),ref scratch);
                Tick();int count=RecordCodec.CountColumns(record);
                if(count!=key.Length)throw new EngineException(ResultCode.Corrupt,"Invalid transfer index record width.");
                if(target.Schema.Tree.TryAppendTransferredIndexRecord(to.RootPage,record,fields))continue;
                RecordCodec.DecodeInto(record,key,source.Schema.EncodingCache);
                target.Schema.Tree.InsertEncodedIndex(to.RootPage,record,key.AsSpan(0,count),fields);
            }while(index.Next());
        }
        if(target.Table.AutoIncrement)UpdateSequence(target,maximum);
        return [];
        }
        finally{if(scratch is not null)ArrayPool<byte>.Shared.Return(scratch,clearArray:true);}
    }

    private static ReadOnlySpan<byte> CopyTransferRecord(ReadOnlySpan<byte> record,ref byte[]? scratch)
    {
        // OP_RowCell uses a reusable transfer buffer. Source and destination
        // are different trees, but may share a one-page cache: take ownership
        // before any destination pager access can evict the borrowed source.
        // Streaming the index also bounds memory by record width, not row count.
        if(scratch is null || scratch.Length<record.Length)
        {
            byte[] next=ArrayPool<byte>.Shared.Rent(record.Length);
            if(scratch is not null)ArrayPool<byte>.Shared.Return(scratch,clearArray:true);
            scratch=next;
        }
        record.CopyTo(scratch);
        return scratch.AsSpan(0,record.Length);
    }
}
