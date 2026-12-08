using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Platform;
using System.Text.Json;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private FtsFaultVfs? _ftsFaultVfs;
    private int _faultAuxDataOwners;
    private Action<Database, string, FaultTokenizer>? _ftsExpressionTokenizerCreated;

    private void FtsFaultControl(JsonElement request)
    {
        var faults = (_ftsFaultVfs ??= new(PlatformVfs.Default)).Faults;
        if (request.GetProperty("method").GetString() == "start")
        {
            faults.Start(request.GetProperty("family").GetString()!, request.GetProperty("position").GetInt32(),
                request.GetProperty("persistent").GetBoolean(),
                request.TryGetProperty("nativeError", out var nativeError) ? nativeError.GetInt32() : 0);
            Send(new { kind = "result", code = 0 });
        }
        else if (request.GetProperty("method").GetString() == "status")
        {
            Send(new { kind = "result", code = 0, active = faults.Active, openFiles = _ftsFaultVfs!.OpenFiles,
                hits = faults.Hits, visited = faults.Visited });
        }
        else
        {
            faults.Stop();
            Send(new { kind = "result", code = 0, hits = faults.Hits, visited = faults.Visited, auxDataOwners = _faultAuxDataOwners });
        }
    }

    private void InstallFtsFaultTokenizers(Database database, bool five)
    {
        var faults = _ftsFaultVfs!.Faults;
        foreach (string name in five ? new[] { "unicode61", "ascii", "porter", "trigram" } : new[] { "simple", "unicode61", "porter" })
            database.RegisterFtsTokenizer(name, arguments =>
            {
                faults.Hit("tokenizer-create");
                var tokenizer = new FaultTokenizer(BuiltinFtsTokenizer.Create(name, arguments, five, database), faults);
                _ftsExpressionTokenizerCreated?.Invoke(database, name, tokenizer);
                return tokenizer;
            });
    }

    internal sealed class FaultTokenizer(FtsTokenizer inner, FtsFaultPoints faults) : FtsTokenizer
    {
        // Expression fixtures create and consume this tokenizer in one
        // synchronous call. Without an active fault schedule, retain the
        // built-in basic parser's first-token path instead of rescanning each
        // suffix. Active schedules still visit every original resource point.
        internal FtsTokenizer ExpressionTokenizer => faults.Active ? this : inner;

        public override void Tokenize(ReadOnlySpan<byte> text, FtsTokenizeContext context, FtsTokenCallback emit)
        {
            faults.Hit("tokenizer-open");
            inner.Tokenize(text, context, (token, start, end, flags) =>
            {
                faults.Hit("tokenizer-token");
                emit(token, start, end, flags);
            });
        }
        public override void Dispose() => inner.Dispose();
    }

    // Managed resource boundaries are intentionally counted independently of
    // sqlite3_malloc. They are real VFS operations and public tokenizer calls;
    // no native allocation totals or fault positions are fabricated.
    internal sealed class FtsFaultPoints
    {
        private string? _family;
        private int _remaining;
        private bool _persistent;
        private int _nativeError;
        internal int Hits { get; private set; }
        internal int Visited { get; private set; }
        internal void Start(string family, int position, bool persistent, int nativeError = 0)
        {
            if (_family is not null || position < 1 || family is not ("memory" or "io" or "full" or "shm" or "open" or "interrupt" or "temp-read" or "temp-write" or "open-io" or "write-unlock"))
                throw new InvalidDataException("Invalid managed FTS fault schedule");
            if (nativeError != 0 && (family != "shm" || nativeError < 0))
                throw new InvalidDataException("Native error fixture requires actual SHM resource failures");
            _family = family; _remaining = position; _persistent = persistent; _nativeError = nativeError; Hits = Visited = 0;
        }
        internal bool Active => _family is not null;
        internal void Stop() => _family = null;
        internal bool ShouldInterrupt()
        {
            if (_family != "interrupt") return false;
            Visited++;
            if (--_remaining > 0) return false;
            Hits++;
            return true;
        }
        internal void Hit(string operation, bool temporary = false)
        {
            string? family = _family;
            if (family is null) return;
            bool selected = family switch
            {
                "memory" => operation is "open" or "read" or "write" or "map" || operation.StartsWith("tokenizer-", StringComparison.Ordinal) || operation.StartsWith("rtree-", StringComparison.Ordinal) || operation.StartsWith("auxdata-", StringComparison.Ordinal),
                "io" => !operation.StartsWith("tokenizer-", StringComparison.Ordinal),
                "full" => operation is "write" or "truncate",
                "shm" => operation is "map" or "shm-lock",
                "open" => operation == "open",
                "open-io" => operation == "open",
                "write-unlock" => operation is "write" or "unlock",
                "temp-read" => temporary && operation == "read",
                "temp-write" => temporary && operation == "write",
                _ => false
            };
            if (!selected) return;
            Visited++;
            if (--_remaining > 0 || !_persistent && Hits != 0) return;
            Hits++;
            if (family == "memory") throw new EngineException(ResultCode.NoMemory, "out of memory");
            throw new VfsException(family == "full" ? 13 : family == "open" ? 14 : 10, _nativeError,
                family == "full" ? "database or disk is full" : family == "open" ? "unable to open database file" : "disk I/O error");
        }
        // Unlock failures belong only to the explicitly selected pager-error
        // schedule; adding them must not change earlier I/O fault populations.
        internal void Unlock() { if (_family == "write-unlock") Hit("unlock"); }
    }

    internal sealed class FtsFaultVfs(IVfs inner, FtsFaultVfs? owner = null) : IVfs
    {
        internal FtsFaultPoints Faults { get; } = owner?.Faults ?? new();
        private int _openFiles;
        internal int OpenFiles => owner?.OpenFiles ?? _openFiles;
        private void CountFile(int change) { if (owner is null) _openFiles += change; else owner.CountFile(change); }
        public VfsCapabilities Capabilities => inner.Capabilities;
        public DateTimeOffset UtcNow => inner.UtcNow;
        public void FillRandom(Span<byte> destination) => inner.FillRandom(destination);
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        {
            Faults.Hit("open");
            var file = inner.Open(path, readOnly, create);
            CountFile(1);
            return new File(file, Faults, () => CountFile(-1));
        }
        public bool Exists(string path) { Faults.Hit("access"); return inner.Exists(path); }
        public void Delete(string path) { Faults.Hit("delete"); inner.Delete(path); }
        public void SyncDirectory(string path) { Faults.Hit("sync"); inner.SyncDirectory(path); }

        private sealed class File(IVfsFile inner, FtsFaultPoints faults, Action closed) : IVfsFile
        {
            private bool _disposed;
            private readonly bool _temporary = IsTemporaryResource(inner.Path);
            private static bool IsTemporaryResource(string path)
            {
                string name = System.IO.Path.GetFileName(path);
                if (name.StartsWith("pumadb-temp-", StringComparison.Ordinal) ||
                    name.StartsWith("pumadb-sort-", StringComparison.Ordinal)) return true;
                int marker = name.LastIndexOf("-puma-undo-", StringComparison.Ordinal);
                return marker >= 0 && Guid.TryParseExact(name.AsSpan(marker + 11), "N", out _);
            }
            public string Path => inner.Path;
            public bool HasMoved => inner.HasMoved;
            public long Length { get { faults.Hit("size"); return inner.Length; } }
            public int Read(long offset, Span<byte> destination) { faults.Hit("read", _temporary); return inner.Read(offset, destination); }
            public void Write(long offset, ReadOnlySpan<byte> source) { faults.Hit("write", _temporary); inner.Write(offset, source); }
            public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
            { faults.Hit("write", _temporary); inner.WriteGathered(offset, first, second); }
            public void Truncate(long length) { faults.Hit("truncate"); inner.Truncate(length); }
            public void ResetSharedMemory() { faults.Hit("truncate"); inner.ResetSharedMemory(); }
            public void Sync(bool fullSync = false) { faults.Hit("sync"); inner.Sync(fullSync); }
            public bool TryLock(long offset, long length, bool exclusive)
            { faults.Hit(Path.EndsWith("-shm", StringComparison.Ordinal) ? "shm-lock" : "lock"); return inner.TryLock(offset, length, exclusive); }
            public bool TryLockDatabaseShared() { faults.Hit("lock"); return inner.TryLockDatabaseShared(); }
            public VfsLockKind QueryLock(long offset, long length) => inner.QueryLock(offset, length);
            public void Unlock(long offset, long length) { faults.Unlock(); inner.Unlock(offset, length); }
            public IVfsMapping Map(long offset, int length, bool writable) { faults.Hit("map"); return inner.Map(offset, length, writable); }
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                try { inner.Dispose(); }
                finally { closed(); }
            }
        }
    }
}
