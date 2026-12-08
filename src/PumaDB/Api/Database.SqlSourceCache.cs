using PumaDB.Core;
using PumaDB.Sql;
using System.Text;
using System.Runtime.CompilerServices;

namespace PumaDB.Api;

public sealed partial class Database
{
    private SqlSourceCache? _sqlSourceCache;
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string DecodeSqlSource(ReadOnlySpan<byte> bytes, out bool invalid)
    {
        invalid=false;
        bool cacheable=bytes.Length is >=4096 and <=SqlSourceCache.MaximumInputBytes;
        string? text=cacheable?_sqlSourceCache?.Find(bytes,out invalid):null;
        if(text is not null)return text;
        text=SqlUtf8.GetString(bytes,out invalid);WorkDiagnostics.Count(WorkCounter.SqlDecodedBytes,bytes.Length);
        if(cacheable)(_sqlSourceCache??=new()).Remember(bytes,text,invalid);
        return text;
    }
    // One immutable text owner, at most 64 KiB including its exact byte key.
    // First-use/changing inputs do not pay for a second owned byte copy. A
    // repeated decoded string promotes the entry; every later hit compares all
    // input bytes, so mutating a caller's buffer cannot reuse stale SQL.
    private sealed class SqlSourceCache
    {
        internal const int MaximumInputBytes=(65536-256)/3;
        private string? _text;
        private byte[]? _key;
        private int _backoff;
        private bool _observe=true;
        private bool _invalid;
        internal string? Find(ReadOnlySpan<byte> bytes,out bool invalid)
        {
            invalid=false;
            _observe=_backoff==0;
            if(!_observe){_backoff--;return null;}
            if(_key is not null && bytes.SequenceEqual(_key))
            {WorkDiagnostics.Count(WorkCounter.SqlSourceCacheHits);invalid=_invalid;return _text;}
            return null;
        }
        internal void Remember(ReadOnlySpan<byte> bytes,string text,bool invalid)
        {
            if(!_observe)return;
            if(_text is null){_text=text;_invalid=invalid;return;}
            if(string.Equals(_text,text,StringComparison.Ordinal))
            {_key=bytes.ToArray();WorkDiagnostics.Count(WorkCounter.SqlSourceCopiedBytes,bytes.Length);}
            // Churning inputs should pay ordinary decoding, not an extra
            // full-text comparison and a newly retained generation each time.
            // Retry after 32 prepares so a later stable input can still warm.
            else{_text=null;_key=null;_backoff=32;}
        }
    }
}
