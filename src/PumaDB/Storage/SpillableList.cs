using PumaDB.Platform;
using PumaDB.Values;

namespace PumaDB.Storage;

// Keep ordinary owned objects while they fit. The codec is used only when a
// partition exceeds its budget, so bounded storage adds no record copies to
// the common in-memory path.
internal sealed class SpillableList<T>(long budget,IVfs? vfs,Func<T,SqlValue[]> encode,Func<SqlValue[],T> decode,Func<T,long> size):IReadOnlyList<T>,IDisposable
{
    private List<T>? _memory=[];
    private List<long>? _sizes=[];
    private EphemeralRowStore? _disk;
    internal List<T>? Memory=>_memory;
    internal long MemoryBytes {get;private set;}
    internal long SpillBytes=>_disk?.SpillBytes??0;
    public int Count=>_memory?.Count??_disk!.Count;
    internal void Add(T item)
    {
        if(_memory is null){_disk!.Add(encode(item));return;}
        _memory.Add(item);long bytes=size(item);_sizes!.Add(bytes);MemoryBytes+=bytes;CheckBudget();
    }
    private void CheckBudget()
    {
        if(MemoryBytes<=Math.Max(1024,budget))return;
        _disk=new(0,vfs);foreach(var value in _memory!)_disk.Add(encode(value));_memory=null;_sizes=null;MemoryBytes=0;
    }
    public T this[int index]=>_memory is null?decode(_disk![index]):_memory[index];
    internal void Set(int index,T value)
    {
        if(_memory is null){_disk!.Set(index,encode(value));return;}
        long bytes=size(value);MemoryBytes+=bytes-_sizes![index];_sizes[index]=bytes;_memory[index]=value;CheckBudget();
    }
    public IEnumerator<T> GetEnumerator()
    {
        if(_memory is not null){foreach(var value in _memory)yield return value;}
        else foreach(var record in _disk!)yield return decode(record);
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    public void Dispose(){_memory?.Clear();_disk?.Dispose();}
}
