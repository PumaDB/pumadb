using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;
using System.Text.Json;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Stack<(FtsTokenCallback Emit, string? Locale)> _ftsTokenCallbacks = [];

    private void RegisterFts4TokenizerAlias(string name,JsonElement request)
    {
        var db=_databases[name];string alias=request.GetProperty("alias").GetString()!;
        if(alias is not ("blah" or "blah2" or "mytok" or "mytok2" or "mytok3"))
            throw new InvalidDataException("Unreviewed FTS4 alias fixture");
        _callbacks[(name,"tokenizer:"+alias,-1)]=db.RegisterFtsTokenizer(alias,
            arguments=>db.CreateFtsTokenizer("simple",arguments,fts5:false));
        Send(new{kind="result",code=0});
    }

    private void RegisterFts4TokenizerTest(string name)
    {
        var db = _databases[name];
        _callbacks[(name, "fts3_tokenizer_test", -1)] = db.RegisterScalar("fts3_tokenizer_test", -1, (context, args) =>
        {
            if (args.Length < 2) throw new EngineException(ResultCode.Error, "insufficient arguments");
            string tokenizerName = args[0].GetText();
            FtsTokenizer tokenizer;
            try { tokenizer = db.CreateFtsTokenizer(tokenizerName, args[1..^1].ToArray().Select(a => a.GetText()).ToArray(), fts5: false); }
            catch (EngineException e) when(e.PrimaryCode==ResultCode.Error && !e.Message.StartsWith("unknown tokenizer:",StringComparison.Ordinal))
            { throw new EngineException(ResultCode.Error, "error in xCreate()"); }
            using (tokenizer)
            {
                byte[] input = args[^1].Bytes.ToArray();
                List<Cell> values = [];
                int position = 0;
                tokenizer.Tokenize(input, new(FtsTokenizeFlags.Document), (token, start, end, _) =>
                {
                    values.Add(Cell.From((long)position++));
                    values.Add(new("text-utf8", Convert.ToHexString(token)));
                    values.Add(new("text-utf8", Convert.ToHexString(input.AsSpan(start, end - start))));
                });
                // Tcl formats its list exactly as the native test-only
                // callback does; all token bytes and offsets come from PumaDB.
                var answer = Callback(new { kind = "function", callback = "list", args = values });
                if (answer.TryGetProperty("error", out var error)) throw new EngineException(ResultCode.Error, error.GetString()!);
                context.SetResult(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!));
            }
        });
        Send(new { kind = "result", code = 0 });
    }

    private void RegisterTclFtsTokenizer(string name, JsonElement request)
    {
        var db = _databases[name];
        string tokenizer = request.GetProperty("name").GetString()!;
        string callback = request.GetProperty("callback").GetString()!;
        string? parent = request.GetProperty("parent").GetString();
        bool version2 = request.GetProperty("version2").GetBoolean();
        int version = request.GetProperty("version").GetInt32();
        string error = version2 ? "error in fts5_api.xCreateTokenizer_v2()" : "error in fts5_api.xCreateTokenizer()";
        if (version2 && version > 2) throw new EngineException(ResultCode.Error, error);
        // Resolve the parent at registration, just as xFindTokenizer does.
        if (parent is not null && !db.TestHasFtsTokenizer(parent)) throw new EngineException(ResultCode.Error, error);
        var key = (name, "tokenizer:" + tokenizer, -1);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = db.RegisterFtsTokenizer(tokenizer, arguments =>
        {
            FtsTokenizer? inner = parent is null ? null : db.CreateFtsTokenizer(parent);
            try
            {
                var answer = Callback(new { kind = "function", callback, args = arguments.Select(Cell.From).ToArray() });
                if (answer.TryGetProperty("error", out _)) throw new EngineException(ResultCode.Error, "error in tokenizer constructor");
                string script = TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!).GetText();
                return new TclTokenizer(this, script, version2, inner);
            }
            catch { inner?.Dispose(); throw; }
        });
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });
    }

    private void TclFtsEmit(JsonElement request)
    {
        if (!_ftsTokenCallbacks.TryPeek(out var frame))
            throw new EngineException(ResultCode.Error, "sqlite3_fts5_token may only be used by tokenizer callback");
        frame.Emit(Convert.FromHexString(request.GetProperty("hex").GetString()!),
            request.GetProperty("start").GetInt32(), request.GetProperty("end").GetInt32(),
            (FtsTokenFlags)request.GetProperty("flags").GetInt32());
        Send(new { kind = "result", code = 0 });
    }

    private void TclFtsLocale()
    {
        if (!_ftsTokenCallbacks.TryPeek(out var frame))
            throw new EngineException(ResultCode.Error, "sqlite3_fts5_locale may only be used by tokenizer callback");
        Send(new { kind = "result", code = 0, value = frame.Locale ?? "" });
    }

    private sealed class TclTokenizer(TclWorker worker, string callback, bool version2, FtsTokenizer? parent) : FtsTokenizer
    {
        public override void Tokenize(ReadOnlySpan<byte> text, FtsTokenizeContext context, FtsTokenCallback emit)
        {
            if (parent is null) TokenizePart(text, context, emit);
            else parent.Tokenize(text, version2 ? context : context with { Locale = null },
                (token, _, _, _) => TokenizePart(token, context, emit));
        }

        private void TokenizePart(ReadOnlySpan<byte> text, FtsTokenizeContext context, FtsTokenCallback emit)
        {
            string flags = context.Flags switch
            {
                FtsTokenizeFlags.Document => "document",
                FtsTokenizeFlags.Auxiliary => "aux",
                FtsTokenizeFlags.Query => "query",
                FtsTokenizeFlags.Query | FtsTokenizeFlags.Prefix => "prefixquery",
                _ => throw new InvalidDataException("Invalid tokenizer flags")
            };
            worker._ftsTokenCallbacks.Push((emit, version2 ? context.Locale : null));
            try
            {
                var answer = worker.Callback(new { kind = "function", callback,
                    args = new[] { Cell.From(flags), new Cell("text-utf8", Convert.ToHexString(text)) } });
                if (answer.TryGetProperty("error", out _)) throw new EngineException(ResultCode.Error, "SQL logic error");
            }
            finally { worker._ftsTokenCallbacks.Pop(); }
        }

        public override void Dispose() => parent?.Dispose();
    }
}
