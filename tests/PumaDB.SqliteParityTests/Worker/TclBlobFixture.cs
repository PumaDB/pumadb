using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed class TclBlob(string database, BlobHandle handle)
    {
        internal readonly string Database = database;
        internal readonly BlobHandle Handle = handle;
        internal int Position;
    }

    private readonly Dictionary<int, TclBlob> _blobs = [];
    private int _nextBlob;

    private void BlobChannel(JsonElement request, string operation, string name)
    {
        if (operation == "blob-open")
        {
            var opened = _databases[name].TryOpenBlob(request.GetProperty("table").GetString()!,
                request.GetProperty("column").GetString()!, request.GetProperty("rowid").GetInt64(),
                request.GetProperty("writable").GetBoolean(), request.GetProperty("schema").GetString()!);
            if (opened.Blob is null)
            {
                Send(new { kind = "result", code = (int)opened.Code, error = opened.Error!.Value.Message });
                return;
            }
            int id = ++_nextBlob;
            _blobs.Add(id, new(name, opened.Blob));
            Send(new { kind = "result", code = 0, handle = id });
            return;
        }
        int index = request.GetProperty("handle").GetInt32();
        var blob = _blobs[index];
        if (blob.Database != name) throw new InvalidDataException("BLOB connection mismatch");
        switch (operation)
        {
            case "blob-api":
                string method = request.GetProperty("method").GetString()!;
                ResultCode code;
                byte[]? output = null;
                if (method == "bytes")
                {
                    Send(new { kind = "result", code = 0, count = blob.Handle.Length });
                    return;
                }
                if (method == "reopen") code = blob.Handle.TryReopen(request.GetProperty("rowid").GetInt64());
                else
                {
                    long offset = request.GetProperty("offset").GetInt64();
                    if (method == "read")
                    {
                        int count = request.GetProperty("count").GetInt32();
                        if (count < 0 || count > 16 * 1024 * 1024)
                            throw new InvalidDataException("Native buffer extent needs explicit ABI review");
                        output = new byte[count];
                        code = blob.Handle.TryRead(offset, output);
                    }
                    else if (method == "write")
                        code = blob.Handle.TryWrite(offset, Convert.FromHexString(request.GetProperty("hex").GetString()!));
                    else throw new InvalidDataException("Unmapped raw BLOB method");
                }
                Send(new { kind = "result", code = (int)code, error = _databases[name].LastError?.Message,
                    hex = output is null ? "" : Convert.ToHexString(output) });
                return;
            case "blob-close":
                _blobs.Remove(index);
                ResultCode closed = blob.Handle.Close();
                Send(new { kind = "result", code = (int)closed, error = _databases[name].LastError?.Message });
                return;
            case "blob-read":
                int requested = request.GetProperty("count").GetInt32();
                if (requested < 0 || requested > 16 * 1024 * 1024) throw new InvalidDataException("BLOB read budget");
                byte[] bytes = new byte[Math.Min(requested, blob.Handle.Length - blob.Position)];
                blob.Handle.Read(blob.Position, bytes);
                blob.Position += bytes.Length;
                Send(new { kind = "result", code = 0, hex = Convert.ToHexString(bytes) });
                return;
            case "blob-write":
                byte[] data = Convert.FromHexString(request.GetProperty("hex").GetString()!);
                blob.Handle.Write(blob.Position, data);
                blob.Position += data.Length;
                Send(new { kind = "result", code = 0, count = data.Length });
                return;
            case "blob-seek":
                int basis = request.GetProperty("origin").GetString() switch
                {
                    "start" => 0,
                    "current" => blob.Position,
                    "end" => blob.Handle.Length,
                    _ => throw new InvalidDataException("Unmapped BLOB seek origin")
                };
                long position = basis + request.GetProperty("offset").GetInt64();
                if (position < 0 || position > blob.Handle.Length) throw new InvalidDataException("BLOB seek outside value");
                blob.Position = (int)position;
                Send(new { kind = "result", code = 0, position });
                return;
            default: throw new InvalidDataException("Unmapped BLOB channel operation");
        }
    }
}
