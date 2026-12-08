using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private readonly Dictionary<string, StorageFixtureVfs> _storageVfs = [];
    private StorageFixtureVfs? _defaultStorageVfs;
    private StorageFixtureVfs? _deviceStorageVfs;

    private void StorageSyncCount(JsonElement request)
    {
        var tracker = _ioReadTracker ??= new(PlatformVfs.Default);
        bool full = request.GetProperty("full").GetBoolean();
        if (request.TryGetProperty("value", out var value))
        {
            if (full) tracker.FullSyncCount = value.GetInt64();
            else tracker.SyncCount = value.GetInt64();
        }
        Send(new { kind = "result", code = 0, count = full ? tracker.FullSyncCount : tracker.SyncCount });
    }

    private void StorageDeviceControl(JsonElement request)
    {
        int sectorSize = request.GetProperty("sectorSize").GetInt32();
        if (sectorSize is < 128 or > 65536 || (sectorSize & (sectorSize - 1)) != 0)
            throw new InvalidDataException("Invalid simulated sector size");
        IVfs inner = request.TryGetProperty("resourceFaults", out var faultMode) && faultMode.GetBoolean()
            ? _ftsFaultVfs ??= new(PlatformVfs.Default) : PlatformVfs.Default;
        if (request.TryGetProperty("observeIo", out var observeIo) && observeIo.GetBoolean())
            inner = _ioReadTracker ??= new(PlatformVfs.Default);
        _deviceStorageVfs = new StorageFixtureVfs(inner, (_, _) => "") { SectorSize = sectorSize };
        Send(new { kind = "result", code = 0 });
    }

    private void StorageVfsControl(JsonElement request)
    {
        string name = request.GetProperty("name").GetString()!;
        switch (request.GetProperty("method").GetString())
        {
            case "create":
                IVfs inner = request.TryGetProperty("resourceFaults", out var faultMode) && faultMode.GetBoolean()
                    ? _ftsFaultVfs ??= new(PlatformVfs.Default) : _ioReadTracker ??= new(PlatformVfs.Default);
                var fixture = new StorageFixtureVfs(inner, (script, arguments) =>
                {
                    var reply = Callback(new { kind = "function", callback = script, args = arguments.Select(Cell.From).ToArray() });
                    if (reply.TryGetProperty("error", out var error)) throw new InvalidDataException(error.GetString());
                    return TclValue(JsonSerializer.Deserialize<Cell>(reply.GetProperty("value"), _json)!).GetText();
                })
                {
                    NoSharedMemory = request.TryGetProperty("noShm", out var noShm) && noShm.GetBoolean(),
                    ObserveMainLocks = request.TryGetProperty("observeMainLocks", out var locks) && locks.GetBoolean()
                };
                _storageVfs[name] = fixture;
                if (request.GetProperty("default").GetBoolean()) _defaultStorageVfs = fixture;
                break;
            case "script": _storageVfs[name].Script = request.GetProperty("value").GetString()!; break;
            case "sectorsize":
                int sector = request.GetProperty("value").GetInt32();
                if (sector is < 16 or > 262144 || (sector & (sector - 1)) != 0)
                    throw new InvalidDataException("Invalid storage fixture sector size");
                _storageVfs[name].SectorSize = sector;
                break;
            case "sequential":
                _storageVfs[name].SequentialWrites = request.GetProperty("value").GetBoolean();
                break;
            case "filter":
                _storageVfs[name].Filter = request.GetProperty("value").EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.Ordinal);
                break;
            case "shm":
                _ = _storageVfs[name];
                string path = Path.GetFullPath(request.GetProperty("path").GetString()!, _root);
                if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new InvalidDataException("Shared-memory fixture escapes its owned directory");
                using (var file = PlatformVfs.Default.Open(path + "-shm", false, false))
                {
                    int size = checked((int)file.Length);
                    if (size is <= 0 or > 32 * 1024 * 1024) throw new InvalidDataException("Invalid fixture shared-memory size");
                    using var mapping = file.Map(0, size, true);
                    if (request.TryGetProperty("hex", out var value) && value.ValueKind != JsonValueKind.Null)
                    {
                        byte[] bytes = Convert.FromHexString(value.GetString()!);
                        if (bytes.Length != size) throw new InvalidDataException("Shared-memory mutation changed its extent");
                        bytes.CopyTo(mapping.Bytes);
                        mapping.Barrier();
                    }
                    Send(new { kind = "result", code = 0, hex = Convert.ToHexString(mapping.Bytes) });
                }
                return;
            case "delete":
                if (ReferenceEquals(_defaultStorageVfs, _storageVfs[name])) _defaultStorageVfs = null;
                _storageVfs.Remove(name);
                break;
            default: throw new InvalidDataException("Unmapped storage VFS control");
        }
        Send(new { kind = "result", code = 0 });
    }

    // test_vfs.c callbacks observe real managed operations, including failed
    // lock attempts and errors returned by the Tcl callback. No native file or
    // shadow connection substitutes for the managed database under test.
    private sealed class StorageFixtureVfs(IVfs inner, Func<string, object?[], string> callback) : IVfs
    {
        internal string Script = "";
        internal int? SectorSize;
        internal bool NoSharedMemory;
        internal bool ObserveMainLocks;
        internal bool? SequentialWrites;
        internal HashSet<string>? Filter;
        internal void RecoveryHeaderPartial(string path) => _ = Observe("xShmBarrier", path, "recovery-publication");
        private string Observe(string method, params object?[] arguments)
        {
            if (Script.Length == 0 || Filter is not null && !Filter.Contains(method)) return "";
            return callback(Script, [method, .. arguments]);
        }
        private static int Code(string result) => result switch
        {
            "SQLITE_OK" => 0, "SQLITE_IOERR" => 10, "SQLITE_FULL" => 13,
            "SQLITE_CANTOPEN" => 14, "SQLITE_NOMEM" => 7, "SQLITE_LOCKED" => 6,
            "SQLITE_BUSY" => 5, "SQLITE_READONLY" => 8, "SQLITE_READONLY_CANTINIT" => 1288,
            "SQLITE_NOTFOUND" => 12, "SQLITE_OMIT" => -1, _ => 0
        };
        private static void Check(string result)
        {
            int code = Code(result);
            if (code != 0) throw new VfsException(code, 0, EngineInfo.ErrorString((ResultCode)code));
        }
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
            => OpenCore(path, null, readOnly, create);
        public IVfsFile OpenRelated(string path, string databasePath, bool readOnly = false, bool create = true)
            => OpenCore(path, databasePath, readOnly, create);
        private IVfsFile OpenCore(string path, string? databasePath, bool readOnly, bool create)
        {
            string id = Observe("xOpen", Path.GetFullPath(path), "");
            Check(id);
            var file = databasePath is null ? inner.Open(path, readOnly, create)
                : inner.OpenRelated(path, databasePath, readOnly, create);
            return new File(this, file, id.Length == 0 || id == "SQLITE_OK" ? "anon" : id);
        }
        public bool Exists(string path) { Check(Observe("xAccess", Path.GetFullPath(path), "exists")); return inner.Exists(path); }
        public void Delete(string path) { Check(Observe("xDelete", Path.GetFullPath(path), 0L)); inner.Delete(path); }
        public void SyncDirectory(string path) => inner.SyncDirectory(path);
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public DateTimeOffset UtcNow => inner.UtcNow;
        public VfsCapabilities Capabilities
        {
            get
            {
                var capabilities = NoSharedMemory ? inner.Capabilities & ~VfsCapabilities.SharedMemory : inner.Capabilities;
                return SequentialWrites switch
                {
                    true => capabilities | VfsCapabilities.SequentialWrites,
                    false => capabilities & ~VfsCapabilities.SequentialWrites,
                    null => capabilities
                };
            }
        }

        private sealed class File(StorageFixtureVfs owner, IVfsFile inner, string id) : IVfsFile
        {
            private readonly Dictionary<(long Offset, long Length), bool> _locks = [];
            private bool _disposed;
            private bool _shmOpened;
            public string Path => inner.Path;
            public bool HasMoved => inner.HasMoved;
            public long Length => inner.Length;
            public int SectorSize => owner.SectorSize ?? inner.SectorSize;
            private bool Shm => Path.EndsWith("-shm", StringComparison.Ordinal);
            public int Read(long offset, Span<byte> destination)
            { Check(owner.Observe("xRead", Path, id)); return inner.Read(offset, destination); }
            public void Write(long offset, ReadOnlySpan<byte> source)
            {
                string result = owner.Observe("xWrite", Path, id, offset, (long)source.Length);
                if (result == "SQLITE_OMIT") return;
                Check(result); inner.Write(offset, source);
            }
            public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
            {
                string result = owner.Observe("xWrite", Path, id, offset, (long)first.Length + second.Length);
                if (result == "SQLITE_OMIT") return;
                Check(result); inner.WriteGathered(offset, first, second);
            }
            public void Truncate(long length) { Check(owner.Observe("xTruncate", Path, id)); inner.Truncate(length); }
            public void ResetSharedMemory() { Check(owner.Observe("xTruncate", Path, id)); inner.ResetSharedMemory(); }
            public void Sync(bool fullSync = false)
            { Check(owner.Observe("xSync", Path, id, fullSync ? "full" : "normal")); inner.Sync(fullSync); }
            public bool TryLock(long offset, long length, bool exclusive)
            {
                if (!Shm && owner.ObserveMainLocks)
                    Check(owner.Observe("xLock", Path, id, offset, length, exclusive ? "exclusive" : "shared"));
                if (Shm && offset is >= 120 and < 128)
                {
                    string result = owner.Observe("xShmLock", Path[..^4], id,
                        $"{offset - 120} {length} lock {(exclusive ? "exclusive" : "shared")}");
                    if (result == "SQLITE_BUSY") return false;
                    Check(result);
                }
                bool locked = inner.TryLock(offset, length, exclusive);
                if (locked) _locks[(offset, length)] = exclusive;
                return locked;
            }
            public bool TryLockDatabaseShared()
            {
                if (owner.ObserveMainLocks) Check(owner.Observe("xLock", Path, id, "database-shared"));
                return inner.TryLockDatabaseShared();
            }
            public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
            public VfsLockKind? QueryExternalLock(long offset, long length) => inner.QueryExternalLock(offset, length);
            public void Unlock(long offset, long length)
            {
                if (!Shm && owner.ObserveMainLocks) Check(owner.Observe("xUnlock", Path, id, offset, length));
                if (Shm && offset is >= 120 and < 128)
                    Check(owner.Observe("xShmLock", Path[..^4], id,
                        $"{offset - 120} {length} unlock {(_locks.GetValueOrDefault((offset, length)) ? "exclusive" : "shared")}"));
                inner.Unlock(offset, length);
                _locks.Remove((offset, length));
            }
            public IVfsMapping Map(long offset, int length, bool writable)
            {
                if (!Shm) return inner.Map(offset, length, writable);
                if (owner.NoSharedMemory) throw new VfsException((int)ResultCode.CannotOpen, 0, "unable to open database file");
                if (!_shmOpened) { Check(owner.Observe("xShmOpen", Path[..^4], id)); _shmOpened = true; }
                Check(owner.Observe("xShmMap", Path[..^4], id, offset / 32768, (long)length));
                return inner.Map(offset, length, writable);
            }
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                try { _ = owner.Observe("xClose", Path, id); }
                finally { inner.Dispose(); }
            }
        }

    }
}
