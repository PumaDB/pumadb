using System.Collections;
using System.Runtime.CompilerServices;

namespace PumaDB.Core;

// Query preparation commonly records one visited SELECT or one/two omitted
// virtual predicates. Reference equality needs no runtime identity hash for
// these small sets; large query trees retain HashSet's bounded lookup cost.
internal sealed class SmallReferenceSet<T> : IEnumerable<T> where T : class
{
    [InlineArray(4)] private struct Items { private T? _first; }
    private Items _items;
    private int _count;
    private HashSet<T>? _overflow;
    internal int Count=>_overflow?.Count??_count;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Contains(T item)
    {
        if(_overflow is not null)return _overflow.Contains(item);
        for(int i=0;i<_count;i++)if(ReferenceEquals(_items[i],item))return true;
        return false;
    }
    internal bool Add(T item)
    {
        if(_overflow is not null)return _overflow.Add(item);
        if(Contains(item))return false;
        if(_count<4){_items[_count++]=item;return true;}
        _overflow=new(ReferenceEqualityComparer.Instance);
        for(int i=0;i<_count;i++){_overflow.Add(_items[i]!);_items[i]=null;}
        return _overflow.Add(item);
    }
    internal void UnionWith(SmallReferenceSet<T> other)
    {foreach(var item in other)Add(item);}
    public Enumerator GetEnumerator()=>new(this);
    IEnumerator<T> IEnumerable<T>.GetEnumerator()=>GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
    public struct Enumerator : IEnumerator<T>
    {
        private readonly SmallReferenceSet<T> _set;
        private HashSet<T>.Enumerator _overflow;
        private int _index;
        internal Enumerator(SmallReferenceSet<T> set){_set=set;_overflow=set._overflow?.GetEnumerator()??default;_index=-1;}
        public T Current=>_set._overflow is not null?_overflow.Current:_set._items[_index]!;
        object IEnumerator.Current=>Current;
        public bool MoveNext()=>_set._overflow is not null?_overflow.MoveNext():++_index<_set._count;
        public void Dispose()=>_overflow.Dispose();
        public void Reset()=>throw new NotSupportedException();
    }
}

internal sealed class SmallReferenceMap<TKey,TValue> where TKey : class
{
    private struct Entry {internal TKey? Key;internal TValue Value;}
    [InlineArray(4)] private struct Items {private Entry _first;}
    private Items _items;
    private int _count;
    private Dictionary<TKey,TValue>? _overflow;
    internal bool TryGetValue(TKey key,out TValue value)
    {
        if(_overflow is not null)return _overflow.TryGetValue(key,out value!);
        for(int i=0;i<_count;i++)if(ReferenceEquals(_items[i].Key,key)){value=_items[i].Value;return true;}
        value=default!;return false;
    }
    internal TValue? GetValueOrDefault(TKey key)=>TryGetValue(key,out var value)?value:default;
    internal void Add(TKey key,TValue value)
    {
        if(_overflow is not null){_overflow.Add(key,value);return;}
        if(TryGetValue(key,out _))throw new ArgumentException("Duplicate reference key",nameof(key));
        if(_count<4){_items[_count++]=new(){Key=key,Value=value};return;}
        _overflow=new(ReferenceEqualityComparer.Instance);
        for(int i=0;i<_count;i++){_overflow.Add(_items[i].Key!,_items[i].Value);_items[i]=default;}
        _overflow.Add(key,value);
    }
}
