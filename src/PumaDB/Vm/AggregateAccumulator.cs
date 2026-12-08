using System.Buffers;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Vm;

internal sealed class AggregateAccumulator(string name,BuiltinCollation collation,int lengthLimit,TextEncoding encoding=TextEncoding.Utf8)
{
    private PumaDB.Json.JsonAggregate? _json;
    private readonly PercentileAccumulator? _percentile=PercentileAccumulator.IsFunction(name)?new(name):null;
    private SumAccumulator _sum;
    private long _count,_bytes;
    private SqlValue _selected;
    private ArrayBufferWriter<byte>? _text;
    internal bool Step(SqlValue value,SqlValue separator)
    {
        if(_percentile is not null){_percentile.Step(value,separator);return false;}
        if(name.StartsWith("json",StringComparison.Ordinal)){(_json??=new(name,lengthLimit)).Step(value,separator);return false;}
        // func.c minmaxStep leaves the accumulator-load flag clear until
        // the first non-NULL extremum, so all-NULL groups retain the last row.
        if(value.Type==StorageClass.Null)return _count==0 && name is "min" or "max";
        _count++;
        switch(name)
        {
            case "count":return false;
            case "min":case "max":
                int comparison=SqlValue.Compare(value,_selected,collation,encoding);
                if(_count==1 || (name=="min"?comparison<0:comparison>0)){_selected=value;return true;}
                return false;
            case "group_concat":case "string_agg":
                _text??=new();ReadOnlySpan<byte> text=ConcatText(value).Bytes,sep=_count>1?ConcatText(separator).Bytes:default;
                _bytes+=text.Length+sep.Length;
                if(_bytes>lengthLimit)throw new EngineException(ResultCode.TooBig,"string or blob too big");
                _text.Write(sep);_text.Write(text);return false;
            default:_sum.Step(value);return false;
        }
    }
    private SqlValue ConcatText(SqlValue value)
    {
        // sqlite3_value_text interprets a BLOB in the database encoding
        // before func.c appends its UTF-8 representation. Text is already tagged.
        return encoding!=TextEncoding.Utf8 && value.Type==StorageClass.Blob
            ? value.Cast(Affinity.Text,encoding).Reencode(TextEncoding.Utf8)
            : value.Cast(Affinity.Text);
    }
    internal SqlValue Value()=>name switch
    {
        "median" or "percentile" or "percentile_cont" or "percentile_disc"=>_percentile!.Value(),
        "json_group_array" or "json_group_object" or "jsonb_group_array" or "jsonb_group_object"=>(_json??=new(name,lengthLimit)).Value(),
        "count"=>SqlValue.FromInteger(_count),"min" or "max"=>_selected,
        "group_concat" or "string_agg"=>_count==0?SqlValue.Null:SqlValue.FromOwnedBytes(StorageClass.Text,_text!.WrittenSpan.ToArray()),
        _=>_sum.Value(name)
    };
}
