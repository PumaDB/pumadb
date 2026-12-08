using System.Buffers.Binary;
using System.Text.Json;
using PumaDB.Core;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private void AlterFileFixture(JsonElement request)
    {
        string action = request.GetProperty("action").GetString()!;
        string file = request.GetProperty("file").GetString()!;
        if (file is not ("test.db" or "test2.db") || action is not ("set-modern" or "read"))
            throw new InvalidDataException("Unmapped ALTER file fixture operation");
        string path = Path.Combine(_root, file);
        if (action == "set-modern" && file != "test.db")
            throw new InvalidDataException("ALTER schema cookie belongs to the main fixture");

        if (action == "set-modern" && _databases.TryGetValue("db", out var db))
        {
            // alter2's raw header edit also changes the schema cookie. Preserve
            // that real invalidation while retaining PumaDB's format-4 WAL file.
            long cookie = db.Query("PRAGMA schema_version")[0][0].Integer;
            db.Execute("PRAGMA schema_version=" + unchecked((int)(cookie + 1)));
        }
        foreach (var connection in _databases.Values)
        {
            var result = connection.Checkpoint(CheckpointMode.Truncate);
            if (result.Code != ResultCode.Ok) throw new EngineException(result.Code, "ALTER fixture checkpoint failed");
        }
        using var stream = new FileStream(path, FileMode.Open, action == "read" ? FileAccess.Read : FileAccess.ReadWrite, FileShare.ReadWrite);
        Span<byte> header = stackalloc byte[100];
        stream.ReadExactly(header);
        if (!header[..16].SequenceEqual("SQLite format 3\0"u8)) throw new InvalidDataException("Invalid ALTER fixture header");
        int format = BinaryPrimitives.ReadInt32BigEndian(header[44..]);
        if (action == "set-modern")
        {
            if (format != 4) throw new InvalidDataException("Modern ALTER fixture unexpectedly changed format");
            if (!_databases.ContainsKey("db"))
            {
                uint cookie = BinaryPrimitives.ReadUInt32BigEndian(header[40..]);
                BinaryPrimitives.WriteUInt32BigEndian(header[40..], unchecked(cookie + 1));
                stream.Position = 40;
                stream.Write(header.Slice(40, 4));
                stream.Flush(true);
            }
        }
        Send(new { kind = "result", code = 0, value = format });
    }
}
