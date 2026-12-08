using System.Text.Json;
using PumaDB.Platform;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private PowerLossVfs? _powerLossVfs;
    private string? _powerLossReceipt;
    private void PowerLossControl(JsonElement request)
    {
        string method = request.GetProperty("method").GetString()!;
        if (method == "enable")
        {
            if (_powerLossVfs is not null || _databases.Count != 0)
                throw new InvalidDataException("Power-loss VFS must be installed before opening a database");
            string receipt = Path.GetFullPath(request.GetProperty("receipt").GetString()!, _root);
            if (!receipt.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || File.Exists(receipt))
                throw new InvalidDataException("Power-loss receipt must be new and inside the owned fixture");
            _powerLossReceipt = receipt;
            _powerLossVfs = new(PlatformVfs.Default, request.GetProperty("seed").GetInt32(), result =>
            {
                File.WriteAllText(receipt, JsonSerializer.Serialize(result));
                // Exit does not dispose connections or run their WAL checkpoint
                // cleanup. Only writes selected by the crash model reach disk.
                Environment.Exit(255);
            });
        }
        else if (method == "configure")
        {
            string file = request.GetProperty("file").GetString()!;
            if (file.Length > 0) file = Path.GetFullPath(file, _root);
            (_powerLossVfs ?? throw new InvalidDataException("Missing crash VFS")).Configure(
                request.GetProperty("sectorSize").GetInt32(), (PowerLossVfs.Device)request.GetProperty("device").GetInt32(),
                request.GetProperty("delay").GetInt32(), file);
        }
        else if (method == "now") (_powerLossVfs ?? throw new InvalidDataException("Missing crash VFS")).CrashNow();
        else if (method == "complete")
        {
            if (_databases.Count != 0 || _powerLossVfs is null || _powerLossReceipt is null || File.Exists(_powerLossReceipt))
                throw new InvalidDataException("A completed crash position requires every owner closed and a new receipt");
            File.WriteAllText(_powerLossReceipt, JsonSerializer.Serialize(_powerLossVfs.CompletedReceipt()));
        }
        else throw new InvalidDataException("Unknown power-loss command");
        Send(new { kind = "result", code = 0 });
    }
}
