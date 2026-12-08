using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterTestEval(string name)
    {
        var db = _databases[name];
        var key = (name, "test_eval", 1);
        _callbacks.TryGetValue(key, out var previous);
        bool active = false;
        // test_func.c/test_eval steps only the first statement and returns
        // its first cell. Its recursion guard belongs to this connection.
        _callbacks[key] = db.RegisterScalar("test_eval", 1, (context, args) =>
        {
            if (active) { context.SetError(ResultCode.Error, "nested test_eval()"); return; }
            active = true;
            try
            {
                if (args[0].Type == StorageClass.Null)
                {
                    context.SetError(ResultCode.Misuse, "sqlite3_prepare_v2() error: " + (db.LastError?.Message ?? "not an error"));
                    return;
                }
                string sql = args[0].GetText();
                int nul = sql.IndexOf('\0');
                if (nul >= 0) sql = sql[..nul];
                var prepared = db.Prepare(sql);
                ResultCode code = prepared.Code;
                string? error = db.LastError?.Message;
                if (code == ResultCode.Ok && prepared.Statement is { } statement)
                {
                    using (statement)
                    {
                        code = statement.Step();
                        if (code == ResultCode.Row) context.SetResult(statement.CopyValue(0));
                        error = db.LastError?.Message;
                        code = statement.FinalizeStatement();
                    }
                }
                if (code != ResultCode.Ok)
                    context.SetError((ResultCode)ReturnCode(db,code), "sqlite3_prepare_v2() error: " + error);
            }
            finally { active = false; }
        });
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });
    }
}
