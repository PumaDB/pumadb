using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed class RtreeBoxState(long id, double[] parameters)
    {
        internal readonly long Id = id;
        internal double[] Parameters = parameters;
    }

    private readonly ConditionalWeakTable<RtreeGeometryContext, RtreeBoxState> _rtreeBoxes = new();
    private long _rtreeIdentity;
    private static EngineException RtreeFixtureError(ResultCode code = ResultCode.Error)
        => new(code, code == ResultCode.NoMemory ? "out of memory" : "SQL logic error");

    // Ports of src/test_rtree.c and ext/rtree/test_rtreedoc.c. These helpers
    // supply application callbacks; tree traversal and ownership stay in PumaDB.
    private void RegisterRtreeFixture(string database, JsonElement request)
    {
        var db = _databases[database];
        string fixture = request.GetProperty("fixture").GetString()!;
        string script = request.TryGetProperty("script", out var s) ? s.GetString()! : "";
        long registration = ++_rtreeIdentity;
        _ftsFaultVfs?.Faults.Hit("rtree-registration");
        void Geometry(string name, RtreeGeometryCallback callback)
            => Replace(name, db.RegisterRtreeGeometry(name, callback, registration));
        void Query(string name, RtreeQueryCallback callback)
            => Replace(name, db.RegisterRtreeQuery(name, callback, registration));
        void Replace(string name, CallbackRegistration callback)
        {
            _callbacks.Remove((database, name, -1), out var old);
            _callbacks[(database, name, -1)] = callback;
            old?.Dispose();
        }
        switch (fixture)
        {
            case "cube":
                Geometry("cube", (context, coordinates) =>
                {
                    if (context.QueryData is not double[] p)
                    {
                        _ftsFaultVfs?.Faults.Hit("rtree-query");
                        p = context.Parameters.Select(v => v.ToReal()).ToArray();
                        if (p.Length != 6 || coordinates.Length != 6 || p[3] <= 0 || p[4] <= 0 || p[5] <= 0)
                            throw RtreeFixtureError();
                        context.QueryData = p;
                        context.DestroyQueryData = _ => { };
                    }
                    for (int i = 0; i < 3; i++)
                        if (coordinates[2 * i] > p[i] + p[i + 3] || coordinates[2 * i + 1] < p[i]) return false;
                    return true;
                });
                break;
            case "circle":
                Geometry("circle", (context, coordinates) => Circle(context, coordinates, false).Corners != 0);
                Query("Qcircle", (context, coordinates) =>
                {
                    var (corners, kind) = Circle(context, coordinates, true);
                    context.Score = kind switch
                    {
                        1 or 4 => context.Level,
                        2 => 100 - context.Level,
                        3 => context.Level == 1
                            ? Math.Max(0.01, 1 - (coordinates[1] - coordinates[0]) * (coordinates[3] - coordinates[2]) / 40000)
                            : 0,
                        _ => 100 - context.Level
                    };
                    if (kind != 1 && kind != 2 && kind != 3 && (context.RowId & 1) != 0) corners = 0;
                    context.Within = corners == 0 ? RtreeWithin.Outside : corners >= 4 ? RtreeWithin.Fully : RtreeWithin.Partly;
                });
                Query("breadthfirstsearch", (context, coordinates) =>
                {
                    if (context.Parameters.Count != 4 || coordinates.Length != 4) throw RtreeFixtureError();
                    double x0 = context.Parameters[0].ToReal(), x1 = context.Parameters[1].ToReal();
                    double y0 = context.Parameters[2].ToReal(), y1 = context.Parameters[3].ToReal();
                    context.Score = 100 - context.Level;
                    context.Within = context.ParentWithin == RtreeWithin.Fully ||
                        coordinates[0] >= x0 && coordinates[1] <= x1 && coordinates[2] >= y0 && coordinates[3] <= y1
                        ? RtreeWithin.Fully
                        : coordinates[1] >= x0 && coordinates[0] <= x1 && coordinates[3] >= y0 && coordinates[2] <= y1
                            ? RtreeWithin.Partly : RtreeWithin.Outside;
                });
                break;
            case "box":
                Geometry("box", (context, coordinates) =>
                {
                    var state = _rtreeBoxes.GetValue(context, c => new(++_rtreeIdentity, c.Parameters.Select(v => v.ToReal()).ToArray()));
                    bool arity = state.Parameters.Length == coordinates.Length;
                    var answer = Callback(new { kind = "rtree-geometry", callback = script, registration,
                        handle = state.Id, parameters = state.Parameters, coordinates = coordinates.ToArray() });
                    if (answer.TryGetProperty("error", out _)) throw RtreeFixtureError();
                    string action = answer.GetProperty("action").GetString()!;
                    if (action == "zero") state.Parameters = [0];
                    else if (action is "user" or "user_is_zero")
                    {
                        if (context.QueryData is not null || context.DestroyQueryData is not null) throw RtreeFixtureError();
                        if (action == "user")
                        {
                            context.QueryData = answer.GetProperty("script").GetString()!;
                            context.DestroyQueryData = value => Callback(new { kind = "function", callback = (string)value!, args = Array.Empty<Cell>() });
                        }
                    }
                    if (!arity) throw RtreeFixtureError();
                    // The upstream helper checks arity before invoking Tcl. Its
                    // 'zero' callback changes nParam but leaves aParam's tail.
                    double[] parameters = state.Parameters.Length == coordinates.Length
                        ? state.Parameters : context.Parameters.Select(v => v.ToReal()).ToArray();
                    if (action == "zero") parameters[0] = 0;
                    for (int i = 0; i < coordinates.Length; i += 2)
                        if (coordinates[i] > parameters[i + 1] || coordinates[i + 1] < parameters[i]) return false;
                    return true;
                });
                break;
            case "qbox":
                Query("qbox", (context, coordinates) =>
                {
                    var answer = Callback(new { kind = "rtree-query", callback = script,
                        parameters = context.Parameters.Select(v => v.ToReal()).ToArray(), coordinates = coordinates.ToArray(),
                        queue = context.QueuedByLevel.ToArray(), level = context.Level, maximumLevel = context.MaximumLevel,
                        rowid = context.RowId, parentScore = context.ParentScore, parentWithin = (int)context.ParentWithin });
                    if (answer.TryGetProperty("error", out _)) throw RtreeFixtureError();
                    context.Within = (RtreeWithin)answer.GetProperty("within").GetInt32();
                    context.Score = answer.GetProperty("score").GetDouble();
                });
                break;
            default: throw new InvalidDataException("Unreviewed RTREE callback fixture");
        }
        Send(new { kind = "result", code = 0, registration });
    }

    private static (int Corners, int Kind) Circle(RtreeGeometryContext context, ReadOnlySpan<double> a, bool query)
    {
        if (a.Length != 4) throw RtreeFixtureError();
        if (context.QueryData is not double[] p)
        {
            var args = context.Parameters;
            if (query && args.Count == 1)
            {
                p = new double[4];
                foreach (string part in args[0].GetText().Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part.Length < 3 || part[1] != ':') continue;
                    int index = "xyre".IndexOf(part[0]);
                    if (index >= 0) p[index] = SqlValue.FromText(part[2..]).ToReal();
                }
            }
            else
            {
                if (args.Count != (query ? 4 : 3)) throw RtreeFixtureError();
                p = args.Select(v => v.ToReal()).ToArray();
            }
            if (p[2] < 0) throw RtreeFixtureError(query ? ResultCode.NoMemory : ResultCode.Error);
            context.QueryData = p;
            context.DestroyQueryData = _ => { };
        }
        int corners = 0;
        for (int i = 0; i < 4; i++)
        {
            double x = a[i & 1] - p[0], y = a[2 + ((i >> 1) & 1)] - p[1];
            if (x * x + y * y < p[2] * p[2]) corners++;
        }
        if (corners == 0 && (a[0] <= p[0] && a[1] >= p[0] && a[2] <= p[1] + p[2] && a[3] >= p[1] - p[2] ||
                            a[0] <= p[0] + p[2] && a[1] >= p[0] - p[2] && a[2] <= p[1] && a[3] >= p[1])) corners = 1;
        return (corners, query ? (int)p[3] : 0);
    }
}
