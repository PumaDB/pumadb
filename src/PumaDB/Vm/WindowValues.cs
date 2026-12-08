using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

// Most window rows carry one result. SQLite stores that result in a register;
// avoid a dictionary, bucket array and entry array for every such managed row.
// Multiple window expressions retain reference identity and independent values.
internal sealed class WindowValues
{
    private CallExpression? _call;
    private SqlValue _value;
    private Dictionary<CallExpression,SqlValue>? _many;
    internal SqlValue this[CallExpression call]
    {
        set
        {
            if(_many is not null){_many[call]=value;return;}
            if(_call is null || ReferenceEquals(_call,call)){_call=call;_value=value;return;}
            _many=new(ReferenceEqualityComparer.Instance){{_call,_value},{call,value}};
            _call=null;_value=default;
        }
    }
    internal bool TryGetValue(CallExpression call,out SqlValue value)
    {
        if(_many is not null)return _many.TryGetValue(call,out value);
        if(ReferenceEquals(_call,call)){value=_value;return true;}
        value=default;return false;
    }
    internal SqlValue GetValueOrDefault(CallExpression call)=>TryGetValue(call,out var value)?value:default;
    public Enumerator GetEnumerator()=>new(this);
    internal struct Enumerator
    {
        private readonly WindowValues _owner;
        private Dictionary<CallExpression,SqlValue>.Enumerator _many;
        private bool _moved;
        internal Enumerator(WindowValues owner){_owner=owner;_many=owner._many?.GetEnumerator()??default;_moved=false;}
        public bool MoveNext()
        {
            if(_owner._many is not null)return _many.MoveNext();
            if(_moved || _owner._call is null)return false;
            _moved=true;return true;
        }
        public KeyValuePair<CallExpression,SqlValue> Current=>_owner._many is not null?_many.Current:new(_owner._call!,_owner._value);
        public void Dispose()=>_many.Dispose();
    }
}
