using System.Runtime.CompilerServices;
using System.Text.Json;
using PumaDB.Api;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed class TraceState
    {
        internal string Legacy = "", Profile = "", Modern = "", Active = "";
        internal TraceEvents Mask;
    }
    private sealed record TraceIdentity(long Value);
    private readonly Dictionary<Database, TraceState> _traces = [];
    private readonly ConditionalWeakTable<object, TraceIdentity> _traceIdentities = new();
    private long _nextTraceIdentity;

    private void ConfigureTrace(string name, JsonElement request)
    {
        var db = _databases[name];
        string method = request.TryGetProperty("method", out var kind) ? kind.GetString()! : "trace";
        if (!_traces.TryGetValue(db, out var state)) _traces[db] = state = new();
        if (!request.TryGetProperty("callback", out var callback))
        {
            Send(new { kind = "result", code = 0, value = method switch
            {
                "trace" => state.Legacy, "profile" => state.Profile, _ => state.Modern
            } });
            return;
        }
        string script = callback.GetString()!;
        if (method == "profile")
        {
            state.Profile = script;
            // sqlite3_profile disables the old trace registration; v2 remains.
            if (state.Active == "trace") state.Mask = TraceEvents.None;
        }
        else
        {
            state.Active = method;
            if (method == "trace") state.Legacy = script; else state.Modern = script;
            state.Mask = script.Length == 0 ? TraceEvents.None : method == "trace" ? TraceEvents.Statement :
                (TraceEvents)request.GetProperty("mask").GetInt32();
        }
        TraceEvents events = state.Mask | (state.Profile.Length != 0 ? TraceEvents.Profile : TraceEvents.None);
        db.SetTrace(events, events == TraceEvents.None ? null : e =>
        {
            // tclsqlite.c trims its statement input before preparation.
            string sql = (e.Sql ?? "").TrimStart();
            long nanos = e.Elapsed.Ticks * 100;
            if ((state.Mask & e.Kind) != 0)
            {
                Cell[] arguments;
                if (state.Active == "trace")
                {
                    string expanded = sql.StartsWith("--", StringComparison.Ordinal)
                        ? sql.Replace("\n", "\n-- ", StringComparison.Ordinal)
                        : (e.Statement?.ExpandedSql ?? "").TrimStart();
                    arguments = [Cell.From(expanded)];
                }
                else
                {
                    // Stable owned identities replace C addresses. They refer
                    // to the actual event's statement/connection objects.
                    long identity = _traceIdentities.GetValue((object?)e.Statement ?? db,
                        _ => new TraceIdentity(++_nextTraceIdentity)).Value;
                    arguments = e.Kind switch
                    {
                        TraceEvents.Statement => [Cell.From(identity), Cell.From(sql)],
                        TraceEvents.Profile => [Cell.From(identity), Cell.From(nanos)],
                        _ => [Cell.From(identity)]
                    };
                }
                _ = Callback(new { kind = "function", callback = state.Active == "trace" ? state.Legacy : state.Modern, args = arguments });
            }
            // tclsqlite.c ignores Tcl callback errors, while the product API
            // retains its explicit managed-exception contract.
            if (e.Kind == TraceEvents.Profile && state.Profile.Length != 0)
                _ = Callback(new { kind = "function", callback = state.Profile,
                    args = new[] { Cell.From(sql), Cell.From(nanos) } });
        });
        Send(new { kind = "result", code = 0, value = "" });
    }
}
