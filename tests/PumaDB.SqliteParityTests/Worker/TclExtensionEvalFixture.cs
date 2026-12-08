using System.Text;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void RegisterExtensionEval(string name)
    {
        var db = _databases[name];
        int depth = 0;
        for (int arity = 1; arity <= 2; arity++)
        {
            var key = (name, "eval", arity);
            _callbacks.TryGetValue(key, out var previous);
            // ext/misc/eval.c is a test fixture, distinct from test_eval:
            // it executes every statement and concatenates every result cell.
            _callbacks[key] = db.RegisterScalar("eval", arity, (context, args) =>
            {
                if (args[0].Type == StorageClass.Null || args.Length == 2 && args[1].Type == StorageClass.Null) return;
                if (depth == 4) { context.SetError(ResultCode.Error, "eval() nested too deep"); return; }
                depth++;
                try
                {
                    string sql = CString(args[0].GetText());
                    string separator = args.Length == 2 ? CString(args[1].GetText()) : " ";
                    byte[] bytes = Encoding.UTF8.GetBytes(sql);
                    var result = new StringBuilder();
                    bool anyCell = false;
                    int offset = 0;
                    while (offset < bytes.Length)
                    {
                        var prepared = db.Prepare(bytes.AsSpan(offset));
                        using var statement = prepared.Statement;
                        if (prepared.Code != ResultCode.Ok)
                        { context.SetError(prepared.Code, db.LastError?.Message ?? "Preparation failed"); return; }
                        if (prepared.ConsumedUtf8Bytes <= 0) throw new InvalidOperationException("eval did not consume SQL");
                        offset += prepared.ConsumedUtf8Bytes;
                        if (statement is null) continue;
                        ResultCode code;
                        while ((code = statement.Step()) == ResultCode.Row)
                            for (int i = 0; i < statement.ColumnCount; i++)
                            {
                                anyCell = true;
                                // The C helper adds a separator only after
                                // nonempty accumulated output, including NULLs.
                                if (result.Length != 0) result.Append(separator);
                                var value = statement.CopyValue(i);
                                if (value.Type != StorageClass.Null) result.Append(CString(value.GetText()));
                            }
                        string? error = db.LastError?.Message;
                        ResultCode finalized = statement.FinalizeStatement();
                        if (code != ResultCode.Done || finalized != ResultCode.Ok)
                        { context.SetError(code != ResultCode.Done ? code : finalized, error ?? db.LastError?.Message ?? "Execution failed"); return; }
                    }
                    if (anyCell) context.SetText(result.ToString());
                }
                finally { depth--; }
            }, FunctionFlags.DirectOnly);
            previous?.Dispose();
        }
        Send(new { kind = "result", code = 0 });

        static string CString(string text)
        {
            int nul = text.IndexOf('\0');
            return nul < 0 ? text : text[..nul];
        }
    }
}
