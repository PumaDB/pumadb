using PumaDB.Core;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Api;

internal sealed class ManagedAggregate : IDisposable
{
    private readonly Database _database;
    private readonly AggregateFunction _state;
    private readonly FunctionContext _context;
    private readonly ScalarFunction _step, _finish;
    private readonly ScalarFunction? _inverse, _value;
    private bool _finished;
    internal ManagedAggregate(Database database, CallExpression call)
    {
        _database = database;
        database.ValidateFunction(call.Function!);
        try { database.CallbackDepth++;_state = call.Function!.Aggregate!() ?? throw new InvalidOperationException("Aggregate factory returned null."); }
        catch (Exception e) when (!Database.IsEngineFailure(e)) { throw new EngineException(ResultCode.Error, "Aggregate factory failed: " + e.Message, e); }
        finally {database.CallbackDepth--;}
        _context = new(database, call.Function!, call);
        // OP_AggValue can visit an empty window without creating an
        // accumulator. Such a window has no xFinal call. Ordinary aggregates
        // still finalize once even when no input row reaches xStep.
        _finished=call.IsWindow;
        _step = _state.Step; _finish = (ctx, _) => _state.Finish(ctx);
        if (_state is WindowFunction window) { _inverse = window.Inverse; _value = (ctx, _) => window.Value(ctx); }
    }
    internal void Step(ReadOnlySpan<SqlValue> arguments)
    {if(_finished)_finished=false;WorkDiagnostics.Count(WorkCounter.AggregateSteps);_database.InvokeAggregateStep(_context,_step,arguments);}
    internal void Inverse(ReadOnlySpan<SqlValue> arguments)
    {WorkDiagnostics.Count(WorkCounter.AggregateInverses);_database.InvokeAggregateStep(_context,_inverse!,arguments);}
    internal SqlValue Value() => _database.InvokeFunction(_context, _value!, []);
    internal SqlValue Finish()
    {
        if (_finished) throw new InvalidOperationException("Aggregate is already finalized.");
        _finished = true; return _database.InvokeFunction(_context, _finish, []);
    }
    public void Dispose()
    {
        try { if (!_finished) { _finished = true; _database.ReleaseCallback(() => _database.InvokeFunction(_context, _finish, [])); } }
        finally { _context.Clear(); _database.ReleaseCallback(_state.Dispose); }
    }
}
