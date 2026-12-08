using System.Buffers;
using System.Runtime.InteropServices;

namespace PumaDB.Platform;

public enum VfsOperationKind { Open, Read, Write, Truncate, Sync, DirectorySync, Delete, Lock, Map }
public enum VfsFaultKind { Error, ShortRead, TornWrite, DropWrite, DeferWrite, TornSync }

/// <summary>One matching operation consumes the fault after Skip matching operations.</summary>
public sealed record VfsFault(VfsOperationKind Operation, VfsFaultKind Kind = VfsFaultKind.Error,
    int ByteCount = 0, int ResultCode = 10, int NativeError = 0, int Skip = 0, bool After = false,
    string? Path = null);

public readonly record struct VfsOperation(long Number, VfsOperationKind Kind, string Path, long Offset, int Length, bool FullSync = false);

/// <summary>
/// Deterministic storage model. Sync persists file data; SyncDirectory persists names/deletions.
/// Crash discards unsynchronized data and mappings and invalidates every outstanding handle.
/// Arbitrary unsynchronized persistence is modeled explicitly by PersistPendingWrites.
/// </summary>
public sealed class MemoryVfs : IVfs
{
    private readonly object _gate = new();
    private Dictionary<string, Node> _files = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Node> _durableNames = new(StringComparer.Ordinal);
    private readonly List<(Node Node, long Offset, byte[] Bytes, long? Truncate)> _pending = [];
    private readonly List<(Node Node, long Offset, byte[] Bytes)> _deferred = [];
    private readonly List<VfsFault> _faults = [];
    private readonly List<VfsOperation> _operations = [];
    private long _generation;
    private ulong _randomState;
    private readonly bool _ephemeral;
    private int _openFiles,_openMappings;
    private bool _releasePrivate,_released;

