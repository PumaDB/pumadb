using System.Text.Json;
using PumaDB.Api;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    internal static void RunWriteCrash(string root, int position, string mode, string sqlPath, string receipt)
    {
        if (position is < 1 or > 5000 || !Enum.TryParse<Durability>(mode, out var durability))
            throw new InvalidDataException("Invalid write-crash fixture configuration");
        root = Path.GetFullPath(root);
        sqlPath = Path.GetFullPath(sqlPath);
        receipt = Path.GetFullPath(receipt);
        if (!sqlPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !receipt.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || File.Exists(receipt))
            throw new InvalidDataException("Write-crash files must belong to the isolated fixture");
        int visited = 0;
        var vfs = new StorageFixtureVfs(PlatformVfs.Default, (script, args) =>
        {
            if (script != "write-crash" || (string)args[0]! != "xWrite")
                throw new InvalidDataException("Unexpected crash observer method");
            if (++visited == position)
            {
                File.WriteAllText(receipt, JsonSerializer.Serialize(new { pid = Environment.ProcessId,
                    position, visited, cut = true, path = (string)args[1]!, offset = (long)args[3]!, bytes = (long)args[4]! }));
                // Match test_devsym.c: stop immediately before the selected
                // real write, without running rollback or close/checkpoint.
                Environment.Exit(255);
            }
            return "";
        }) { Script = "write-crash", Filter = ["xWrite"] };
        var db = Database.Open(Path.Combine(root, "test.db"), new()
        {
            Vfs = vfs, Storage = new() { Durability = durability, AutoCheckpointPages = 0 }
        });
        db.Execute(File.ReadAllText(sqlPath));
        File.WriteAllText(receipt, JsonSerializer.Serialize(new { pid = Environment.ProcessId,
            position, visited, cut = false }));
        // A successful child also leaves its committed WAL for the parent's
        // original live-reader and reopen checks. Do not add disposal writes
        // to the workload's independently enumerated write positions.
        Environment.Exit(0);
    }
}
