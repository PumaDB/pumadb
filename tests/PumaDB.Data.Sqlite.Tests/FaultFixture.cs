using PumaDB.Api;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Data.Sqlite.Tests;

// Reconstructed fixture for the alternative project's missing pager fault helper.
// Faults enter through the existing managed VFS, never by replacing pager fields.
internal sealed class FaultFixture : IDisposable
{
    internal MemoryVfs Vfs { get; }
    internal SqliteConnection Connection { get; }
    internal FaultFixture(MemoryVfs? vfs = null, string path = "/provider.db", Durability durability = Durability.Normal)
    {
        Vfs = vfs ?? new MemoryVfs();
        var database = Database.Open(path, new DatabaseOptions
        {
            Vfs = Vfs, ForeignKeys = true,
            Storage = new() { PageSize = 512, CachePages = 2, AutoCheckpointPages = 0, CheckpointOnClose = false, Durability = durability }
        });
        Connection = new SqliteConnection(database, ownsDatabase: true);
    }
    public void Dispose() { Vfs.ClearFaults(); Connection.Dispose(); }
}
