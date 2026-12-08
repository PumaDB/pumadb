using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Json;

internal sealed class JsonAggregate(string name,int limit)
{
    private JsonBinary.Builder? _text;
    private int _count;
    private bool Object=>name.EndsWith("object",StringComparison.Ordinal);
    internal void Step(SqlValue value,SqlValue second)
    {
        if(Object && value.Type==StorageClass.Null)return;
        _text??=new();if(_count++==0)_text.Add(Object?(byte)'{':(byte)'[');else _text.Add((byte)',');
        if(Object){_text.Quoted(SqlitePrintf.ZeroTerminated(value.Cast(Affinity.Text).Bytes));_text.Add((byte)':');value=second;}
        JsonBinary.AppendSql(_text,value);if(_text.Count>=limit)throw new EngineException(ResultCode.TooBig,"string or blob too big");
    }
    internal SqlValue Value()
    {
        int length=_text?.Count??1;var bytes=new byte[length+1];
        if(_text is null)bytes[0]=Object?(byte)'{':(byte)'[';else{_text.Memory.Span.CopyTo(bytes);WorkDiagnostics.Count(WorkCounter.JsonBufferCopiedBytes,length);}
        bytes[length]=Object?(byte)'}':(byte)']';
        if(name.StartsWith("jsonb",StringComparison.Ordinal)){var result=SqlValue.FromOwnedMemory(StorageClass.Blob,JsonBinary.ParseText(bytes).Data);return _count==0?result.WithMetadata(74):result;}
        return SqlValue.FromOwnedMemory(StorageClass.Text,bytes).WithMetadata(74);
    }
}
