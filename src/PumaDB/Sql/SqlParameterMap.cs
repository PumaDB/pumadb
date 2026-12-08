using System.Collections;
using System.Runtime.CompilerServices;

namespace PumaDB.Sql;

// util.c's VList is compact for the usual small set of names. Keep the first
// two bindings in the map itself. Fresh numeric slots append without hashing;
// wide named lookups build a dictionary only when it is actually needed.
// The parser is the only writer and publishes this through IReadOnlyDictionary.
internal sealed class SqlParameterMap : IReadOnlyDictionary<string, int>
{
    private string? _first, _second;
    private int _firstIndex, _secondIndex;
    private KeyValuePair<string, int>[]? _more;
    private int _moreCount;
    private Dictionary<string, int>? _lookup;
    public int Count => _moreCount + (_second is not null ? 2 : _first is not null ? 1 : 0);
    public int this[string key] => TryGetValue(key, out int value) ? value : throw new KeyNotFoundException();
    public bool ContainsKey(string key) => TryGetValue(key, out _);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue(string key, out int value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (_lookup is not null) return _lookup.TryGetValue(key, out value);
        if (key == _first) { value = _firstIndex; return true; }
        if (key == _second) { value = _secondIndex; return true; }
        if (_moreCount > 30) return BuildLookup().TryGetValue(key, out value);
        for (int i = 0; i < _moreCount; i++)
            if (key == _more![i].Key) { value = _more[i].Value; return true; }
        value = 0; return false;
    }
    internal bool ContainsValue(int index)
    {
        if (_first is not null && _firstIndex == index || _second is not null && _secondIndex == index) return true;
        for (int i = 0; i < _moreCount; i++) if (_more![i].Value == index) return true;
        return false;
    }
    // ParseCore has proved the name fresh through its high-water/bitmap test
    // or a preceding named lookup, as sqlite3ExprAssignVarNumber does for VList.
    internal void AddKnownNew(string name, int index)
    {
        if (_first is null) { _first = name; _firstIndex = index; return; }
        if (_second is null) { _second = name; _secondIndex = index; return; }
        if (_more is null) _more = new KeyValuePair<string, int>[8];
        else if (_moreCount == _more.Length) Array.Resize(ref _more, _moreCount * 2);
        _more[_moreCount++] = new(name, index); _lookup?.Add(name, index);
    }
    private Dictionary<string, int> BuildLookup()
    {
        var lookup = new Dictionary<string, int>(Count, StringComparer.Ordinal) { [_first!] = _firstIndex, [_second!] = _secondIndex };
        for (int i = 0; i < _moreCount; i++) lookup.Add(_more![i].Key, _more[i].Value);
        // Published maps are immutable; concurrent public readers can safely
        // race to initialize this optional lookup without seeing partial data.
        return Interlocked.CompareExchange(ref _lookup, lookup, null) ?? lookup;
    }
    public IEnumerable<string> Keys
    {
        get { if (_first is not null) yield return _first; if (_second is not null) yield return _second;
            for (int i = 0; i < _moreCount; i++) yield return _more![i].Key; }
    }
    public IEnumerable<int> Values
    {
        get { if (_first is not null) yield return _firstIndex; if (_second is not null) yield return _secondIndex;
            for (int i = 0; i < _moreCount; i++) yield return _more![i].Value; }
    }
    public IEnumerator<KeyValuePair<string, int>> GetEnumerator()
    {
        if (_first is not null) yield return new(_first, _firstIndex);
        if (_second is not null) yield return new(_second, _secondIndex);
        for (int i = 0; i < _moreCount; i++) yield return _more![i];
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
