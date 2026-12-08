using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Api;

[Flags]
public enum FunctionFlags { None = 0, Deterministic = 0x800, DirectOnly = 0x80000, Subtype = 0x100000, Innocuous = 0x200000, ResultSubtype = 0x1000000 }
public delegate void ScalarFunction(FunctionContext context, ReadOnlySpan<SqlValue> arguments);

/// <summary>One state per aggregate group or window partition. Finish runs once, including on abort.</summary>
public abstract class AggregateFunction : IDisposable
{
    public abstract void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments);
    public abstract void Finish(FunctionContext context);
    public virtual void Dispose() { }
}
public abstract class WindowFunction : AggregateFunction
{
    public abstract void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments);
    public abstract void Value(FunctionContext context);
}

/// <summary>An owned registration. Disposing an old, replaced handle cannot remove its replacement.</summary>
public sealed class CallbackRegistration : IDisposable
{
    private Action? _release;
    internal CallbackRegistration(Action release) => _release = release;
    public void Dispose() { var action = _release; if (action is null) return; action(); _release = null; }
}

internal sealed class FunctionDefinition(string name, int arity, ScalarFunction? scalar,
    Func<AggregateFunction>? aggregate, bool window, FunctionFlags flags, object? userData, Action<object?>? destroy)
{
    internal readonly string Name = name;
    internal readonly int Arity = arity;
    internal readonly ScalarFunction? Scalar = scalar;
    internal readonly Func<AggregateFunction>? Aggregate = aggregate;
    internal readonly bool Window = window;
    internal readonly FunctionFlags Flags = flags;
    internal readonly object? UserData = userData;
    private Action<object?>? _destroy = destroy;
    internal bool Deterministic => (Flags & FunctionFlags.Deterministic) != 0;
    internal void Destroy(Database db) { var action = _destroy; _destroy = null; if (action is not null) db.ReleaseCallback(() => action(UserData)); }
}

/// <summary>Valid only inside its callback. Argument cells are borrowed; use OwnedCopy to retain bytes.</summary>
public sealed class FunctionContext
{
    private readonly Database _database;
    private readonly FunctionDefinition _definition;
    private readonly CallExpression? _call;
    private Dictionary<int, (object Value, Action<object>? Destroy)>? _aux;
    private List<int>? _transientAux;
    private bool _active;
    private SqlValue _result;
    private EngineException? _error;
    internal FunctionContext(Database database, FunctionDefinition definition, CallExpression? call = null)
    { _database = database; _definition = definition; _call = call; }
    public Database Database { get { Check(); return _database; } }
    public object? UserData { get { Check(); return _definition.UserData; } }
    private void Check() { if (!_active) throw new InvalidOperationException("Function context is outside its callback lifetime."); }
    public void SetResult(SqlValue value) { Check(); _result = value.OwnedCopy(); }
    public void SetNull() => SetResult(SqlValue.Null);
    public void SetResult(long value) => SetResult(SqlValue.FromInteger(value));
    public void SetResult(double value) => SetResult(SqlValue.FromReal(value));
    public void SetText(string value) => SetResult(SqlValue.FromText(value));
    public void SetText(ReadOnlySpan<byte> value, TextEncoding encoding = TextEncoding.Utf8) => SetResult(SqlValue.FromText(value, encoding));
    public void SetBlob(ReadOnlySpan<byte> value) => SetResult(SqlValue.FromBlob(value));
    public void SetZeroBlob(long length)
    {
        Check(); if (length < 0 || length > _database.Limits.ValueLength) { SetError(ResultCode.TooBig, "string or blob too big"); return; }
        SetResult(SqlValue.FromOwnedBytes(StorageClass.Blob, new byte[(int)length]));
    }
    public void SetSubtype(byte subtype) { Check(); _result = _result.WithMetadata(subtype); }
    public void SetObject<T>(T value) where T : class => SetResult(SqlValue.FromObject(value));
    public void SetString(SqlTextBuilder builder, StringResultMode mode = StringResultMode.Finish)
    { Check();try{SetResult(builder.Take(mode));}catch(EngineException e){SetError(e.Code,e.Message);} }
    public void SetError(ResultCode code, string message) { Check(); _error = new(code, message); }
    public T? GetAuxData<T>(int argument) where T : class
    { Check(); return _aux?.GetValueOrDefault(argument).Value as T; }
    public void SetAuxData<T>(int argument, T? value, Action<T>? destroy = null) where T : class
    {
        Check(); if (argument < 0 || _call is null || argument >= _call.Arguments.Count) throw new ArgumentOutOfRangeException(nameof(argument));
        RemoveAux(argument);
        if (value is not null)
        {
            (_aux ??= [])[argument] = (value, destroy is null ? null : item => destroy((T)item));
            if (_call.Arguments[argument] is not (LiteralExpression or ParameterExpression))
            { _transientAux ??= []; if (!_transientAux.Contains(argument)) _transientAux.Add(argument); }
        }
    }
    private void RemoveAux(int argument)
    { if (_aux?.Remove(argument, out var old) == true && old.Destroy is not null) _database.ReleaseCallback(() => old.Destroy(old.Value)); }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Begin()
    {
        if (_active) throw new EngineException(ResultCode.Locked, "recursive use of a function context");
        // OP_Function discards auxdata only for changing argument registers.
        // Constant/parameter auxdata needs no per-row dictionary snapshot.
        if (_transientAux is {Count:>0}) ClearTransientAux();
        _active = true; _result = default; _error = null;
    }
    private void ClearTransientAux()
    {foreach(int index in _transientAux!)RemoveAux(index);_transientAux.Clear();}
    internal SqlValue End()
    {
        _active = false;
        if (_error is not null) throw _error;
        if (_result.ByteLength > _database.Limits.ValueLength) throw new EngineException(ResultCode.TooBig, "string or blob too big");
        // OP_Function converts text results to the connection encoding.
        SqlValue result=_result;_result=default;
        return result.Type==StorageClass.Text?result.Reencode(_database.ConnectionEncoding):result;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void EndStep()
    {
        _active=false;
        if(_error is not null)throw _error;
        if(_result.ByteLength>_database.Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
        // AggStep/AggInverse consume errors, not a SQL result register.
        // Preserve result-size validation and ownership release without
        // returning/copying a SqlValue or transcoding a discarded result.
        _result=default;
    }
    internal void Deactivate() => _active = false;
    internal void Clear() { _result=default;_error=null;_transientAux?.Clear();if (_aux is not null) foreach (int index in _aux.Keys.ToArray()) RemoveAux(index); }
}
