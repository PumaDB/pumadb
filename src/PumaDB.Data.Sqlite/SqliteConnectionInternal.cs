using PumaDB.Data.Sqlite.Internal;
using PumaDB.Storage;
using System.Diagnostics;

namespace PumaDB.Data.Sqlite;

// A physical engine handle. Logical connections and pool entries never share a lease.
internal sealed class SqliteConnectionInternal
{
    private readonly WeakReference<SqliteConnection> _owner = new(null!);
    private readonly SqliteConnectionPoolGroup? _pool;
    private readonly long _generation;
    private bool _canPool = true;
    private bool _closed;
    internal Database Handle { get; }
    internal bool Leaked => !_closed && !_owner.TryGetTarget(out _);

    // Internal ownership seam for deterministic managed-VFS fault fixtures.
    // The adopted database follows the same close/deferred-BLOB rules.
    internal SqliteConnectionInternal(Database database) => Handle = database;

    internal SqliteConnectionInternal(SqliteConnectionStringBuilder options, SqliteConnectionPoolGroup? pool, long generation, int timeout)
    {
        _pool = pool;
        _generation = generation;
        bool uriPrivateCache = false;
        if (options.Cache == SqliteCacheMode.Shared && options.DataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                uriPrivateCache = new SqliteFilename("file:" + options.DataSource[5..]).Parameter("cache") == "private";
            }
            catch (EngineException error) { throw EngineAdapter.Translate(error); }
        }
        if (options.Cache == SqliteCacheMode.Shared && !uriPrivateCache)
            throw new NotSupportedException("PUMA_SHARED_CACHE_UNSUPPORTED: PumaDB uses private connection caches.");
        if (options.Password.Length != 0)
            throw new InvalidOperationException("PUMA_ENCRYPTION_UNSUPPORTED: the managed engine does not support encrypted databases.");
        if (!string.IsNullOrWhiteSpace(options.Vfs) && options.Vfs != "pumadb")
            throw new NotSupportedException("PUMA_NATIVE_VFS_UNSUPPORTED: use the engine's platform VFS (Vfs=pumadb or omit Vfs).");

        var filename = options.DataSource;
        var uri = filename.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
        if (uri) filename = "file:" + filename[5..];
        if (options.Mode == SqliteOpenMode.Memory)
        {
            // The engine parses URI options and validates conflicting modes itself.
            // Named shared memory remains the explicit shared-cache boundary above.
            if (!uri) filename = "file:" + filename;
            filename += filename.Contains('?') ? "&mode=memory" : "?mode=memory";
            uri = true;
        }
        var directory = AppDomain.CurrentDomain.GetData("DataDirectory") as string;
        if (!string.IsNullOrEmpty(directory) && !uri && !filename.Equals(":memory:", StringComparison.OrdinalIgnoreCase))
        {
            const string macro = "|DataDirectory|";
            if (filename.StartsWith(macro, StringComparison.InvariantCultureIgnoreCase)) filename = Path.Combine(directory, filename[macro.Length..]);
            else if (!Path.IsPathRooted(filename)) filename = Path.Combine(directory, filename);
        }
        var engineOptions = new DatabaseOptions
        {
            Uri = uri,
            // The pinned e_sqlite3 bundle enables foreign keys at compile time.
            // Keep this provider default local; direct engine consumers are unchanged.
            ForeignKeys = true,
            Storage = new DatabaseOptions().Storage with
            {
                ReadOnly = options.Mode == SqliteOpenMode.ReadOnly,
                Create = options.Mode is SqliteOpenMode.ReadWriteCreate or SqliteOpenMode.Memory
            }
        };
        var opened = Database.TryOpen(filename, engineOptions);
        if (((int)opened.Code & 255) == (int)ResultCode.Busy)
        {
            // The managed engine initializes WAL during open, earlier than native
            // sqlite3_open. Concurrent creators must receive the same timeout
            // opportunity as commands; successful opens pay no timer/allocation cost.
            long started = Stopwatch.GetTimestamp();
            while (((int)opened.Code & 255) == (int)ResultCode.Busy
                && (timeout == 0 || Stopwatch.GetElapsedTime(started).TotalSeconds < timeout))
            {
                Thread.Sleep(10);
                opened = Database.TryOpen(filename, engineOptions);
            }
        }
        if (opened.Database is null)
            throw new SqliteException($"SQLite Error {(int)opened.Code & 255}: '{opened.Error?.Message ?? EngineInfo.ErrorString(opened.Code)}'.", (int)opened.Code & 255, (int)opened.Code);
        Handle = opened.Database;
        if (pool is not null) EngineAdapter.TrackPooledHandle(Handle, this);
    }

    internal void Activate(SqliteConnection owner) => _owner.SetTarget(owner);
    internal void DoNotPool() => _canPool = false;
    internal bool Reusable => !_closed && _canPool && !Handle.IsInterrupted;
    internal bool FileIdentityMatches
    {
        get
        {
            if (!Reusable) return false;
            try
            {
                var moved = Handle.ControlFile(FileControl.HasMoved);
                return moved.Code == ResultCode.NotFound || moved.Code == ResultCode.Ok && moved.Value == 0;
            }
            catch { return false; }
        }
    }

    internal void Close()
    {
        if (_closed) return;
        if (Handle.IsInterrupted)
        {
            _canPool = false;
            _pool?.Return(this, _generation, reusable: false);
            Dispose();
            return;
        }
        try
        {
            if (_owner.TryGetTarget(out var owner)) owner.Deactivate();
            // Explicit SQL BEGIN is also rolled back; the provider transaction is
            // normally already disposed by SqliteConnection.Close().
            if (!Handle.AutoCommit) Handle.Execute("ROLLBACK");
            if (Handle.NextStatement() is not null) _canPool = false;
            // TEMP/ATTACH/PRAGMA state, including busy_timeout, survives in the
            // reference pool. Provider callback tokens and transaction hooks are
            // detached by their logical owners; no generic engine reset is needed.
        }
        catch { _canPool = false; throw; }
        finally
        {
            _owner.SetTarget(null!);
            if (_pool is null || !_pool.Return(this, _generation, Reusable)) Dispose();
        }
    }

    internal void Dispose()
    {
        if (_closed) return;
        _closed = true;
        _owner.SetTarget(null!);
        try { Handle.Dispose(); }
        catch (EngineException error) { throw EngineAdapter.Translate(error); }
        catch (PumaDB.Platform.VfsException error)
        {
            throw EngineAdapter.Translate(new EngineException((ResultCode)error.ResultCode,
                EngineInfo.ErrorString((ResultCode)error.ResultCode)));
        }
        catch (OutOfMemoryException)
        {
            throw EngineAdapter.Translate(new EngineException(ResultCode.NoMemory, "Out of memory."));
        }
    }
}
