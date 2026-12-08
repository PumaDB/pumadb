using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

// OP_Column's TYPEOF/LENGTH flags can answer from validated serial metadata.
// This bounded synchronous consumer never stores a borrowed record or returns
// borrowed text/BLOBs. Ordinary values still use the owning decoder.
internal sealed class DeferredRecordProjection
{
    private enum Kind:byte { Value,Length,Octets,Type }
    private readonly record struct Output(int Column,Kind Kind,bool Real);
    private readonly Output[] _outputs;
    private readonly int _columns,_rowidAlias;
    private static readonly SqlValue[] Types=[SqlValue.FromText("null"),SqlValue.FromText("integer"),SqlValue.FromText("real"),SqlValue.FromText("text"),SqlValue.FromText("blob")];
    private DeferredRecordProjection(Output[] outputs,int columns,int rowidAlias)
    {_outputs=outputs;_columns=columns;_rowidAlias=rowidAlias;}
    internal static DeferredRecordProjection? TryCreate(SqlExpression[] expressions,TableDefinition table)
    {
        if(table.Columns.Count>64 || expressions.Length>64 || !Array.Exists(expressions,e=>e is CallExpression))return null;
        var outputs=new Output[expressions.Length];bool useful=false;
        for(int i=0;i<expressions.Length;i++)
        {
            var expression=expressions[i];Kind kind=Kind.Value;
            if(expression is CallExpression {Function:null,VirtualFunction:null,IsWindow:false,Arguments.Count:1} call && call.Window.Count==0)
            {
                kind=call.Name.ToLowerInvariant() switch{"length"=>Kind.Length,"octet_length"=>Kind.Octets,"typeof"=>Kind.Type,_=>Kind.Value};
                if(kind==Kind.Value)return null;expression=call.Arguments[0];useful=true;
            }
            if(expression is not NameExpression name)return null;
            int column=table.FindColumn(name.Parts[^1]);
            if(column<0 && !(SchemaNames.Equal(name.Parts[^1],"rowid") || SchemaNames.Equal(name.Parts[^1],"oid") || SchemaNames.Equal(name.Parts[^1],"_rowid_")))return null;
            outputs[i]=new(column,kind,column>=0 && table.Columns[column].Affinity==Affinity.Real);
        }
        return useful?new(outputs,table.Columns.Count,table.RowidAlias):null;
    }
    internal bool Evaluate(ReadOnlySpan<byte> record,long rowid,TextEncoding encoding,Span<SqlValue> output,int payloadLength=-1)
    {
        // A wide serial header can itself overflow. The ordinary owning
        // decoder remains the fallback for that uncommon representation.
        if(payloadLength>record.Length && (!SqliteVarint.TryRead(record,out ulong header,out _) || header>(ulong)record.Length))return false;
        Span<RecordCodec.StoredField> fields=stackalloc RecordCodec.StoredField[_columns];
        if(RecordCodec.FieldLocations(record,fields,encoding,payloadLength)!=_columns)return false;
        for(int i=0;i<_outputs.Length;i++)
        {
            var spec=_outputs[i];bool id=spec.Column<0 || spec.Column==_rowidAlias;
            var field=id?default:fields[spec.Column];
            ulong type=id?6:field.Type;
            // Serial type 7 can contain an on-disk NaN. SQLite converts that
            // payload to SQL NULL; its storage type cannot come from the
            // serial header alone (vdbe.c OP_Column / sqlite3VdbeSerialGet).
            if(spec.Kind==Kind.Type && type!=7)
            {
                int storage=type==0?0:type==7?2:type<12?(spec.Real?2:1):(type&1)==0?4:3;
                output[i]=Types[storage];continue;
            }
            if(type>=12 && spec.Kind!=Kind.Value)
            {
                WorkDiagnostics.Count(WorkCounter.DeferredFieldBytes,field.Length);
                bool blob=(type&1)==0;
                if(!blob && spec.Kind==Kind.Length && field.Length!=0 && field.Offset>record.Length-field.Length)return false;
                output[i]=spec.Kind switch
                {
                    Kind.Type=>Types[blob?4:3],
                    Kind.Octets=>SqlValue.FromInteger(field.Length),
                    _=>SqlValue.FromInteger(blob || field.Length==0?field.Length:encoding==TextEncoding.Utf8?
                        SqliteText.CharacterLength(record.Slice(field.Offset,field.Length)):
                        SqliteText.CharacterLength(SqlValue.FromText(record.Slice(field.Offset,field.Length),encoding,stripBom:false).Cast(Affinity.Text).Bytes))
                };
                continue;
            }
            if(!id && field.Length!=0 && field.Offset>record.Length-field.Length)return false;
            var value=id?SqlValue.FromInteger(rowid):field.Type>=12 && field.Length==0?
                SqlValue.FromOwnedBytes((field.Type&1)==0?StorageClass.Blob:StorageClass.Text,[],encoding):RecordCodec.DecodeField(record,field,encoding);
            if(spec.Real && value.Type==StorageClass.Integer)value=SqlValue.FromReal(value.Integer);
            output[i]=spec.Kind switch
            {
                Kind.Value=>value,
                Kind.Type=>Types[(int)value.Type],
                _ when value.Type==StorageClass.Null=>SqlValue.Null,
                Kind.Length=>SqlValue.FromInteger(SqliteText.CharacterLength(value.Cast(Affinity.Text).Bytes)),
                _=>SqlValue.FromInteger(value.Cast(Affinity.Text).ByteLength*(encoding==TextEncoding.Utf8?1:2))
            };
        }
        return true;
    }
}
