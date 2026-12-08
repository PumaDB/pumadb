using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using PumaDB.Values;

namespace PumaDB.Core;

public static partial class RecordCodec
{
    // Covering numeric indexes commonly have two to four one-byte serials.
    // Prove the exact header and complete body once, then fill the cursor's
    // fixed registers. Text, wide records and nonminimal headers stay general.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static int DecodeIndexInto(ReadOnlySpan<byte> record,Span<SqlValue> values,TextEncoding encoding)
    {
        int count=values.Length,header=count+1;
        if(count is <2 or >4 || record.Length<header || record[0]!=header)return DecodeInto(record,values,encoding);
        int a=record[1],b=record[2],c=count>=3?record[3]:0,d=count==4?record[4]:0;
        if(a>9 || b>9 || c>9 || d>9)return DecodeInto(record,values,encoding);
        ReadOnlySpan<byte> sizes=[0,1,2,3,4,6,8,8,0,0];
        int sa=sizes[a],sb=sizes[b],sc=sizes[c],sd=sizes[d];
        if(record.Length!=header+sa+sb+sc+sd)return DecodeInto(record,values,encoding);
        SqliteText.Validate(encoding);
        WorkDiagnostics.Count(WorkCounter.RecordDecodes);WorkDiagnostics.Count(WorkCounter.DecodedFields,count);
        values[0]=NumericIndexField(record.Slice(header,sa),a);
        values[1]=NumericIndexField(record.Slice(header+sa,sb),b);
        if(count>=3)values[2]=NumericIndexField(record.Slice(header+sa+sb,sc),c);
        if(count==4)values[3]=NumericIndexField(record.Slice(header+sa+sb+sc,sd),d);
        return count;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static SqlValue NumericIndexField(ReadOnlySpan<byte> data,int type)=>type switch
    {
        0=>SqlValue.Null,8 or 9=>SqlValue.FromInteger(type-8),
        1=>SqlValue.FromInteger((sbyte)data[0]),2=>SqlValue.FromInteger(BinaryPrimitives.ReadInt16BigEndian(data)),
        3=>SqlValue.FromInteger(((long)(sbyte)data[0]<<16)|BinaryPrimitives.ReadUInt16BigEndian(data[1..])),
        4=>SqlValue.FromInteger(BinaryPrimitives.ReadInt32BigEndian(data)),
        5=>SqlValue.FromInteger(((long)BinaryPrimitives.ReadInt16BigEndian(data)<<32)|BinaryPrimitives.ReadUInt32BigEndian(data[2..])),
        6=>SqlValue.FromInteger(BinaryPrimitives.ReadInt64BigEndian(data)),
        _=>SqlValue.FromReal(BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64BigEndian(data)))
    };
}
