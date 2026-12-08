using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterTclWindow(string database, JsonElement request)
    {
        string name = request.GetProperty("name").GetString()!;
        string step = request.GetProperty("step").GetString()!;
        string final = request.GetProperty("final").GetString()!;
        string value = request.GetProperty("value").GetString()!;
        string inverse = request.GetProperty("inverse").GetString()!;
        var key = (database, name, -1);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = _databases[database].RegisterWindow(name, -1,
            () => new TclWindowFixture(this, step, final, value, inverse));
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterTestSumInt(string database, bool window)
    {
        string name = window ? "sumint" : "sum";
        int arity = window ? 1 : -1;
        var key = (database, name, arity);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = window
            ? _databases[database].RegisterWindow(name, arity, () => new TestSumInt())
            : _databases[database].RegisterAggregate(name, arity, () => new TestSumInt());
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });
    }

    // test_window.c deliberately passes text arguments and returns TEXT even
    // when the Tcl result object is numeric. State belongs to each partition.
    private sealed class TclWindowFixture(TclWorker worker, string step, string final, string value, string inverse) : WindowFunction
    {
        private string _state = "";

        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
            => Call(context, step, arguments, update: true);
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
            => Call(context, inverse, arguments, update: true);
        public override void Value(FunctionContext context) => Call(context, value, [], update: false);
        public override void Finish(FunctionContext context)
        {
            try { Call(context, final, [], update: false); }
            finally { _state = ""; }
        }

        private void Call(FunctionContext context, string callback, ReadOnlySpan<SqlValue> arguments, bool update)
        {
            var values = new Cell[arguments.Length + 1];
            values[0] = Cell.From(_state);
            for (int i = 0; i < arguments.Length; i++)
                values[i + 1] = Cell.From(Text(arguments[i]));
            var answer = worker.Callback(new { kind = "function", callback, args = values });
            if (answer.TryGetProperty("error", out var error))
            {
                context.SetError(ResultCode.Error, error.GetString()!);
                return;
            }
            var result = JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), worker._json)!;
            string text = Text(TclValue(result));
            if (update) _state = text;
            else context.SetText(text);
        }

        private static string Text(SqlValue value)
        {
            if (value.Type == StorageClass.Null) return "";
            string text = value.GetText();
            int nul = text.IndexOf('\0');
            return nul < 0 ? text : text[..nul];
        }
    }

    private sealed class TestSumInt : WindowFunction
    {
        private long _sum;
        public override void Step(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
        {
            if (arguments.Length != 1 || arguments[0].Type != StorageClass.Integer)
                context.SetError(ResultCode.Error, "invalid argument");
            else _sum = unchecked(_sum + arguments[0].Integer);
        }
        public override void Inverse(FunctionContext context, ReadOnlySpan<SqlValue> arguments)
            => _sum = unchecked(_sum - arguments[0].ToInteger());
        public override void Value(FunctionContext context) => context.SetResult(_sum);
        public override void Finish(FunctionContext context) => context.SetResult(_sum);
    }
}
