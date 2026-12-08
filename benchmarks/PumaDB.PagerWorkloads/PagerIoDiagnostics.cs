using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using PumaDB.Platform;
using PumaDB.Storage;

// Separate from all qualification timings. Both optional IVfsFile fast paths
// are forwarded so the counter does not replace gathered writes or shared locks.
internal static class PagerIoDiagnostics
{
    internal static void Run(string fixture, uint[] roots, string output)
    {
        var rows = new List<object>();
        string directory = Path.Combine(Path.GetTempPath(), "puma-pager-phases-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach (Durability mode in new[] { Durability.Normal, Durability.Full })
            foreach (var job in new (string Name, int Pages, int Count, bool Header)[] { ("growing_wal_300_commits", 1, 300, false),
                ("growing_wal_3000_commits", 1, 3000, false), ("batch_16_pages", 16, 64, false),
                ("page1_transaction_commits", 1, 300, true) })
            {
                string path = Path.Combine(directory, "counts.db");
                File.Copy(fixture, path, true);
                var counter = new CounterVfs(PlatformVfs.Default);
                Dictionary<string, long> foreground, checkpoint;
                long walBytes;
                using (var pager = PagePager.Open(path, Options(mode), counter))
                {
                    Warm(pager); counter.Counts.Clear();
                    Perform(pager, false, out _, out _);
                    foreground = new(counter.Counts); walBytes = new FileInfo(path + "-wal").Length;
                    Verify(pager); counter.Counts.Clear();
                    if (pager.Checkpoint(CheckpointMode.Truncate).Code != PumaDB.Core.ResultCode.Ok) throw new Exception("Checkpoint failed.");
                    checkpoint = new(counter.Counts);
                }
                Delete(path);
                path = Path.Combine(directory, "phases.db"); File.Copy(fixture, path, true);
                long[] allocated; double[] milliseconds;
                using (var pager = PagePager.Open(path, Options(mode)))
                { Warm(pager); Perform(pager, true, out allocated, out milliseconds); Verify(pager); }
                Delete(path);
                rows.Add(new { workload = job.Name, durability = mode.ToString(), operations = job.Count,
                    pagesPerCommit = job.Pages, walBytes, foreground, checkpoint,
                    phases = new[] { "beginWrite", "readCopyDispose", "writePage", "commit" }
                        .Select((phase, i) => new { phase, allocatedBytes = allocated[i], milliseconds = milliseconds[i] }).ToArray() });

                uint Page(int j) => job.Header ? 1U : roots[j];
                int Offset() => job.Header ? 60 : 100;
                void Warm(PagePager pager)
                { for (int j = 0; j < job.Pages; j++) using (pager.ReadPage(Page(j))) { } pager.Rollback(); }
                void Verify(PagePager pager)
                {
                    for (int j = 0; j < job.Pages; j++)
                    {
                        using var page = pager.ReadPage(Page(j));
                        if (BinaryPrimitives.ReadUInt32BigEndian(page.Span[Offset()..]) != job.Count)
                            throw new Exception("Pager phase final value mismatch.");
                    }
                    pager.Rollback();
                }
                void Perform(PagePager pager, bool measure, out long[] allocations, out double[] times)
                {
                    long[] bytes = new long[4], ticks = new long[4];
                    byte[] buffer = new byte[pager.PageSize];
                    for (uint i = 1; i <= job.Count; i++)
                    {
                        long start = measure ? Stopwatch.GetTimestamp() : 0;
                        long before = measure ? GC.GetAllocatedBytesForCurrentThread() : 0;
                        pager.BeginWrite(); End(0);
                        for (int j = 0; j < job.Pages; j++)
                        {
                            Start(); using (var page = pager.ReadPage(Page(j))) page.Span.CopyTo(buffer); End(1);
                            BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(Offset()), i);
                            Start(); pager.WritePage(Page(j), buffer); End(2);
                        }
                        Start(); pager.Commit(); End(3);
                        void Start() { if (measure) { start = Stopwatch.GetTimestamp(); before = GC.GetAllocatedBytesForCurrentThread(); } }
                        void End(int phase)
                        {
                            if (!measure) return;
                            bytes[phase] += GC.GetAllocatedBytesForCurrentThread() - before;
                            ticks[phase] += Stopwatch.GetTimestamp() - start;
                        }
                    }
                    allocations = bytes; times = ticks.Select(t => t * 1000.0 / Stopwatch.Frequency).ToArray();
                }
            }
            File.WriteAllText(output, JsonSerializer.Serialize(new
            {
                kind = "managed-pager-io-and-phase-diagnostic", measuredAtUtc = DateTimeOffset.UtcNow,
                engineSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(PagePager).Assembly.Location))),
                harnessSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(typeof(PagerIoDiagnostics).Assembly.Location))),
                fixtureSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(fixture))),
                caveat = "VFS API call/byte counts, not kernel syscall counts or native I/O measurements. Phase clocks and allocation counters run separately from the counting VFS and include instrumentation overhead. Not qualification timing. The counter forwards the disk VFS's PSOW policy; use the paired matrix for native-default and PSOW=0 comparisons.",
                measurements = rows
            }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
        }
        finally { Directory.Delete(directory, true); }
    }
    private static PagerOptions Options(Durability mode) => new()
    { Durability = mode, CachePages = 128, AutoCheckpointPages = 0, CheckpointOnClose = false };
    private static void Delete(string path)
    { foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(path + suffix); }

    private sealed class CounterVfs(IVfs inner) : IVfs
    {
        internal readonly Dictionary<string, long> Counts = [];
        internal void Add(string key, long amount = 1) => Counts[key] = Counts.GetValueOrDefault(key) + amount;
        public VfsCapabilities Capabilities => inner.Capabilities;
        public DateTimeOffset UtcNow => inner.UtcNow;
        public IVfsFile Open(string path, bool readOnly = false, bool create = true)
        { Add("Open"); return new File(this, inner.Open(path, readOnly, create)); }
        public bool Exists(string path) { Add("Exists"); return inner.Exists(path); }
        public void Delete(string path) { Add("Delete"); inner.Delete(path); }
        public void SyncDirectory(string path) { Add("DirectorySync"); inner.SyncDirectory(path); }
        public void FillRandom(Span<byte> bytes) => inner.FillRandom(bytes);
        private sealed class File(CounterVfs owner, IVfsFile inner) : IVfsFile
        {
            private readonly string _kind = inner.Path.EndsWith("-wal") ? "WAL" : inner.Path.EndsWith("-shm") ? "SHM" : inner.Path.Contains("puma-undo") ? "Undo" : "DB";
            private void Add(string key, long amount = 1) => owner.Add(_kind + "." + key, amount);
            public string Path => inner.Path;
            public int SectorSize => inner.SectorSize;
            public bool PowerSafeOverwrite => inner.PowerSafeOverwrite;
            public bool HasMoved { get { Add("Identity"); return inner.HasMoved; } }
            public long Length { get { Add("FileSize"); return inner.Length; } }
            public int Read(long offset, Span<byte> bytes)
            { Add("Read"); Add("ReadBytes", bytes.Length); return inner.Read(offset, bytes); }
            public void Write(long offset, ReadOnlySpan<byte> bytes)
            { Add("Write"); Add("WriteBytes", bytes.Length); inner.Write(offset, bytes); }
            public void WriteGathered(long offset, ReadOnlySpan<byte> first, ReadOnlySpan<byte> second)
            { Add("WriteGathered"); Add("WriteBytes", first.Length + second.Length); inner.WriteGathered(offset, first, second); }
            public void Truncate(long length) { Add("Truncate"); inner.Truncate(length); }
            public void Sync(bool fullSync = false) { Add(fullSync ? "FullSync" : "Sync"); inner.Sync(fullSync); }
            public bool TryLock(long offset, long length, bool exclusive)
            { Add("TryLock"); return inner.TryLock(offset, length, exclusive); }
            public bool TryLockDatabaseShared() { Add("TryLockDatabaseShared"); return inner.TryLockDatabaseShared(); }
            public VfsLockKind QueryLock(long offset, long length) { Add("QueryLock"); return inner.QueryLock(offset, length); }
            public void Unlock(long offset, long length) { Add("Unlock"); inner.Unlock(offset, length); }
            public IVfsMapping Map(long offset, int length, bool writable) { Add("Map"); return inner.Map(offset, length, writable); }
            public void Dispose() => inner.Dispose();
        }
    }
}
