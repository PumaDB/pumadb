using PumaDB.Core;

namespace PumaDB.Storage;

public sealed partial class BtreeDatabase
{
    internal TableSetCursor CreateTableSetCursor(uint root,ReadOnlySpan<long> keys)=>new(this,root,keys);
    internal sealed class TableSetCursor
    {
        private readonly TableReadCursor _cursor;
        private readonly long[] _keys;
        private int _at;
        internal TableSetCursor(BtreeDatabase tree,uint root,ReadOnlySpan<long> keys)
        {
            if(keys.Length>64)throw new ArgumentOutOfRangeException(nameof(keys));
            for(int i=1;i<keys.Length;i++)if(keys[i]<=keys[i-1])throw new ArgumentException("Rowids must be strictly increasing.",nameof(keys));
            _cursor=tree.CreateReadCursor(root);_keys=keys.ToArray();
        }
        internal bool Next(Action? check=null)
        {
            while(_at<_keys.Length)
            {
                check?.Invoke();long key=_keys[_at++];
                if(_cursor.SeekForward(key) && _cursor.CurrentRowid()==key)return true;
            }
            return false;
        }
        internal ReadOnlySpan<byte> CurrentRecord(out long rowid)=>_cursor.CurrentRecord(out rowid);
    }
}
