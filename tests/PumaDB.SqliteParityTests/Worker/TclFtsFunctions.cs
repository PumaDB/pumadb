using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using System.Text.Json;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<int, FtsFunctionContext> _ftsContexts = [];
    private int _ftsContextSequence;

    private static Cell FtsCell(SqlValue value) => value.Type == StorageClass.Text
        // The Tcl callback wire format is UTF-8, independently of the database
        // encoding. Reencode preserves the original bytes for UTF-8 values.
        ? new("text-utf8", Convert.ToHexString(value.Reencode(TextEncoding.Utf8).Bytes))
        : Cell.From(ManagedConnection.Object(value));

    private void RegisterTclFtsFunction(string name, JsonElement request)
    {
        string function = request.GetProperty("name").GetString()!;
        string script = request.GetProperty("callback").GetString()!;
        var key = (name, "fts:" + function, -1);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = _databases[name].RegisterFtsFunction(function, (context, arguments) =>
        {
            Cell[] values = new Cell[arguments.Length];
            for (int i = 0; i < values.Length; i++) values[i] = FtsCell(arguments[i]);
            var answer = FtsCallback(context, script, values, "fts-function");
            if (answer.TryGetProperty("error", out var error)) throw new EngineException(ResultCode.Error, error.GetString()!);
            return TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!);
        });
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });
    }

    private JsonElement FtsCallback(FtsFunctionContext context, string script, Cell[] arguments, string kind)
    {
        int handle = ++_ftsContextSequence;
        _ftsContexts.Add(handle, context);
        try { return Callback(new { kind, handle, callback = script, args = arguments }); }
        finally { _ftsContexts.Remove(handle); }
    }

    private static ResultCode FtsCallbackCode(JsonElement answer)
    {
        if (answer.TryGetProperty("error", out _)) return ResultCode.Error;
        string result = TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"))!).GetText();
        return result.ToUpperInvariant() switch
        {
            "" or "SQLITE_OK" => ResultCode.Ok,
            "SQLITE_DONE" => ResultCode.Done,
            _ => ResultCode.Error
        };
    }

    private void TclFtsApi(JsonElement request)
    {
        try{TclFtsApiCore(request);}
        catch(EngineException error)when(error.Code==ResultCode.CorruptVtab)
        {
            // fts5_tcl.c reports sqlite3ErrName(rc), independently of the
            // connection's richer error text used for ordinary SQL columns.
            throw new EngineException(error.Code,"SQLITE_CORRUPT_VTAB");
        }
    }

    private void TclFtsApiCore(JsonElement request)
    {
        if (!_ftsContexts.TryGetValue(request.GetProperty("handle").GetInt32(), out var context))
            throw new EngineException(ResultCode.Misuse, "FTS callback context has expired.");
        string method = request.GetProperty("method").GetString()!;
        int index = request.TryGetProperty("index", out var i) ? i.GetInt32() : 0;
        int token = request.TryGetProperty("token", out var t) ? t.GetInt32() : 0;
        Cell value = Cell.From("");
        void Column(bool allowNegative = false)
        {
            if (index >= context.ColumnCount || !allowNegative && index < 0) throw Range();
        }
        void Phrase()
        {
            if ((uint)index >= (uint)context.PhraseCount) throw Range();
        }
        static EngineException Range() => new(ResultCode.Range, "SQLITE_RANGE");

        switch (method)
        {
            case "xColumnCount": value = Cell.From((long)context.ColumnCount); break;
            case "xRowCount": value = Cell.From(context.RowCount); break;
            case "xColumnTotalSize": Column(true); value = Cell.From(context.ColumnTotalSize(index)); break;
            case "xPhraseCount": value = Cell.From((long)context.PhraseCount); break;
            case "xPhraseSize": value = Cell.From((uint)index < (uint)context.PhraseCount ? (long)context.PhraseSize(index) : 0L); break;
            case "xInstCount": value = Cell.From((long)context.Instances.Count); break;
            case "xInst":
            {
                var instances = context.Instances;
                if ((uint)index >= (uint)instances.Count) throw Range();
                var instance = instances[index];
                Send(new { kind = "result", code = 0, list = new[] { instance.Phrase, instance.Column, instance.TokenOffset } });
                return;
            }
            case "xRowid": value = Cell.From(context.RowId); break;
            case "xColumnText":
                Column();
                var text = context.ColumnValue(index);
                value = new("text-utf8", Convert.ToHexString(text.Type == StorageClass.Null ? [] : text.Cast(Affinity.Text).Bytes));
                break;
            case "xColumnLocale": Column(); value = Cell.From(context.ColumnLocale(index) ?? ""); break;
            case "xColumnSize": Column(true); value = Cell.From(context.ColumnSize(index)); break;
            case "xQueryToken":
                Phrase();
                if ((uint)token >= (uint)context.PhraseSize(index)) throw Range();
                value = new("text-utf8", Convert.ToHexString(context.QueryToken(index, token)));
                break;
            case "xInstToken":
                var hits = context.Instances;
                if ((uint)index >= (uint)hits.Count || (uint)token >= (uint)context.PhraseSize(hits[index].Phrase)) throw Range();
                value = new("text-utf8", Convert.ToHexString(context.InstanceToken(index, token)));
                break;
            case "xSetAuxdata":
            case "xSetAuxdataInt":
                // Keep the original Tcl storage class and bytes. Each public
                // extension registration owns independent auxiliary state.
                var data = JsonSerializer.Deserialize<Cell>(request.GetProperty("value"), _json)!;
                context.SetAuxData(data);
                break;
            case "xGetAuxdata":
            case "xGetAuxdataInt":
                value = context.GetAuxData<Cell>(index != 0) ?? Cell.From(method == "xGetAuxdataInt" ? (object)0L : "");
                break;
            case "xPhraseForeach":
                Phrase();
                Send(new { kind = "result", code = 0, instances = context.Instances.Where(hit => hit.Phrase == index)
                    .Select(hit => new[] { hit.Column, hit.TokenOffset }).ToArray() });
                return;
            case "xPhraseColumnForeach":
                Phrase();
                Send(new { kind = "result", code = 0, instances = context.PhraseColumns(index).Select(column => new[] { column, 0 }).ToArray() });
                return;
            case "xQueryPhrase":
                Phrase();
                string script = request.GetProperty("callback").GetString()!;
                context.QueryPhrase(index, nested =>
                {
                    ResultCode rc = FtsCallbackCode(FtsCallback(nested, script, [], "fts-query"));
                    if (rc is not (ResultCode.Ok or ResultCode.Done)) throw new EngineException(rc, "SQLITE_ERROR");
                    return rc != ResultCode.Done;
                });
                break;
            case "xTokenize":
                string callback = request.GetProperty("callback").GetString()!;
                try { context.Tokenize(Convert.FromHexString(request.GetProperty("hex").GetString()!), (bytes, start, end, flags) =>
                {
                    var answer = Callback(new { kind = "fts-token", callback,
                        args = new[] { new Cell("text-utf8", Convert.ToHexString(bytes)), Cell.From((long)start), Cell.From((long)end) } });
                    var rc = FtsCallbackCode(answer);
                    if (rc != ResultCode.Ok) throw new EngineException(rc, "SQLITE_" + rc.ToString().ToUpperInvariant());
                }); }
                catch (EngineException error) when (error.Code == ResultCode.Done) { }
                break;
            default: throw new NotSupportedException("Unmapped FTS extension operation: " + method);
        }
        Send(new { kind = "result", code = 0, value });
    }
}
