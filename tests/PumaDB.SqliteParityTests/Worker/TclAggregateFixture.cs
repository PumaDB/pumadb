using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterTestCountAggregate(string database)
    {
        ResultCode code = ResultCode.Ok;
        try
        {
            // test1.c/test_create_aggregate registers the overloads in this
            // order, stopping at the first failed registration.
            Add("x_count", 0, false);
            Add("x_count", 1, false);
            Add("legacy_count", 0, true);
        }
        catch (EngineException error) { code = error.Code; }
        Send(new { kind = "result", code = 0, value = (int)code });

        void Add(string name, int arity, bool legacy)
        {
            var key = (database, name, arity);
            _callbacks.TryGetValue(key, out var previous);
            _callbacks[key] = _databases[database].RegisterAggregate(name, arity, () => new TestCountAggregate(legacy));
            previous?.Dispose();
        }
    }

    private sealed class TestCountAggregate(bool legacy) : AggregateFunction
    {
        private int _count;

        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {
            if (arguments.Length == 0 || arguments[0].Type != StorageClass.Null) _count++;
            if (legacy || arguments.Length == 0) return;
            int value = unchecked((int)arguments[0].ToInteger());
            if (value == 40) context.SetError(ResultCode.Error, "value of 40 handed to x_count");
            else if (value == 41) context.SetError(ResultCode.Error, "abc");
        }

        public override void Finish(FunctionContext context)
        {
            if (!legacy && _count == 42) context.SetError(ResultCode.Error, "x_count totals to 42");
            else context.SetResult(SqlValue.FromInteger(_count));
        }
    }
}
