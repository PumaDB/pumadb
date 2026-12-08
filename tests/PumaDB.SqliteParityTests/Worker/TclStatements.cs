using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<string, Statement> _statements = new(StringComparer.Ordinal);
    private readonly HashSet<Database> _extendedResultCodes = [];

    private int ReturnCode(Database db, ResultCode code)
        => _extendedResultCodes.Contains(db) ? (int)code : (int)code & 255;

    // Map the ownership and byte-count contracts in SQLite test1.c onto the
    // public managed API. No SQL is executed by the bookkeeping connection.
    private void PrepareStatement(string name, JsonElement request)
    {
        bool utf16 = request.TryGetProperty("utf16", out var raw);
        byte[] input = utf16 ? Convert.FromHexString(raw.GetString()!) : Encoding.UTF8.GetBytes(request.GetProperty("sql").GetString()!);
        int length = request.GetProperty("bytes").GetInt32();
        if (length > input.Length + (utf16 ? 2 : 1))
            throw new InvalidDataException("Native prepare overread fixture requires a separate ABI review");
        if (length >= 0) Array.Resize(ref input, length);
        var utf16Value = utf16 ? SqlValue.FromText(input, NativeUtf16) : SqlValue.Null;
        byte[] bytes = utf16 ? utf16Value.Reencode(TextEncoding.Utf8).Bytes.ToArray() : input;
        int flags = request.TryGetProperty("flags", out var f) ? f.GetInt32() : 0;
        if ((flags & ~0x37) != 0) throw new InvalidDataException("Unmapped native prepare flag");
        // SQLITE_PREPARE_NORMALIZE (0x02) is a documented no-op in SQLite.
        var options = new PrepareOptions(Persistent: (flags & 1) != 0, NoVirtualTables: (flags & 4) != 0,
            DontLog: (flags & 0x10) != 0, FromDdl: (flags & 0x20) != 0);
        var db = _databases[name];
        var result = db.Prepare(bytes, options);
        string? prepareError = result.Code == ResultCode.Ok ? null : db.LastError?.Message ?? EngineInfo.ErrorString(result.Code);
        string handle = request.GetProperty("handle").GetString()!;
        if (result.Statement is { } statement) _statements.Add(handle, statement);
        else handle = "";
        int consumed = result.ConsumedUtf8Bytes;
        if (utf16)
        {
            int skip = SqliteText.Convert(bytes.AsSpan(0, consumed), TextEncoding.Utf8, utf16Value.Encoding).Length + input.Length - utf16Value.ByteLength;
            Send(new { kind = "result", code = ReturnCode(db,result.Code), error=prepareError, handle, tail = Convert.ToHexString(input.AsSpan(Math.Min(skip, input.Length))) });
        }
        // Transport bytes, not a Tcl sqlite3_onecolumn string: the latter
        // uses strlen and would discard a retained terminal/embedded NUL.
        else Send(new { kind = "result", code = ReturnCode(db,result.Code), error=prepareError, handle, tail = Convert.ToHexString(bytes.AsSpan(consumed)) });
    }

    private void StatementOperation(string name, JsonElement request)
    {
        string handle = request.GetProperty("handle").GetString()!;
        string method = request.GetProperty("method").GetString()!;
        var db = _databases[name];
        Statement? statement = handle.Length == 0 || handle == "0" ? null : _statements[handle];
        ResultCode rc = ResultCode.Ok;
        object? value = null;
        string[]? columns = null;
        Cell[]? row = null;
        int column = request.TryGetProperty("column", out var c) ? c.GetInt32() : 0;
        try
        {
        switch (method)
        {
            case "step":
                long started = Stopwatch.GetTimestamp();
                bool outer = !_deferredClosing.Contains(db) && !_deadlines.ContainsKey(db);
                if (outer) { _deadlines.Add(db, started); InstallProgress(db); }
                try { rc = statement?.Step() ?? ResultCode.Misuse; }
                finally
                {
                    if (outer) { _deadlines.Remove(db); InstallProgress(db); }
                }
                if (rc == ResultCode.Row)
                {
                    columns = Enumerable.Range(0, statement!.ColumnCount).Select(statement.GetColumnName).ToArray();
                    row = Enumerable.Range(0, statement.ColumnCount).Select(i => TclCell(statement,i)).ToArray();
                }
                break;
            case "reset": rc = statement?.Reset() ?? ResultCode.Ok; break;
            case "finalize":
                rc = statement?.FinalizeStatement() ?? ResultCode.Ok;
                _statements.Remove(handle);
                break;
            case "clear_bindings": rc = statement?.ClearBindings() ?? ResultCode.Misuse; value = (int)rc; break;
            case "bind":
                int index = request.GetProperty("index").GetInt32();
                string type = request.GetProperty("type").GetString()!;
                string text = request.GetProperty("value").GetString()!;
                int size = request.GetProperty("bytes").GetInt32();
                byte[] data = type is "text" or "text16" or "blob" ? Convert.FromHexString(text) : [];
                if (type == "text" && size < 0) { int end = Array.IndexOf(data, (byte)0); if (end >= 0) Array.Resize(ref data, end); }
                if (type == "text16" && size < 0)
                {
                    int end = 0;
                    while (end + 1 < data.Length && (data[end] != 0 || data[end + 1] != 0)) end += 2;
                    // test_bind_text16 appends three zero bytes before a
                    // negative-length call, retaining an odd trailing byte.
                    if (end < data.Length && end + 1 == data.Length) end += 2;
                    Array.Resize(ref data, end);
                }
                if (size >= 0 && type is "text" or "text16" or "blob")
                {
                    if (size > data.Length) throw new InvalidDataException("Native bind overread fixture requires a separate ABI review");
                    Array.Resize(ref data, size);
                }
                rc = type switch
                {
                    "null" => statement!.BindNull(index),
                    "int" => statement!.Bind(index, int.Parse(text, CultureInfo.InvariantCulture)),
                    "int64" => statement!.Bind(index, long.Parse(text, CultureInfo.InvariantCulture)),
                    "double" => statement!.Bind(index, TestDouble(text)),
                    "text" => statement!.BindText(index, data),
                    "text16" => statement!.BindValue(index, SqlValue.FromText(data, NativeUtf16)),
                    "blob" => statement!.BindBlob(index, data),
                    "zeroblob" or "zeroblob64" => statement!.BindZeroBlob(index, long.Parse(text, CultureInfo.InvariantCulture)),
                    _ => throw new InvalidDataException("Unmapped native binding type " + type)
                };
                break;
            case "column_count": value = statement?.ColumnCount ?? 0; break;
            case "data_count": value = statement?.DataCount ?? 0; break;
            case "bind_parameter_count": value = statement?.ParameterCount ?? 0; break;
            case "bind_parameter_name": value = statement!.GetParameterName(column) ?? ""; break;
            case "bind_parameter_index": value = statement!.FindParameter(Encoding.UTF8.GetBytes(request.GetProperty("value").GetString()!)); break;
            case "column_name": value = statement!.GetColumnName(column); break;
            case "column_decltype": value = statement!.GetDeclaredType(column) ?? ""; break;
            case "column_type": value = statement!.GetColumnType(column).ToString().ToUpperInvariant().Replace("REAL", "FLOAT"); break;
            case "column_int": value = unchecked((int)statement!.GetInt64(column)); break;
            case "column_int64": value = statement!.GetInt64(column); break;
            case "column_double": value = Cell.From(statement!.GetDouble(column)); break;
            case "column_text": value = new Cell("text-utf8",Convert.ToHexString(statement!.GetTextUtf8(column))); break;
            case "column_text16": value = Cell.From(TerminatedUtf16(statement!.CopyValue(column))); break;
            case "column_bytes16": value = statement!.CopyValue(column).Cast(Affinity.Text, NativeUtf16).ByteLength; break;
            case "column_name16": value = Cell.From(TerminatedUtf16(SqlValue.FromText(statement!.GetColumnName(column)))); break;
            case "column_decltype16": value = Cell.From(TerminatedUtf16(statement!.GetDeclaredType(column) is { } declared ? SqlValue.FromText(declared) : SqlValue.Null)); break;
            case "column_blob": value = Cell.From(statement!.GetBlob(column).ToArray()); break;
            case "column_bytes": value = statement!.GetColumnType(column) == ColumnType.Blob ? statement.GetBlob(column).Length : statement.GetTextUtf8(column).Length; break;
            case "stmt_readonly": value = statement!.ReadOnly ? 1 : 0; break;
            case "stmt_busy": value = statement!.Busy ? 1 : 0; break;
            case "stmt_status":
                StatementStatus status = column switch
                {
                    1 => StatementStatus.FullScanSteps, 2 => StatementStatus.Sorts,
                    3 => StatementStatus.AutomaticIndexRows, 4 => StatementStatus.VmSteps,
                    5 => StatementStatus.Reprepares, 6 => StatementStatus.Runs,
                    _ => throw new InvalidDataException("Unreviewed native statement status " + column)
                };
                value = statement!.GetStatus(status, request.GetProperty("reset").GetBoolean());
                break;
            case "status-range":
                try
                {
                    _ = statement!.GetStatus((StatementStatus)99);
                    throw new InvalidDataException("Unsupported statement counter was accepted");
                }
                catch (ArgumentOutOfRangeException error) { value = error.GetType().Name + ":" + error.ParamName; }
                break;
            case "stmt_isexplain": value = statement!.ExplainMode; break;
            case "expired": value = statement!.SchemaVersion != db.SchemaVersion || statement.BindingsChanged ? 1 : 0; break;
            case "sql": value = statement!.Sql; break;
            case "expanded_sql": value = statement!.ExpandedSql; break;
            default: throw new InvalidDataException("Unmapped native statement operation " + method);
        }
        }
        catch (ArgumentOutOfRangeException error) when (request.TryGetProperty("rangeProbe", out var probe) && probe.GetBoolean())
        {
            // This test-only probe reports the exception from the actual
            // public getter; it never changes its range/ownership contract.
            Send(new { kind = "result", code = 0, exception = error.GetType().Name, parameter = error.ParamName });
            return;
        }
        catch (InvalidOperationException error) when (request.TryGetProperty("rowProbe", out var probe) && probe.GetBoolean())
        {
            Send(new { kind = "result", code = 0, exception = error.GetType().Name, message = error.Message });
            return;
        }
        // Match the connection's native return-code setting. LastError still
        // retains the extended result independently of this façade's mask.
        Send(new { kind = "result", code = 0, rc = ReturnCode(db, rc), error = db.LastError?.Message ?? "not an error", value, columns, row });
    }

    private void BindFromSelect(string name, JsonElement request)
    {
        var db = _databases[name];
        var prepared = db.Prepare(request.GetProperty("sql").GetString()!);
        if (prepared.Code != ResultCode.Ok) throw new EngineException(prepared.Code, "error in SQL: " + db.LastError?.Message);
        using var select = prepared.Statement!;
        ResultCode step = select.Step();
        var columns = step == ResultCode.Row ? Enumerable.Range(0, select.ColumnCount).Select(select.GetColumnName).ToArray() : [];
        var row = step == ResultCode.Row ? Enumerable.Range(0, select.ColumnCount).Select(i => TclCell(select, i)).ToArray() : [];
        if (step == ResultCode.Row) _ = _statements[request.GetProperty("handle").GetString()!].BindValue(request.GetProperty("index").GetInt32(), select.CopyValue(0));
        var rc = select.FinalizeStatement();
        if (rc != ResultCode.Ok) throw new EngineException(rc, "error runnning SQL: " + db.LastError?.Message);
        Send(new { kind = "result", code = 0, rc = ReturnCode(db, rc), columns, row });
    }

    private static TextEncoding NativeUtf16 => BitConverter.IsLittleEndian ? TextEncoding.Utf16LittleEndian : TextEncoding.Utf16BigEndian;
    private static byte[] TerminatedUtf16(SqlValue value)
    {
        if (value.Type == StorageClass.Null) return [];
        ReadOnlySpan<byte> text = value.Cast(Affinity.Text, NativeUtf16).Bytes;
        int length = 0;
        while (length + 1 < text.Length && (text[length] != 0 || text[length + 1] != 0)) length += 2;
        byte[] result = new byte[length + 2];
        text[..length].CopyTo(result);
        return result;
    }

    private static double TestDouble(string text)
    {
        ulong bits = text switch
        {
            "NaN" => 0x7fffffffffffffff, "SNaN" => 0x7ff7ffffffffffff,
            "-NaN" => 0xffffffffffffffff, "-SNaN" => 0xfff7ffffffffffff,
            "+Inf" or "Inf" => 0x7ff0000000000000, "-Inf" => 0xfff0000000000000,
            "Epsilon" => 1, "-Epsilon" => 0x8000000000000001,
            "NaN0" => 0x7ff8000000000000, "-NaN0" => 0xfff8000000000000,
            _ => 0
        };
        return bits != 0 ? BitConverter.UInt64BitsToDouble(bits) : double.Parse(text, CultureInfo.InvariantCulture);
    }
}
