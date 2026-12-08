using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.Storage;

// wherecode.c uses RowSetTest for rowid OR unions. A rowid does not need an
// owned SQL record or SQL affinity/collation hashing. On budget exhaustion use
// the existing spillable index, preserving the same disk and cleanup policy.
internal sealed class EphemeralRowidSet(long memoryBytes,IVfs? vfs,Action<long>? reportSpill):IDisposable
{
    private HashSet<long>? _values=[];
    private EphemeralKeySet? _spill;
    internal bool Add(long rowid)
    {
        WorkDiagnostics.Count(WorkCounter.HashAdmissions);
        if(_values is null)return _spill!.Add([SqlValue.FromInteger(rowid)]);
        if(!_values.Add(rowid))return false;
        // Includes the hash table's spare capacity and bucket arrays.
        if(256+64L*_values.Count>Math.Max(1024,memoryBytes))
        {
            _spill=new([BuiltinCollation.Binary],memoryBytes,vfs,reportSpill);
            foreach(long value in _values)_spill.Add([SqlValue.FromInteger(value)]);
            _values=null;
        }
        return true;
    }
    public void Dispose(){_values?.Clear();_spill?.Dispose();}
}
