using System.Text;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private Dictionary<string, Dictionary<int, FunctionDefinition>>? _functions;
    internal bool HasCustomFunctions => _functions is not null;
    internal int CallbackDepth;
    public CallbackRegistration RegisterScalar(string name, int argumentCount, ScalarFunction callback,
        FunctionFlags flags = FunctionFlags.None, object? userData = null, Action<object?>? destroy = null)
    { ArgumentNullException.ThrowIfNull(callback); return RegisterFunction(new(name, argumentCount, callback, null, false, flags, userData, destroy)); }
    public CallbackRegistration RegisterAggregate(string name, int argumentCount, Func<AggregateFunction> factory,
        FunctionFlags flags = FunctionFlags.None, object? userData = null, Action<object?>? destroy = null)
    { ArgumentNullException.ThrowIfNull(factory); return RegisterFunction(new(name, argumentCount, null, factory, false, flags, userData, destroy)); }
    public CallbackRegistration RegisterWindow(string name, int argumentCount, Func<WindowFunction> factory,
        FunctionFlags flags = FunctionFlags.None, object? userData = null, Action<object?>? destroy = null)
    { ArgumentNullException.ThrowIfNull(factory); return RegisterFunction(new(name, argumentCount, null, factory, true, flags, userData, destroy)); }
    private CallbackRegistration RegisterFunction(FunctionDefinition function)
    {
        lock (Gate)
        {
            try
            {
                CheckOpen();
                ArgumentException.ThrowIfNullOrEmpty(function.Name);
                if (function.Name.Contains('\0') || Encoding.UTF8.GetByteCount(function.Name) > 255 || function.Arity < -1 || function.Arity > 1000)
                    throw new EngineException(ResultCode.Misuse, "invalid function name or argument count");
                // main.c/sqlite3CreateFunc permits a new function during a
                // row callback. Replacing an overload (or a built-in name)
                // can change an active program, so keep its ownership guard.
                bool existingOverload = _functions?.TryGetValue(function.Name, out var registered) == true && registered.ContainsKey(function.Arity)
                    || SqlFunctionCatalog.Contains(function.Name);
                if (CallbackDepth != 0 || _virtualCallbackDepth != 0 || existingOverload)
                    CheckRegistrationChange("unable to delete/modify user-function due to active statements");
                _functions ??= new(SchemaNames.Comparer);
                if (!_functions.TryGetValue(function.Name, out var overloads)) _functions.Add(function.Name, overloads = []);
                if (overloads.Remove(function.Arity, out var old)) old.Destroy(this);
                overloads.Add(function.Arity, function);
                // Existing managed calls retain their resolved overload.
                // Only overrides expire programs, as in sqlite3CreateFunc.
                if (existingOverload) InvalidateRegistrations();
                return new(() => { lock (Gate) {
                    if (_functions is null || !_functions.TryGetValue(function.Name, out var current) || current.GetValueOrDefault(function.Arity) != function) return;
                    CheckRegistrationChange("unable to delete/modify user-function due to active statements"); current.Remove(function.Arity);
                    if(current.Count==0)_functions.Remove(function.Name);
                    function.Destroy(this); InvalidateRegistrations();
                }});
            }
            catch { function.Destroy(this); throw; }
        }
    }
    private void CheckRegistrationChange(string message="unable to modify a registration while statements are active")
    {
        if (CallbackDepth != 0 || _virtualCallbackDepth!=0 || ActiveReaders != 0 || WriteScopes.Count != 0 || StatementsBusy())
            throw new EngineException(ResultCode.Busy, message);
    }
    private bool StatementsBusy() { for (var s = _statementHead; s is not null; s = s.Next) if (s.Busy) return true; return false; }
    private void InvalidateRegistrations()
    {
        SchemaVersion++; _expressions.Clear();
        foreach (var schema in Schemas.Values) schema.ResolvedTables.Clear();
    }
    internal FunctionDefinition? FindFunction(string name, int arity)
        => _functions?.TryGetValue(name, out var overloads) == true ? overloads.GetValueOrDefault(arity) ?? overloads.GetValueOrDefault(-1) : null;
    internal SqlFunctionCatalog.Function? FunctionInfo(string name, int arity)
        => FindFunction(name, arity) is { } f ? new(f.Arity, f.Scalar is not null, f.Deterministic) : SqlFunctionCatalog.Resolve(name, arity);
    internal bool HasFunction(string name) => _functions?.ContainsKey(name) == true || SqlFunctionCatalog.Contains(name);
    internal void ValidateFunction(FunctionDefinition function)
    {
        // resolve.c sets NC_FromDDL only for persistent schema expressions.
        // TEMP objects are supplied by this connection and remain trusted.
        if ((TriggerDepth != 0 && TriggerSchema != "temp" || _viewSchema is not null and not "temp" ||
             PureFunctions && !PureTemporarySchema || PreparationOptions.FromDdl) &&
            ((function.Flags & FunctionFlags.DirectOnly) != 0 || !TrustedSchema && (function.Flags & FunctionFlags.Innocuous) == 0))
            throw new EngineException(ResultCode.Error, "unsafe use of " + function.Name + "()");
    }
    internal void ReleaseCallback(Action action)
    {
        // Destructors cannot prevent ownership release or replace a primary SQL error.
        try { CallbackDepth++; action(); }
        catch (Exception e) { try { Options.Log?.Invoke((int)ResultCode.Error, "Callback cleanup failed: " + e.Message); } catch { } }
        finally { CallbackDepth--; }
    }
    private void ReportLog(ResultCode code,string message)
    {try{Options.Log?.Invoke((int)code,message);}catch{}EngineInfo.Log(code,message);}
    internal SqlValue InvokeFunction(FunctionContext context, ScalarFunction callback, ReadOnlySpan<SqlValue> args)
    {
        if (++CallbackDepth > Math.Max(1, Limits.ParserDepth)) { CallbackDepth--; throw new EngineException(ResultCode.Error, "function recursion limit"); }
        try
        {
            long schemaRollback = SchemaRollbackVersion;
            context.Begin(); callback(context, args);
            // sqlite3RollbackAll trips read cursors when DDL is rolled back.
            // Stop before the next expression can open a discarded TEMP root.
            // This check is confined to user callbacks, not ordinary SQL rows.
            if (schemaRollback != SchemaRollbackVersion)
                throw new EngineException(ResultCode.AbortRollback, "abort due to ROLLBACK");
            return context.End();
        }
        catch (Exception e) when (!IsEngineFailure(e)) { throw new EngineException(e is OperationCanceledException?ResultCode.Interrupt:ResultCode.Error, "Function callback failed: " + e.Message, e); }
        finally { context.Deactivate(); CallbackDepth--; }
    }
    internal void InvokeAggregateStep(FunctionContext context,ScalarFunction callback,ReadOnlySpan<SqlValue> args)
    {
        if(++CallbackDepth>Math.Max(1,Limits.ParserDepth)){CallbackDepth--;throw new EngineException(ResultCode.Error,"function recursion limit");}
        try{context.Begin();callback(context,args);context.EndStep();}
        catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(e is OperationCanceledException?ResultCode.Interrupt:ResultCode.Error,"Function callback failed: "+e.Message,e);}
        finally{context.Deactivate();CallbackDepth--;}
    }
    internal SqlValue InvokeScalar(CallExpression call, SqlRow? row, SqlValue[] bindings, IReadOnlyList<SqlRow>? group)
    {
        var function = call.Function!; ValidateFunction(function);
        var contexts = ExecutingScope is { } scope ? scope.FunctionContexts ??= new(ReferenceEqualityComparer.Instance) : null;
        FunctionInvocation invocation;
        if (contexts is null || !contexts.TryGetValue(call, out invocation!))
        {
            invocation = new(new(this, function, call), new SqlValue[call.Arguments.Count]); contexts?.Add(call, invocation);
        }
        try
        {
            for (int i = 0; i < invocation.Arguments.Length; i++) invocation.Arguments[i] = ExpressionRuntime.Evaluate(this, call.Arguments[i], row, bindings, group);
            long version=MaintenanceMutationVersion;
            var result=InvokeFunction(invocation.Context, function.Scalar!, invocation.Arguments);
            if(version!=MaintenanceMutationVersion)RefreshLiveReads(row);
            return result;
        }
        finally { Array.Clear(invocation.Arguments); if (contexts is null) invocation.Context.Clear(); }
    }
    internal sealed record FunctionInvocation(FunctionContext Context, SqlValue[] Arguments);
    internal sealed class ScalarInvocationCache
    {
        internal StatementScope? Scope;
        internal FunctionContext? Context;
    }
    internal SqlValue InvokeScalarValues(CallExpression call, ReadOnlySpan<SqlValue> arguments,ScalarInvocationCache frame)
    {
        var function=call.Function!;ValidateFunction(function);
        Dictionary<CallExpression,SqlValue>? cache=null;
        if(call.ConstantFunction && !PureFunctions && ExecutingScope is { } active)
        {cache=active.ConstantFunctions??=new(ReferenceEqualityComparer.Instance);if(cache.TryGetValue(call,out var cached))return cached;}
        var scope=ExecutingScope;FunctionContext context;
        // OP_Function retains its context alongside the prepared instruction.
        // The scope still owns cleanup; a nested/different scope must resolve
        // its own context before this frame can reuse it.
        if(scope is null)context=new(this,function,call);
        else if(ReferenceEquals(frame.Scope,scope) && frame.Context is { } existing)context=existing;
        else
        {
            var contexts=scope.FunctionContexts??=new(ReferenceEqualityComparer.Instance);
            if(!contexts.TryGetValue(call,out var invocation))
            {invocation=new(new(this,function,call),[]);contexts.Add(call,invocation);}
            frame.Scope=scope;context=frame.Context=invocation.Context;
        }
        try{var result=InvokeFunction(context,function.Scalar!,arguments);cache?.Add(call,result.OwnedCopy());return result;}
        finally{if(scope is null)context.Clear();}
    }
    private void CheckOpen() { CheckCallbackAccess();if (_closed || _closing) throw new EngineException(ResultCode.Misuse, "database is closing or closed"); }
}
