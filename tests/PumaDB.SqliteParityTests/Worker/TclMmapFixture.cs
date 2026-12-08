using System.Text.Json;
using PumaDB.Platform;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<string, TclIoReadTracker> _mmapTrackers = [];

    private IVfs MmapTracker(string name)
    {
        var tracker = new TclIoReadTracker(PlatformVfs.Default) { ObserveDatabaseMappings = true };
        _mmapTrackers[name] = tracker;
        return tracker;
    }

    private void MmapObservation(JsonElement request)
    {
        string name = request.GetProperty("db").GetString()!;
        if (!_databases.ContainsKey(name) || !_mmapTrackers.TryGetValue(name, out var tracker))
            throw new InvalidDataException("Mmap observation requires its connection's real VFS tracker");
        Send(new { kind = "result", code = 0, readBytes = tracker.DatabaseReadBytes,
            maps = tracker.DatabaseMappings, maximumEnd = tracker.MaximumMappingEnd });
    }
}
