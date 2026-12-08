using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Vm;

// Like KeyInfo.aColl, comparison plans retain the resolved collation callbacks.
// Only custom collations allocate this object; built-in hot paths stay direct.
internal sealed class BoundKeyComparison
{
    private readonly BuiltinCollation[] _collations;
    private readonly CollationCallbacks.Entry?[] _callbacks;
    private readonly TextEncoding _encoding;
    private BoundKeyComparison(BuiltinCollation[] collations,TextEncoding encoding)
    {
        _collations=collations;_encoding=encoding;_callbacks=new CollationCallbacks.Entry?[collations.Length];
        for(int i=0;i<collations.Length;i++)if((int)collations[i]>=3)_callbacks[i]=CollationCallbacks.Bind(collations[i]);
    }
    internal static BoundKeyComparison? TryCreate(BuiltinCollation[] collations,TextEncoding encoding=TextEncoding.Utf8)
    {
        foreach(var collation in collations)if((int)collation>=3)return new(collations,encoding);
        return null;
    }
    internal int Compare(int index,in SqlValue left,in SqlValue right)
    {
        if((uint)index<(uint)_callbacks.Length && _callbacks[index] is { } callback && left.Type==StorageClass.Text && right.Type==StorageClass.Text)
        {
            WorkDiagnostics.Count(WorkCounter.CustomCollationConvertedBytes,
                (left.Encoding==TextEncoding.Utf8?0:left.ByteLength)+(right.Encoding==TextEncoding.Utf8?0:right.ByteLength));
            return callback.Compare(left.Encoding==TextEncoding.Utf8?left.Bytes:left.Reencode(TextEncoding.Utf8).Bytes,
                right.Encoding==TextEncoding.Utf8?right.Bytes:right.Reencode(TextEncoding.Utf8).Bytes);
        }
        return SqlValue.Compare(left,right,index<_collations.Length?_collations[index]:BuiltinCollation.Binary,_encoding);
    }
}
