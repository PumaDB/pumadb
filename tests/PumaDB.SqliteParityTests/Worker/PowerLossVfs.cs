using PumaDB.Platform;

namespace PumaDB.SqliteParity;

// Test-only translation of test6.c's global write-list. A process kill alone
// cannot model unsynced writes reaching disk out of order or tearing sectors.
internal sealed class PowerLossVfs(IVfs inner, int seed, Action<PowerLossVfs.CrashReceipt> onCrash) : IVfs
{
    private static readonly long ProcessStarted = ReadProcessStartTime();

    private static long ReadProcessStartTime()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime().Ticks;
    }

    [Flags]
    internal enum Device { None = 0, Atomic = 1, Sequential = 2, SafeAppend = 4 }
    internal sealed record CrashAction(string Path, long Offset, int Bytes, string Action);
    internal sealed record CrashReceipt(int Seed, int SectorSize, Device Characteristics, int MatchingSyncs,
        int PendingEntries, int Written, int Omitted, int Torn, CrashAction[] Actions)
    {
        public int ProcessId => Environment.ProcessId;
        public long ProcessStartTimeUtcTicks => ProcessStarted;
    }
    private sealed record Pending(File Owner, long Offset, byte[]? Bytes);
    private readonly List<Pending> _pending = [];
    private readonly Random _random = new(seed);
    private int _sectorSize = 4096, _delay, _matchingSyncs;
    private string _crashFile = "";
    private Device _device;
    internal int PendingCount => _pending.Count;
    internal object CompletedReceipt() => new { Seed = seed, SectorSize = _sectorSize, Characteristics = _device,
        MatchingSyncs = _matchingSyncs, PendingEntries = _pending.Count, Completed = true, ProcessId = Environment.ProcessId,
        ProcessStartTimeUtcTicks = ProcessStarted };
    public VfsCapabilities Capabilities => inner.Capabilities & ~VfsCapabilities.MemoryMapping;
    public DateTimeOffset UtcNow => inner.UtcNow;
    public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
    public bool Exists(string path) => inner.Exists(path);
    public void Delete(string path) => inner.Delete(path);
    public void SyncDirectory(string path) => inner.SyncDirectory(path);
    public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        => Wrap(inner.Open(path, readOnly, create));
    public IVfsFile OpenRelated(string path, string databasePath, bool readOnly = false, bool create = true)
        => Wrap(inner.OpenRelated(path, databasePath, readOnly, create));

    private IVfsFile Wrap(IVfsFile file)
    {
        // test6.c passes WAL-index mappings/locks straight through to the OS.
        if (file.Path.EndsWith("-shm", StringComparison.Ordinal)) return file;
        try { return new File(this, file); }
        catch { file.Dispose(); throw; }
    }

    internal void Configure(int sectorSize, Device device, int delay, string crashFile)
    {
        if (sectorSize is < 512 or > 65536 || (sectorSize & (sectorSize - 1)) != 0 || delay < 0 ||
            (device & ~(Device.Atomic | Device.Sequential | Device.SafeAppend)) != 0)
            throw new InvalidDataException("Unreviewed power-loss configuration");
        _sectorSize = sectorSize; _device = device; _delay = delay; _crashFile = crashFile;
    }

    private void Sync(File file)
    {
        bool matches = _crashFile.EndsWith('*')
            ? file.Path.StartsWith(_crashFile[..^1], StringComparison.Ordinal)
            : file.Path == _crashFile;
        if (matches)
        {
            _matchingSyncs++;
            if (--_delay == 0) CrashNow();
        }
        Flush(file);
    }

    private static void Write(Pending item)
    {
        if (item.Bytes is null) item.Owner.Real.Truncate(item.Offset);
        else item.Owner.Real.Write(item.Offset, item.Bytes);
    }

    private void Flush(File file)
    {
        int final = _pending.FindLastIndex(item => ReferenceEquals(item.Owner, file));
        if (final < 0 && _device.HasFlag(Device.Sequential)) final = _pending.Count - 1;
        for (int index = 0; index <= final;)
        {
            var item = _pending[index];
            if (ReferenceEquals(item.Owner, file) || _device.HasFlag(Device.Sequential))
            {
                Write(item);
                _pending.RemoveAt(index);
                final--;
            }
            else index++;
        }
        // Like cfSync/cfClose, this flushes the simulator's buffered writes.
        // The underlying host remains running during simulated power failure.
    }

    internal void CrashNow()
    {
        onCrash(ApplyCrash());
        throw new InvalidOperationException("A power-loss process must not resume after its crash callback");
    }

    internal CrashReceipt ApplyCrash()
    {
        int total = _pending.Count;
        int final = total - 1;
        if (total > 0 && (_device & (Device.Sequential | Device.SafeAppend)) != 0)
            final = _random.Next(total);
        int written = 0, omitted = 0, torn = 0;
        List<CrashAction> actions = [];
        for (int index = 0; index < total; index++)
        {
            var item = _pending[index];
            int random = _random.Next(256);
            if (_device.HasFlag(Device.Atomic) || item.Bytes is null) random &= 1;
            if (_device.HasFlag(Device.Sequential) && index != final) random = 0;
            if (_device.HasFlag(Device.SafeAppend) && item.Bytes is not null && item.Owner.Real.Length == item.Offset) random = 0;
            string action;
            if (index > final || (random & 6) != 6 && (random & 1) != 0)
            {
                action = "omit"; omitted++;
            }
            else if ((random & 6) == 6)
            {
                action = "tear"; torn++;
                byte[] garbage = new byte[_sectorSize];
                long first = item.Offset / _sectorSize;
                long last = (item.Offset + item.Bytes!.Length - 1) / _sectorSize;
                for (long sector = first; sector <= last; sector++)
                {
                    _random.NextBytes(garbage);
                    item.Owner.Real.Write(sector * _sectorSize, garbage);
                }
            }
            else
            {
                action = "write"; written++;
                Write(item);
            }
            actions.Add(new(item.Owner.Path, item.Offset, item.Bytes?.Length ?? 0, action));
        }
        _pending.Clear();
        return new(seed, _sectorSize, _device, _matchingSyncs, total, written, omitted, torn, actions.ToArray());
    }

    private sealed class File : IVfsFile
    {
        private readonly PowerLossVfs _owner;
        private byte[] _data;
        private int _length;
        private bool _disposed;
        internal IVfsFile Real { get; }
        internal File(PowerLossVfs owner, IVfsFile real)
        {
            _owner = owner; Real = real;
            _length = checked((int)real.Length);
            _data = new byte[checked(_length + 4096)];
            if (real.Read(0, _data.AsSpan(0, _length)) != _length)
                throw new IOException("Short read opening the power-loss fixture");
        }
        public string Path => Real.Path;
        public bool HasMoved => Real.HasMoved;
        public int SectorSize => _owner._sectorSize;
        public long Length => _length;
        public int Read(long offset, Span<byte> destination)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            int count = (int)Math.Clamp(_length - offset, 0, destination.Length);
            if (count > 0) _data.AsSpan((int)offset, count).CopyTo(destination);
            destination[count..].Clear();
            return count;
        }
        public void Write(long offset, ReadOnlySpan<byte> source)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset);
            int end = checked((int)(offset + source.Length));
            if (end > 256 * 1024 * 1024) throw new InvalidDataException("Power-loss fixture exceeds its 256 MiB file budget");
            if (end > _data.Length) Array.Resize(ref _data, Math.Max(end, checked(_data.Length * 2 + 4096)));
            source.CopyTo(_data.AsSpan((int)offset));
            _length = Math.Max(_length, end);
            if (source.Length > 0) _owner._pending.Add(new(this, offset, source.ToArray()));
        }
        public void Truncate(long length)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(length);
            _length = (int)Math.Min(_length, length);
            _owner._pending.Add(new(this, length, null));
        }
        public void Sync(bool fullSync = false) => _owner.Sync(this);
        public bool TryLock(long offset, long length, bool exclusive) => Real.TryLock(offset, length, exclusive);
        public bool TryLockDatabaseShared() => Real.TryLockDatabaseShared();
        public VfsLockKind QueryLock(long offset, long length) => Real.QueryLock(offset, length);
        public VfsLockKind? QueryExternalLock(long offset, long length) => Real.QueryExternalLock(offset, length);
        public void Unlock(long offset, long length) => Real.Unlock(offset, length);
        public IVfsMapping Map(long offset, int length, bool writable)
            => throw new NotSupportedException("Database mmap would bypass the pending power-loss write list");
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _owner.Flush(this); }
            finally { Real.Dispose(); }
        }
    }
}
