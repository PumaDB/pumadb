using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

internal static class OsErrorOpenLoop
{
    internal static void Run(string folder, string modeName)
    {
        Durability mode = Enum.Parse<Durability>(modeName);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "test.db");
        var vfs = new TclWorker.FtsFaultVfs(PlatformVfs.Default);
        var options = new DatabaseOptions { Vfs = vfs, Storage = new() { Durability = mode, ReadOnly = true } };
        File.WriteAllBytes(path, []);
        // Native sqlite3_open defers reading its empty file. The owned API
        // eagerly validates it and requires writable initialization first.
        var empty = Database.TryOpen(path, options);
        Require(empty.Database is null && empty.Code == ResultCode.ReadOnly, "Empty read-only admission");
        Require(vfs.OpenFiles == 0, "Empty admission leaked a handle");
        using (var seed = Database.Open(path, new() { Vfs = vfs, Storage = new() { Durability = mode } }))
            Require(seed.Query("SELECT count(*) FROM sqlite_schema")[0][0].Integer == 0, "Empty catalog");

        const int maximum = 20000;
        var owners = new List<Database>(maximum);
        OpenResult terminal = default;
        int handlesAtLimit = 0;
        try
        {
            for (int i = 0; i < maximum; i++)
            {
                terminal = Database.TryOpen(path, options);
                if (terminal.Database is not { } database) break;
                owners.Add(database);
            }
            handlesAtLimit = vfs.OpenFiles;
        }
        finally
        {
            // Release descriptors before serializing diagnostics or reopening.
            // A failed open must also have released all partially opened files.
            foreach (var owner in owners) owner.Dispose();
        }
        Require(owners.Count > 0, "No successful owner before the OS boundary");
        if (owners.Count != maximum)
        {
            Require(terminal.Code == ResultCode.CannotOpen, $"Unexpected open failure: {terminal.Error}");
            Require(terminal.Error?.Message == "unable to open database file", "Canonical CANTOPEN");
            Require(terminal.Error?.NativeError is 23 or 24, "Actual ENFILE/EMFILE required");
        }
        Require(vfs.OpenFiles == 0, "Exhaustion leaked a handle");
        Require(EngineInfo.Shutdown() == ResultCode.Ok, "Exhaustion leaked a connection");
        using (var reopened = Database.Open(path, options))
        {
            Require(reopened.Query("SELECT count(*) FROM sqlite_schema")[0][0].Integer == 0, "Reopened catalog");
            Require(reopened.Query("PRAGMA integrity_check")[0][0].GetText() == "ok", "Reopened integrity");
        }
        Require(vfs.OpenFiles == 0 && EngineInfo.Shutdown() == ResultCode.Ok, "Final cleanup");
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            mode = modeName, maximum, opened = owners.Count, reachedOsLimit = owners.Count < maximum,
            code = (int)terminal.Code, nativeError = terminal.Error?.NativeError ?? 0,
            handlesAtLimit, handlesAfterClose = vfs.OpenFiles, emptyReadOnlyCode = (int)empty.Code,
            reopenedCatalogRows = 0, integrity = "ok", shutdown = "Ok"
        }));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
