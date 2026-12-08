using System.Text.Json;
using PumaDB.Platform;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<string, TclIoReadTracker> _chunkTrackers = [];

    private IVfs ChunkTracker(string name)
    {
        var tracker = new TclIoReadTracker(PlatformVfs.Default);
        _chunkTrackers[name] = tracker;
        return tracker;
    }

    private void ConfigureChunkFixture(JsonElement request)
    {
        string name = request.GetProperty("db").GetString()!;
        string schema = request.GetProperty("schema").GetString()!;
        int size = request.GetProperty("size").GetInt32();
        if (schema != "main" || size is not (1024 or 32768 or 1048576) || !_chunkTrackers.TryGetValue(name, out var tracker))
            throw new InvalidDataException("Unreviewed main-file chunk fixture");
        string path = _databases[name].GetDatabases().Single(d => d.Schema == schema).Filename;
        if (string.IsNullOrEmpty(path)) throw new InvalidDataException("Chunk fixture requires a real file");
        // os_unix.c rounds xTruncate and SIZE_HINT to whole chunks. The
        // owned VFS has no size-hint operation, so grow at its actual writes.
        // WAL/SHM and other connections retain their original file behavior.
        tracker.ChunkDatabasePath = path;
        tracker.DatabaseChunkSize = size;
        Send(new { kind = "result", code = 0 });
    }

    private void ApplyChunkSizeHint(JsonElement request)
    {
        string name = request.GetProperty("db").GetString()!;
        long size = request.GetProperty("size").GetInt64();
        if (request.GetProperty("schema").GetString() != "main" || size != 20971520 ||
            !_chunkTrackers.TryGetValue(name, out var tracker) || tracker.DatabaseChunkSize != 1024)
            throw new InvalidDataException("Unreviewed main-file size hint");
        // Grow the actual already-open main file. Opening a second POSIX file
        // descriptor just for this fixture would disturb process-owned locks.
        tracker.SizeHint(size);
        Send(new { kind = "result", code = 0 });
    }
}
