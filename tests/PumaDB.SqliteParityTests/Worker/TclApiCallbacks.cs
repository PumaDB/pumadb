using System.Globalization;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<(Database, string), string> _hookScripts = [];

    private void ConfigureHook(string database, JsonElement request)
    {
        var db = _databases[database];
        string method = request.GetProperty("method").GetString()!;
        string previous = _hookScripts.GetValueOrDefault((db, method), "");
        bool setter = request.TryGetProperty("callback", out var callback);
        if (setter)
        {
            string script = callback.GetString()!;
            JsonElement Invoke(params Cell[] args) => Callback(new { kind = "function", callback = script, args });
            int Integer(JsonElement result) => result.TryGetProperty("error", out _) ? 1 :
                int.TryParse(TclValue(JsonSerializer.Deserialize<Cell>(result.GetProperty("value"), _json)!).GetText(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
            switch (method)
            {
                case "commit_hook": db.SetCommitHook(script.Length == 0 ? null : () => Integer(Invoke()) != 0); break;
                case "rollback_hook": db.SetRollbackHook(script.Length == 0 ? null : () => { _ = Invoke(); }); break;
                case "update_hook": db.SetUpdateHook(script.Length == 0 ? null : e => { _ = Invoke(Cell.From(e.Operation.ToString().ToUpperInvariant()), Cell.From(e.Schema), Cell.From(e.Table), Cell.From(e.RowId)); }); break;
                case "busy": db.SetBusyHandler(script.Length == 0 ? null : tries => Integer(Invoke(Cell.From((long)tries))) == 0); break;
                case "wal_hook": db.SetWalHook(script.Length == 0 ? null : (_, schema, frames) =>
                    (ResultCode)Integer(Invoke(Cell.From(schema), Cell.From((long)frames)))); break;
                default: throw new InvalidDataException("Unmapped Tcl hook " + method);
            }
            _hookScripts[(db, method)] = script;
        }
        Send(new { kind = "result", code = 0, value = setter && method is "commit_hook" or "busy" ? "" : previous });
    }
}
