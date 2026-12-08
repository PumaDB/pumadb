using System.Text.Json;
using PumaDB.Api;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    internal static void RunRecoveryHold(string path, string mode)
    {
        if (!Enum.TryParse<Durability>(mode, out var durability))
            throw new InvalidDataException("Invalid recovery policy");
        path = Path.GetFullPath(path);
        bool held = false;
        var vfs = new StorageFixtureVfs(PlatformVfs.Default, (script, args) =>
        {
            if (script != "hold-recovery" || (string)args[0]! != "xRead")
                throw new InvalidDataException("Unexpected recovery observer method");
            if (!held && (string)args[1]! == path + "-wal")
            {
                held = true;
                Console.WriteLine(JsonSerializer.Serialize(new { kind = "held", pid = Environment.ProcessId, path = path + "-wal" }));
                Console.Out.Flush();
                if (Console.ReadLine() != "release") throw new InvalidDataException("Recovery was not released by its owner");
            }
            return "";
        }) { Script = "hold-recovery", Filter = ["xRead"] };
        using (var db = Database.Open(path, new() { Vfs = vfs, Storage = new() { Durability = durability } }))
        {
            if (!held) throw new InvalidDataException("The original WAL recovery read was not reached");
            var rows = db.Query("SELECT * FROM t1").SelectMany(r => r).Select(v => v.Integer).ToArray();
            if (!rows.SequenceEqual(new long[] { 1, 2, 3, 4, 5, 6 }))
                throw new InvalidDataException("Recovery lost original rows");
            Console.WriteLine(JsonSerializer.Serialize(new { kind = "complete", rows }));
        }
    }
}
