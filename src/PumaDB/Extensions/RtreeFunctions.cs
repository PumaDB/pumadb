using System.Buffers.Binary;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
namespace PumaDB.Extensions;
internal static class RtreeFunctions
{
    internal static SqlValue Evaluate(Database db,string name,SqlValue[] args)
    {
        if(name=="rtreecheck")
        {
            if(args.Length is <1 or >2)throw new EngineException(ResultCode.Error,"wrong number of arguments to function rtreecheck()");
            ResolvedTable target;
            try{target=db.ResolveTable(new(args.Length==2?args[0].GetText():"main",args[^1].GetText()));}
            catch(EngineException e) when(e.Code==ResultCode.Error){throw new EngineException(ResultCode.Error,"SQL logic error");}
            if(target.Virtual?.Table is not RtreeTable table)
            {
                // rtreeCheckTable can diagnose an impossible dimension count
                // without opening shadow tables. Otherwise their absence is
                // a SQL error, including inside CREATE TABLE AS SELECT.
                if(target.Table.Columns.Count<3)return SqlValue.FromText("Schema corrupt or not an rtree");
                throw new EngineException(ResultCode.Error,"SQL logic error");
            }
            try
            {
                var errors=db.VirtualCall(()=>table.CheckIntegrity());return SqlValue.FromText(errors.Count==0?"ok":string.Join('\n',errors));
            }
            catch(EngineException e) when(e.Code==ResultCode.Error)
            {throw new EngineException(ResultCode.Error,"SQL logic error");}
        }
        var blob=args[^1].Cast(Affinity.Blob);
        if(name=="rtreedepth"){if(args[^1].Type!=StorageClass.Blob || blob.ByteLength<2)throw new EngineException(ResultCode.Error,"Invalid argument to "+name+"()");return SqlValue.FromInteger(BinaryPrimitives.ReadUInt16BigEndian(blob.Bytes));}
        int dimensions=(int)args[0].ToInteger(),size=8+8*dimensions;
        if(dimensions is <1 or >5 || blob.ByteLength<4)return SqlValue.Null;
        int count=BinaryPrimitives.ReadUInt16BigEndian(blob.Bytes[2..]);if(count>(blob.ByteLength-4)/size)return SqlValue.Null;
        var text=new System.Text.StringBuilder();
        for(int i=0,at=4;i<count;i++,at+=size)
        {
            if(i>0)text.Append(' ');text.Append('{').Append(BinaryPrimitives.ReadInt64BigEndian(blob.Bytes[at..]));
            for(int j=0;j<2*dimensions;j++)text.Append(' ').Append(SqliteNumeric.PrintfReal(BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(blob.Bytes[(at+8+4*j)..])),'g',-1,false,false,false,'\0',false));
            text.Append('}');
        }
        return SqlValue.FromText(text.ToString());
    }
}
