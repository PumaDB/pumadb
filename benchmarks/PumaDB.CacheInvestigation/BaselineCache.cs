// Exact source copy for the investigation; only the namespace differs.
using PumaDB.Memory;

namespace PumaDB.CacheInvestigation.Baseline;

/// <summary>A read-only view pinned until disposal. Never retain its memory after disposal.</summary>
public sealed class PageReadLease : IDisposable
{
    private PageLease? _lease;
    internal PageReadLease(PageLease lease) => _lease = lease;
    public uint PageNumber => (_lease ?? throw new ObjectDisposedException(nameof(PageReadLease))).PageNumber;
    public ReadOnlyMemory<byte> Memory => (_lease ?? throw new ObjectDisposedException(nameof(PageReadLease))).Memory;
    public ReadOnlySpan<byte> Span => Memory.Span;
    public void Dispose() => Interlocked.Exchange(ref _lease, null)?.Dispose();
}

internal sealed class PageCache(int pageSize, int capacity) : IDisposable
{
    private sealed class Entry(uint page, BufferLease buffer)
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

    internal PageReadLease Get(uint page, Action<uint, Memory<byte>> load)
    {
        if (!_pages.TryGetValue(page, out Entry? entry))
        {
            while (_budget.UsedBytes + pageSize > _budget.MaximumBytes)
            {
                var victim = _lru.Last;
                while (victim is not null && victim.Value.Pins != 0) victim = victim.Previous;
                if (victim is null) break; // BufferLease supplies the budget error.
                Retire(victim.Value);
            }
            var buffer = BufferLease.Rent(pageSize, _budget);
            try { load(page, buffer.Memory); }
            catch { buffer.Dispose(); throw; }
            entry = new Entry(page, buffer);
            entry.Node = _lru.AddFirst(entry); _pages.Add(page, entry);
        }
        else { _lru.Remove(entry.Node!); _lru.AddFirst(entry.Node!); }
        entry.Pins++;
        return new(new PageLease(page, entry.Buffer.Memory, () => Release(entry)));
    }

    private static void Release(Entry entry)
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
