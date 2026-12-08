using PumaDB.Memory;

namespace PumaDB.CacheInvestigation;

// Benchmark-only candidate. The entry still owns the pooled buffer, while each
// reference-type lease owns one pin and can be disposed exactly once.
internal sealed class CandidateLease(CandidateCache.Entry entry) : IDisposable
{
    private CandidateCache.Entry? _entry = entry;
    public ReadOnlySpan<byte> Span => (Volatile.Read(ref _entry) ?? throw new ObjectDisposedException(nameof(CandidateLease))).Buffer.Span;
    public void Dispose()
    {
        CandidateCache.Entry? entry = Interlocked.Exchange(ref _entry, null);
        if (entry is not null) CandidateCache.Release(entry);
    }
}

internal delegate TResult PageReader<TResult>(ReadOnlySpan<byte> page);

internal sealed class CandidateCache(int pageSize, int capacity) : IDisposable
{
    internal sealed class Entry(uint page, BufferLease buffer)
    {
        internal readonly uint Page = page;
        internal readonly BufferLease Buffer = buffer;
        internal int Pins;
        internal bool Retired;
        internal LinkedListNode<Entry>? Node;
    }
    private readonly Dictionary<uint, Entry> _pages = [];
    private readonly LinkedList<Entry> _lru = [];
    private readonly ResourceBudget _budget = new((long)pageSize * capacity);
    internal long UsedBytes => _budget.UsedBytes;

    internal CandidateLease Get(uint page, Action<uint, Memory<byte>> load, bool skipRedundantMru)
    {
        Entry entry = Acquire(page, load, skipRedundantMru);
        return new(entry);
    }

    // This is an internal nonescaping borrow experiment. It does not replace
    // the public lease API. The callback receives a span and the finally block
    // retains/releases the pin even when the callback throws or invalidates.
    internal TResult Borrow<TResult>(uint page, Action<uint, Memory<byte>> load, PageReader<TResult> reader)
    {
        Entry entry = Acquire(page, load, skipRedundantMru: true);
        try { return reader(entry.Buffer.Span); }
        finally { Release(entry); }
    }

    private Entry Acquire(uint page, Action<uint, Memory<byte>> load, bool skipRedundantMru)
    {
        if (!_pages.TryGetValue(page, out Entry? entry))
        {
            while (_budget.UsedBytes + pageSize > _budget.MaximumBytes)
            {
                var victim = _lru.Last;
                while (victim is not null && victim.Value.Pins != 0) victim = victim.Previous;
                if (victim is null) break;
                Retire(victim.Value);
            }
            var buffer = BufferLease.Rent(pageSize, _budget);
            try { load(page, buffer.Memory); }
            catch { buffer.Dispose(); throw; }
            entry = new Entry(page, buffer);
            entry.Node = _lru.AddFirst(entry); _pages.Add(page, entry);
        }
        else if (!skipRedundantMru || !ReferenceEquals(_lru.First, entry.Node))
        {
            _lru.Remove(entry.Node!); _lru.AddFirst(entry.Node!);
        }
        entry.Pins++;
        return entry;
    }

    internal static void Release(Entry entry)
    {
        if (Interlocked.Decrement(ref entry.Pins) == 0 && entry.Retired) entry.Buffer.Dispose();
    }
    private void Retire(Entry entry)
    {
        _pages.Remove(entry.Page); _lru.Remove(entry.Node!); entry.Retired = true;
        if (entry.Pins == 0) entry.Buffer.Dispose();
    }
    internal void Invalidate(uint page) { if (_pages.TryGetValue(page, out var entry)) Retire(entry); }
    internal void Clear() { while (_lru.First is { } first) Retire(first.Value); }
    public void Dispose() => Clear();
}