    public MemoryVfs(ulong seed = 1, int maximumFileBytes = 64 * 1024 * 1024)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumFileBytes);
        _randomState = seed == 0 ? 1 : seed;
        MaximumFileBytes = maximumFileBytes;
    }

    // pager.c MEMDB implies noSync. A private memory database needs the same
    // live file/locking/mapping behavior, but no simulated media, crash history
    // or operation log. Public MemoryVfs instances retain the full fault model.
    private MemoryVfs(bool ephemeral,int maximumFileBytes):this(maximumFileBytes:maximumFileBytes)=>_ephemeral=ephemeral;
    internal static MemoryVfs CreateEphemeral(int maximumFileBytes=64*1024*1024)=>new(true,maximumFileBytes);

    // A private pager owns this filesystem. Release mapped native storage when
    // that owner closes instead of leaving its memory pressure to finalization.
    // Public MemoryVfs instances retain files across independent pager closes.
    internal void ReleasePrivateStorage()
    {
        if(!_ephemeral)throw new InvalidOperationException("The filesystem is caller-owned.");
        lock(_gate)
        {
            _releasePrivate=true;TryReleasePrivateStorage();
        }
    }
    private void TryReleasePrivateStorage()
    {
        // Backup staging or another internal mapping may outlive the pager.
        // Keep those leases valid until the last file AND mapping has closed.
        if(!_releasePrivate || _released || _openFiles!=0 || _openMappings!=0)return;
        _released=true;_generation++;
        foreach(var node in _files.Values)node.ReleaseStorage();
        _files.Clear();
    }
    private void ReleaseUnlinkedPrivateNode(Node node)
    {
        if(_ephemeral && node.OpenFiles==0 && node.OpenMappings==0 && !_files.ContainsValue(node))node.ReleaseStorage();
    }

    public int MaximumFileBytes { get; }
    public VfsCapabilities Capabilities => VfsCapabilities.SharedMemory | VfsCapabilities.MemoryMapping | VfsCapabilities.FullSync;
    public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UnixEpoch;
    public long OperationCount { get { lock (_gate) return _operations.Count; } }
    public IReadOnlyList<VfsOperation> Operations { get { lock (_gate) return _operations.ToArray(); } }
    internal int PendingFaultCount { get { lock (_gate) return _faults.Count; } }

    public void EnqueueFault(VfsFault fault)
    {
        ArgumentNullException.ThrowIfNull(fault);
        ArgumentOutOfRangeException.ThrowIfNegative(fault.Skip);
        ArgumentOutOfRangeException.ThrowIfNegative(fault.ByteCount);
        lock (_gate) _faults.Add(fault);
    }

    public void ClearFaults() { lock (_gate) _faults.Clear(); }
    public void ClearOperations() { lock (_gate) _operations.Clear(); }

    // Virtual paths have no symbolic links.
    public IVfsFile OpenNoFollow(string path, bool readOnly = false, bool create = true)
        => Open(path, readOnly, create);

    public IVfsFile Open(string path, bool readOnly = false, bool create = true)
    {
        path = Normalize(path);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_released,this);
            VfsFault? fault = Begin(VfsOperationKind.Open, path);
            if (!_files.TryGetValue(path, out Node? node))
            {
                if (readOnly || !create) throw new VfsException(14, 2, $"'{path}' does not exist.");
                _files.Add(path, node = new Node(path,_ephemeral && path.EndsWith("-wal",StringComparison.Ordinal)));
            }
            End(fault);
            var file=new MemoryFile(this,node.CanonicalPath,node,readOnly,_generation);
            if(_ephemeral){_openFiles++;node.OpenFiles++;}
            return file;
        }
    }

    public bool Exists(string path) { lock (_gate) return _files.ContainsKey(Normalize(path)); }
    public void Delete(string path)
    {
        path = Normalize(path);
        lock (_gate)
        {
            VfsFault? fault = Begin(VfsOperationKind.Delete, path);
            if(_files.Remove(path,out var node))ReleaseUnlinkedPrivateNode(node);
            End(fault);
        }
    }

    /// <summary>Creates a second pathname for the same identity, for lock/alias regression tests.</summary>
    public void CreateHardLink(string existingPath, string aliasPath)
    {
        lock (_gate)
        {
            if (!_files.TryGetValue(Normalize(existingPath), out Node? node)) throw new VfsException(14, 2, "Link source does not exist.");
            _files.Add(Normalize(aliasPath), node);
        }
    }

    public void SyncDirectory(string path)
    {
        path = Normalize(path);
        if(_ephemeral)return;
        lock (_gate)
        {
            VfsFault? fault = Begin(VfsOperationKind.DirectorySync, path);
            foreach (string name in _durableNames.Keys.Where(name => DirectoryOf(name) == path).ToArray()) _durableNames.Remove(name);
            foreach ((string name, Node node) in _files)
                if (DirectoryOf(name) == path) _durableNames[name] = node;
            End(fault);
        }
    }

    public void FillRandom(Span<byte> destination)
    {
        lock (_gate)
        {
            for (int i = 0; i < destination.Length; i++)
            {
                _randomState ^= _randomState << 13;
                _randomState ^= _randomState >> 7;
                _randomState ^= _randomState << 17;
                destination[i] = (byte)_randomState;
            }
        }
    }

    /// <summary>Apply queued deferred writes in selected order, without synchronizing them.</summary>
    public void FlushDeferredWrites(bool reverse = false)
    {
        lock (_gate)
        {
            IEnumerable<(Node Node, long Offset, byte[] Bytes)> writes = reverse ? _deferred.AsEnumerable().Reverse() : _deferred;
            foreach ((Node node, long offset, byte[] bytes) in writes) ApplyWrite(node, offset, bytes);
            _deferred.Clear();
        }
    }

    /// <summary>Model write-back that reaches media before sync, including out-of-order persistence.</summary>
    public void PersistPendingWrites(int count = int.MaxValue, bool reverse = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        lock (_gate)
        {
            while (_pending.Count > 0 && count-- > 0)
            {
                int index = reverse ? _pending.Count - 1 : 0;
                (Node node, long offset, byte[] bytes, long? truncate) = _pending[index];
                _pending.RemoveAt(index);
                if (truncate.HasValue) Array.Resize(ref node.Durable, checked((int)truncate.Value));
                else
                {
                    int end = checked((int)offset + bytes.Length);
                    if (node.Durable.Length < end) Array.Resize(ref node.Durable, end);
                    bytes.CopyTo(node.Durable.AsSpan((int)offset));
                }
            }
        }
    }

    public byte[] ReadDurableBytes(string path)
    {
        lock (_gate)
            return _durableNames.TryGetValue(Normalize(path), out Node? node) ? node.Durable.ToArray() : [];
    }

    public void Crash()
    {
        lock (_gate)
        {
            _generation++;
            _pending.Clear();
            _deferred.Clear();
            _faults.Clear();
            foreach (Node node in _files.Values.Concat(_durableNames.Values).Distinct())
            {
                node.Locks.Clear();
                node.ResetToDurable();
            }
            _files = new Dictionary<string, Node>(_durableNames, StringComparer.Ordinal);
        }
    }

    private VfsFault? Begin(VfsOperationKind kind, string path, long offset = 0, int length = 0, bool fullSync = false)
    {
        if(_ephemeral)return null;
        _operations.Add(new VfsOperation(_operations.Count + 1, kind, path, offset, length, fullSync));
        for (int i = 0; i < _faults.Count; i++)
        {
            VfsFault fault = _faults[i];
            if (fault.Operation != kind || fault.Path is not null && Normalize(fault.Path) != path) continue;
            if (fault.Skip > 0) { _faults[i] = fault with { Skip = fault.Skip - 1 }; return null; }
            _faults.RemoveAt(i);
            if (fault.Kind == VfsFaultKind.Error && !fault.After) ThrowFault(fault);
            return fault;
        }
        return null;
    }

    private static void End(VfsFault? fault)
    {
        if (fault is { Kind: VfsFaultKind.Error, After: true }) ThrowFault(fault);
    }

    private static void ThrowFault(VfsFault fault) => throw new VfsException(fault.ResultCode, fault.NativeError, $"Injected {fault.Kind} failure during {fault.Operation}.");

    private void ApplyWrite(Node node, long offset, ReadOnlySpan<byte> source)
    {
        int end = CheckedEnd(offset, source.Length);
        if (source.IsEmpty) return;
        node.EnsureCapacity(end);
        if (offset > node.Length) node.Clear(node.Length,(int)offset-node.Length);
        node.Write((int)offset,source);
        node.Length = Math.Max(node.Length, end);
        if(!_ephemeral)_pending.Add((node, offset, source.ToArray(), null));
    }

    private int CheckedEnd(long offset, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        long end = checked(offset + length);
        if (end > MaximumFileBytes) throw new VfsException(13, 28, "The configured memory VFS storage budget is exhausted.");
        return (int)end;
    }

    private static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (path.Contains('\0')) throw new ArgumentException("Paths cannot contain NUL.", nameof(path));
        return System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
    }
    private static string DirectoryOf(string path) => System.IO.Path.GetDirectoryName(path) ?? "/";

    private sealed class Node(string canonicalPath,bool segmented=false)
    {
        private const int ChunkSize=64*1024;
        internal readonly string CanonicalPath = canonicalPath;
        private byte[] _storage = [];
        // Native realloc can extend in place. Array.Resize always copies and
        // repeatedly enters the large-object heap as a private WAL grows.
        private List<byte[]>? _chunks=segmented?[]:null;
        internal byte[] Durable = [];
        internal int Length;
        internal int OpenFiles,OpenMappings;
        internal readonly List<FileLock> Locks = [];
        private NativeStorage? _mappingStorage;
        internal Span<byte> Storage => _mappingStorage is null ? _storage : _mappingStorage.Bytes;
        internal void EnsureCapacity(int size)
        {
            if(_chunks is not null)
            {
                int count=(int)((size+(long)ChunkSize-1)/ChunkSize);
                while(_chunks.Count<count)
                {
                    byte[] chunk=ArrayPool<byte>.Shared.Rent(ChunkSize);
                    chunk.AsSpan(0,ChunkSize).Clear();
                    try{_chunks.Add(chunk);}catch{ArrayPool<byte>.Shared.Return(chunk);throw;}
                }
                return;
            }
            if (Storage.Length >= size) return;
            if (_mappingStorage is not null) throw new VfsException(13, 28, "Memory-mapped storage budget exceeded.");
            Array.Resize(ref _storage, Math.Max(size, Math.Max(4096, _storage.Length * 2)));
        }
        internal void CopyTo(int offset,Span<byte> destination)
        {
            if(_chunks is null){Storage.Slice(offset,destination.Length).CopyTo(destination);return;}
            while(!destination.IsEmpty)
            {int at=offset%ChunkSize,n=Math.Min(ChunkSize-at,destination.Length);_chunks[offset/ChunkSize].AsSpan(at,n).CopyTo(destination);offset+=n;destination=destination[n..];}
        }
        internal void Write(int offset,ReadOnlySpan<byte> source)
        {
            if(_chunks is null){source.CopyTo(Storage[offset..]);return;}
            while(!source.IsEmpty)
            {int at=offset%ChunkSize,n=Math.Min(ChunkSize-at,source.Length);source[..n].CopyTo(_chunks[offset/ChunkSize].AsSpan(at,n));offset+=n;source=source[n..];}
        }
        internal void Clear(int offset,int length)
        {
            if(_chunks is null){Storage.Slice(offset,length).Clear();return;}
            while(length>0)
            {int at=offset%ChunkSize,n=Math.Min(ChunkSize-at,length);_chunks[offset/ChunkSize].AsSpan(at,n).Clear();offset+=n;length-=n;}
        }
        internal void MakeMappable(int capacity)
        {
            if (_mappingStorage is not null) return;
            var mapping=new NativeStorage(capacity);
            try{CopyTo(0,mapping.Bytes[..Length]);}catch{mapping.Dispose();throw;}
            _mappingStorage=mapping;_storage=[];ReleaseChunks();_chunks=null;
        }
        internal void ResetToDurable()
        {
            _mappingStorage?.Dispose();
            _mappingStorage = null;
            ReleaseChunks();_chunks=null;
            _storage = Durable.ToArray();
            Length = _storage.Length;
        }
        internal void ReleaseStorage()
        {
            _mappingStorage?.Dispose();_mappingStorage=null;
            _storage=[];ReleaseChunks();Durable=[];Length=0;Locks.Clear();
        }
        private void ReleaseChunks()
        {
            if(_chunks is null)return;
            foreach(byte[] chunk in _chunks)ArrayPool<byte>.Shared.Return(chunk);
            _chunks.Clear();
        }
    }

    private sealed unsafe class NativeStorage : SafeHandle
    {
        private readonly int _length;
        internal NativeStorage(int length) : base(0, true)
        {
            _length = length;
            SetHandle((nint)NativeMemory.AllocZeroed((nuint)length));
            if (IsInvalid) throw new VfsException(7, 12, "Unable to allocate memory mapping.");
            // SafeHandle owns the allocation but does not tell the GC its size.
            // Short-lived in-memory databases otherwise accumulate large native
            // mappings while their small managed owners do not trigger a GC.
            GC.AddMemoryPressure(length);
        }
        public override bool IsInvalid => handle == 0;
        internal Span<byte> Bytes { get { ObjectDisposedException.ThrowIf(IsClosed, this); return new Span<byte>((void*)handle, _length); } }
        protected override bool ReleaseHandle() { NativeMemory.Free((void*)handle); GC.RemoveMemoryPressure(_length); return true; }
    }

    private sealed class MemoryFile(MemoryVfs vfs, string path, Node node, bool readOnly, long generation) : IVfsFile
    {
        private bool _disposed;
        public string Path => path;
        public bool HasMoved
        {
            get
            {
                lock (vfs._gate)
                {
                    Check();
                    return !vfs._files.TryGetValue(path, out Node? current) || !ReferenceEquals(current, node);
                }
            }
        }
        public long Length { get { lock (vfs._gate) { Check(); return node.Length; } } }

        public int Read(long offset, Span<byte> destination)
        {
            lock (vfs._gate)
            {
                Check();
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                VfsFault? fault = vfs.Begin(VfsOperationKind.Read, path, offset, destination.Length);
                int count = (int)Math.Min(destination.Length, Math.Max(0, node.Length - offset));
                if (fault is { Kind: VfsFaultKind.ShortRead }) count = Math.Min(count, fault.ByteCount);
                if (count > 0) node.CopyTo((int)offset,destination[..count]);
                destination[count..].Clear();
                End(fault);
                return count;
            }
        }

        public void Write(long offset, ReadOnlySpan<byte> source)
        {
            lock (vfs._gate)
            {
                Writable();
                ArgumentOutOfRangeException.ThrowIfNegative(offset);
                if (source.IsEmpty) return;
                vfs.CheckedEnd(offset, source.Length);
                VfsFault? fault = vfs.Begin(VfsOperationKind.Write, path, offset, source.Length);
                switch (fault?.Kind)
                {
                    case VfsFaultKind.DropWrite: return;
                    case VfsFaultKind.DeferWrite: vfs._deferred.Add((node, offset, source.ToArray())); return;
                    case VfsFaultKind.TornWrite:
                        vfs.ApplyWrite(node, offset, source[..Math.Min(source.Length, fault.ByteCount)]);
                        ThrowFault(fault);
                        break;
                    default: vfs.ApplyWrite(node, offset, source); break;
                }
                End(fault);
            }
        }

        public void Truncate(long length)
        {
            lock (vfs._gate)
            {
                Writable();
                int end = vfs.CheckedEnd(length, 0);
                VfsFault? fault = vfs.Begin(VfsOperationKind.Truncate, path, length);
                node.EnsureCapacity(end);
                if (end > node.Length) node.Clear(node.Length,end-node.Length);
                else node.Clear(end,node.Length-end);
                node.Length = end;
                if(!vfs._ephemeral)vfs._pending.Add((node, 0, [], length));
                End(fault);
            }
        }

        public void Sync(bool fullSync = false)
        {
            lock (vfs._gate)
            {
                Check();
                if(vfs._ephemeral)return;
                VfsFault? fault = vfs.Begin(VfsOperationKind.Sync, path, fullSync: fullSync);
                if (fault is { Kind: VfsFaultKind.TornSync })
                {
                    int count = Math.Min(node.Length, fault.ByteCount);
                    if (node.Durable.Length < count) Array.Resize(ref node.Durable, count);
                    node.Storage[..count].CopyTo(node.Durable);
                    ThrowFault(fault);
                }
                node.Durable = node.Storage[..node.Length].ToArray();
                vfs._pending.RemoveAll(item => ReferenceEquals(item.Node, node));
                End(fault);
            }
        }

        public bool TryLock(long offset, long length, bool exclusive)
        {
            long end = FileLocks.End(offset, length);
            lock (vfs._gate)
            {
                Check();
                VfsFault? fault = vfs.Begin(VfsOperationKind.Lock, path, offset, checked((int)Math.Min(length, int.MaxValue)));
                if (FileLocks.Conflicts(node.Locks, this, offset, end, exclusive)) return false;
                FileLocks.Replace(node.Locks, this, offset, end, exclusive);
                End(fault);
                return true;
            }
        }

        public VfsLockKind QueryLock(long offset, long length)
        {
            long end = FileLocks.End(offset, length);
            lock (vfs._gate)
            {
                Check();
                VfsLockKind kind = VfsLockKind.None;
                foreach (FileLock item in node.Locks)
                {
                    if (ReferenceEquals(item.Owner, this) || item.Start >= end || offset >= item.End) continue;
                    if (item.Exclusive) return VfsLockKind.Exclusive;
                    kind = VfsLockKind.Shared;
                }
                return kind;
            }
        }

        public void Unlock(long offset, long length)
        {
            long end = FileLocks.End(offset, length);
            lock (vfs._gate) { Check(); FileLocks.Replace(node.Locks, this, offset, end, null); }
        }

        public IVfsMapping Map(long offset, int length, bool writable)
        {
            lock (vfs._gate)
            {
                Check();
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length);
                int end = vfs.CheckedEnd(offset, length);
                if (writable) Writable();
                VfsFault? fault = vfs.Begin(VfsOperationKind.Map, path, offset, length);
                if (end > node.Length)
                {
                    if (!writable) throw new VfsException(10 | (1 << 8), 0, "Read-only mapping extends past the file.");
                    Truncate(end);
                }
                node.MakeMappable(vfs.MaximumFileBytes);
                End(fault);
                var mapping=new MemoryMapping(vfs,node,checked((int)offset),length,generation);
                if(vfs._ephemeral){vfs._openMappings++;node.OpenMappings++;}
                return mapping;
            }
        }

        public void Dispose()
        {
            lock (vfs._gate)
            {
                if (_disposed) return;
                _disposed = true;
                node.Locks.RemoveAll(item => ReferenceEquals(item.Owner, this));
                if(vfs._ephemeral){vfs._openFiles--;node.OpenFiles--;vfs.ReleaseUnlinkedPrivateNode(node);vfs.TryReleasePrivateStorage();}
            }
        }

        private void Check()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (generation != vfs._generation) throw new VfsException(10, 0, "The file handle was invalidated by a simulated crash.");
        }
        private void Writable() { Check(); if (readOnly) throw new VfsException(8, 0, "File was opened read-only."); }
    }

    private sealed class MemoryMapping(MemoryVfs vfs, Node node, int offset, int length, long generation) : IVfsMapping
    {
        private bool _disposed;
        public Span<byte> Bytes
        {
            get
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (generation != vfs._generation) throw new VfsException(10, 0, "The mapping was invalidated by a simulated crash.");
                return node.Storage.Slice(offset, length);
            }
        }
        public void Barrier() { _ = Bytes; Thread.MemoryBarrier(); }
        public void Dispose()
        {
            lock(vfs._gate)
            {
                if(_disposed)return;_disposed=true;
                if(vfs._ephemeral){vfs._openMappings--;node.OpenMappings--;vfs.ReleaseUnlinkedPrivateNode(node);vfs.TryReleasePrivateStorage();}
            }
        }
    }
}
