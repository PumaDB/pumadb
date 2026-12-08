using System.Runtime.CompilerServices;
using PumaDB.Memory;

namespace PumaDB.Storage;

// A cursor may retain this reference, but must recheck it before every use.
// It holds no pin: retirement or recycling makes the reference invalid. The
// serialized engine consumes Span before another pager/cache operation.
internal readonly struct PageReference(ResidentPage entry)
{
    private readonly uint _page = entry.Page;
    private readonly ulong _version = entry.ContentVersion;
    internal bool IsCurrent => entry is not null && !entry.Retired && entry.Page == _page && entry.ContentVersion == _version;
    internal ReadOnlySpan<byte> Span => IsCurrent ? entry.Span : throw new InvalidOperationException("Page reference needs refresh.");
    // Return bytes under the same current-image proof, avoiding a second
    // IsCurrent check after a caller has already tested it. No unguarded view.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetSpan(out ReadOnlySpan<byte> bytes)
    {
        if (IsCurrent) { bytes = entry.Span; return true; }
        bytes = default; return false;
    }
    internal uint PageNumber => _page;
    internal bool HasIndexRecords => IsCurrent && entry.IndexRecordsVersion == _version;
    internal void RememberIndexRecords()
    {
        if (!IsCurrent) throw new InvalidOperationException("Page reference needs refresh.");
        entry.IndexRecordsVersion = _version;
    }
    internal bool HasBtreeLayout(uint pages, int usable) => IsCurrent && entry.LayoutVersion == _version &&
        entry.LayoutPages <= pages && entry.LayoutUsable == usable;
    internal bool HasBtreeReadLayout(uint pages, int usable) => IsCurrent && entry.ReadLayoutVersion == _version &&
        entry.LayoutPages <= pages && entry.LayoutUsable == usable;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetBtreeReadSpan(uint pages, int usable, out ReadOnlySpan<byte> bytes)
    {
        if (HasBtreeReadLayout(pages, usable)) { bytes = entry.Span; return true; }
        bytes = default; return false;
    }
    internal void RememberBtreeReadLayout(uint pages, int usable)
    {
        if (!IsCurrent) throw new InvalidOperationException("Page reference needs refresh.");
        // A read proof never upgrades to the stronger mutation proof, including
        // when a smaller database invalidates an earlier child-page bound.
        entry.LayoutVersion = 0; entry.ReadLayoutVersion = _version;
        entry.LayoutPages = pages; entry.LayoutUsable = usable;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetBtreeSpan(uint pages, int usable, bool index, out ReadOnlySpan<byte> bytes)
    {
        if (IsCurrent && entry.LayoutVersion == _version && entry.LayoutPages <= pages &&
            entry.LayoutUsable == usable && (!index || entry.IndexRecordsVersion == _version))
        { bytes = entry.Span; return true; }
        bytes = default; return false;
    }
    internal void RememberBtreeLayout(uint pages, int usable)
    {
        if (!IsCurrent) throw new InvalidOperationException("Page reference needs refresh.");
        entry.ReadLayoutVersion = entry.LayoutVersion = _version; entry.LayoutPages = pages; entry.LayoutUsable = usable;
    }

    internal void CopyValidationTo(ResidentPage target, ReadOnlySpan<byte> copied)
    {
        // Publication copies these exact private bytes into the cache. Keep
        // their initialized MemPage metadata across commit, as SQLite does.
        // A proof for another page, version, or byte range cannot transfer.
        if (!IsCurrent || entry.LayoutVersion != _version || target.Page != _page ||
            copied.Length != entry.Memory.Length ||
            !copied.Overlaps(entry.Span, out int offset) || offset != 0) return;
        target.LayoutVersion = target.ContentVersion;
        target.ReadLayoutVersion = target.ContentVersion;
        target.LayoutPages = entry.LayoutPages; target.LayoutUsable = entry.LayoutUsable;
        if (entry.IndexRecordsVersion == _version) target.IndexRecordsVersion = target.ContentVersion;
    }
}

// Validation describes one resident image, independently of who owns its
// bytes. The cache owns public read copies; UndoStore owns private writable
// images. Neither kind of internal reference owns a pin or a pooled buffer.
internal class ResidentPage(uint page, Memory<byte> memory)
{
    internal uint Page = page;
    // Retain the original bounded view. Reconstructing Memory from a separate
    // array segment on mutation/validation paths regressed short trigger writes.
    internal Memory<byte> Memory = memory;
    internal Span<byte> Span => Memory.Span;
    internal ulong ContentVersion;
    // Like SQLite's MemPage extra data, validation belongs to this version.
    internal ulong LayoutVersion;
    internal ulong ReadLayoutVersion;
    internal ulong IndexRecordsVersion;
    internal uint LayoutPages;
    internal int LayoutUsable;
    internal bool Retired;
}

/// <summary>A read-only view pinned until disposal. Never retain its memory after disposal.</summary>
public sealed class PageReadLease : IDisposable
{
    private PageCache.Entry? _entry;
    internal PageReadLease(PageCache.Entry entry) => _entry = entry;
    private PageCache.Entry Entry => Volatile.Read(ref _entry) ?? throw new ObjectDisposedException(nameof(PageReadLease));
    public uint PageNumber => Entry.Page;
    public ReadOnlyMemory<byte> Memory => Entry.Memory;
    public ReadOnlySpan<byte> Span => Entry.Span;
    // Identifies these immutable resident bytes within this pager's cache. A
    // reload, recycled entry or in-place store always receives a new version.
    internal ulong ContentVersion => Entry.ContentVersion;
    public void Dispose() => Interlocked.Exchange(ref _entry, null)?.Release();
}

internal sealed class PageCache(int pageSize, int capacity) : IDisposable
{
    internal sealed class Entry(uint page, BufferLease buffer) : ResidentPage(page, buffer.Memory)
    {
        internal readonly BufferLease Buffer = buffer;
        // A public pin protects this immutable view through retirement.
        internal int Pins;
        internal bool Stale;
        internal int Slot = -1, PreviousSlot = -1, NextSlot = -1;
        internal Entry? HashNext;

        internal void Release()
        {
            if (Interlocked.Decrement(ref Pins) == 0) DisposeRetiredBufferIfUnpinned();
        }

        internal void DisposeRetiredBufferIfUnpinned()
        {
            // A release can pause after reaching zero while the cache owner
            // acquires another pin and then retires this entry. Once retired,
            // no new pins can be acquired, so recheck the current pin count.
            if (Volatile.Read(ref Retired) && Volatile.Read(ref Pins) == 0)
            {
                // Stale cursor hints may retain this metadata object. Once no
                // public pin remains, they must not retain the returned array.
                Memory = default;
                Buffer.Dispose();
            }
        }
    }

    private Entry?[] _buckets = new Entry?[256];
    private int _count;
    private struct CacheSlot { internal Entry? Entry; internal int FreeNext; }
    private CacheSlot[] _slots = new CacheSlot[16];
    private int _slotCount, _freeSlot = -1;
    private Entry? _head;
    private Entry? _tail;
    private ulong _contentVersion;
    private readonly ResourceBudget _budget = new((long)pageSize * capacity);
    internal long UsedBytes => _budget.UsedBytes;
    internal void Resize(int pages)
    {
        _budget.SetMaximum((long)Math.Max(1,pages)*pageSize);
        Entry? entry=_tail;
        while(entry is not null && _budget.UsedBytes>_budget.MaximumBytes)
        {
            Entry? previous=entry.PreviousSlot<0?null:_slots[entry.PreviousSlot].Entry;
            if(Volatile.Read(ref entry.Pins)==0)Retire(entry);
            entry=previous;
        }
    }
    internal ulong VersionOf(uint page) => Find(page)?.ContentVersion ?? 0;
    internal PageReference RememberBtreeLayout(uint page, uint pages, int usable)
    {
        Entry? entry = _head?.Page == page ? _head : Find(page);
        if (entry is not null && !entry.Stale)
        { entry.ReadLayoutVersion = entry.LayoutVersion = entry.ContentVersion; entry.LayoutPages = pages; entry.LayoutUsable = usable; return new(entry); }
        return default;
    }

    // A successful loader must initialize the whole page. Failed loads are
    // discarded before publication, so pool contents never reach a reader.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal PageReadLease Get(uint page, Action<uint, Memory<byte>> load)
    {
        if (Find(page) is not { } entry)
            entry = LoadEntry(page, load);
        else { if (entry.Stale) Reload(entry, load); Touch(entry); }
        Interlocked.Increment(ref entry.Pins);
        return new(entry);
    }

    // The serialized cache owner consumes these bytes before the next cache
    // access. Public callers continue to acquire independent, immutable pins.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Borrow(uint page, Action<uint, Memory<byte>> load)
    {
        if (Find(page) is not { } entry) entry = LoadEntry(page, load);
        else { if (entry.Stale) Reload(entry, load); Touch(entry); }
        return entry.Span;
    }

    internal PageReference Reference(uint page, Action<uint, Memory<byte>> load)
    {
        if (Find(page) is not { } entry) entry = LoadEntry(page, load);
        else { if (entry.Stale) Reload(entry, load); Touch(entry); }
        return new(entry);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Entry LoadEntry(uint page, Action<uint, Memory<byte>> load)
    {
        Entry? entry = TryRecycle(page);
        BufferLease buffer = entry?.Buffer ?? BufferLease.Rent(pageSize, _budget, clear: false);
        try
        {
            load(page, buffer.Memory);
            entry ??= new Entry(page, buffer);
            entry.ContentVersion = ++_contentVersion; entry.Stale = false;
            Add(entry);
            return entry;
        }
        catch { buffer.Dispose(); throw; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Reload(Entry entry, Action<uint, Memory<byte>> load)
    {
        try
        {
            load(entry.Page, entry.Memory);
            entry.ContentVersion = ++_contentVersion; entry.Stale = false;
        }
        catch { Retire(entry); throw; }
    }

    // Internal callers may copy a page without allocating a public pin object.
    internal bool TryCopy(uint page, Span<byte> destination)
    {
        if (Find(page) is not { } entry || entry.Stale) return false;
        entry.Span.CopyTo(destination); Touch(entry); return true;
    }

    // Publication must not fail merely because old read leases occupy the cache budget.
    // Pinned versions are retired, never overwritten, even if the replacement cannot fit.
    internal bool Store(uint page, ReadOnlySpan<byte> data)
    {
        if (data.Length != pageSize) throw new ArgumentException("A cache page must have the configured page size.", nameof(data));
        if (TryStoreExisting(page, data)) return true;
        Entry? entry = TryRecycle(page);
        if (entry is null && _budget.UsedBytes + pageSize > _budget.MaximumBytes) return false;
        BufferLease buffer = entry?.Buffer ?? BufferLease.Rent(pageSize, _budget, clear: false);
        try
        {
            data.CopyTo(buffer.Span); entry ??= new Entry(page, buffer);
            entry.ContentVersion = ++_contentVersion; entry.Stale = false; Add(entry);
        }
        catch { buffer.Dispose(); throw; }
        return true;
    }

    internal bool TryStoreExisting(uint page, ReadOnlySpan<byte> data)
    {
        if (data.Length != pageSize) throw new ArgumentException("A cache page must have the configured page size.", nameof(data));
        if (Find(page) is not { } entry) return false;
        if (Volatile.Read(ref entry.Pins) != 0) { Retire(entry); return false; }
        data.CopyTo(entry.Span); entry.ContentVersion = ++_contentVersion; entry.Stale = false;
        Touch(entry); return true;
    }

    // Commit may retain a version already refreshed by WritePage or loaded from
    // dirty storage. The caller must invalidate/refresh every prior mutation;
    // pages changed directly during commit (the database header) still use Store.
    internal bool KeepOrStore(uint page, ReadOnlySpan<byte> data, PageReference validation = default)
    {
        if (data.Length != pageSize) throw new ArgumentException("A cache page must have the configured page size.", nameof(data));
        if (Find(page) is { } entry && !entry.Stale)
        { validation.CopyValidationTo(entry, data); Touch(entry); return true; }
        if (!Store(page, data)) return false;
        validation.CopyValidationTo(_head!, data);
        return true;
    }

    // pcache1FetchNoMutex uses a power-of-two bucket mask and intrusive links.
    // Entries already own their LRU links and page identity; a second generic
    // dictionary entry/hash computation is unnecessary on every resident read.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Entry? Find(uint page)
    {
        Entry? entry = _buckets[(int)(page & (uint)(_buckets.Length - 1))];
        while (entry is not null && entry.Page != page) entry = entry.HashNext;
        return entry;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void GrowHash()
    {
        var buckets = new Entry?[checked(_buckets.Length * 2)];
        for (Entry? entry = _head; entry is not null; entry = entry.NextSlot < 0 ? null : _slots[entry.NextSlot].Entry)
        {
            int bucket = (int)(entry.Page & (uint)(buckets.Length - 1));
            entry.HashNext = buckets[bucket]; buckets[bucket] = entry;
        }
        _buckets = buckets;
    }

    private void Add(Entry entry)
    {
        // Allocate both tables before changing ownership or a free-slot link.
        if (_freeSlot < 0 && _slotCount == _slots.Length) Array.Resize(ref _slots, checked(_slots.Length * 2));
        if (_count == _buckets.Length) GrowHash();
        int slot;
        if (_freeSlot >= 0) { slot = _freeSlot; _freeSlot = _slots[slot].FreeNext; }
        else slot = _slotCount++;
        _slots[slot].Entry = entry; entry.Slot = slot;
        int bucket = (int)(entry.Page & (uint)(_buckets.Length - 1));
        entry.HashNext = _buckets[bucket]; _buckets[bucket] = entry; _count++;
        entry.PreviousSlot = -1; entry.NextSlot = _head?.Slot ?? -1;
        if (_head is null) _tail = entry;
        else _head.PreviousSlot = slot;
        _head = entry;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Touch(Entry entry)
    {
        if (ReferenceEquals(_head, entry)) return;
        // Preserve exact LRU ordering with integer links. Updating these links
        // needs no GC reference-write barriers for every resident page access.
        Entry previous = _slots[entry.PreviousSlot].Entry!;
        int next = entry.NextSlot;
        previous.NextSlot = next;
        if (next < 0) _tail = previous;
        else _slots[next].Entry!.PreviousSlot = previous.Slot;
        entry.PreviousSlot = -1; entry.NextSlot = _head!.Slot;
        _head.PreviousSlot = entry.Slot; _head = entry;
    }

    private Entry? TryRecycle(uint page)
    {
        if (_budget.UsedBytes + pageSize <= _budget.MaximumBytes &&
            (ManagedBufferLimits.Soft==0 || ManagedBufferLimits.Used<ManagedBufferLimits.Soft)) return null;
        var victim = _tail;
        while (victim is not null && Volatile.Read(ref victim.Pins) != 0) victim = victim.PreviousSlot < 0 ? null : _slots[victim.PreviousSlot].Entry;
        if (victim is null) return null;
        // Reuse the entire unpinned allocation like pcache1FetchStage2. Keep
        // its budget charge and remove the old key before loading new bytes.
        Remove(victim);
        victim.Page = page;
        return victim;
    }

    private void Remove(Entry entry)
    {
        ref Entry? link = ref _buckets[(int)(entry.Page & (uint)(_buckets.Length - 1))];
        while (link is { } current && !ReferenceEquals(current, entry)) link = ref current.HashNext;
        if (link is null) throw new InvalidOperationException("Resident page is absent from its cache.");
        link = entry.HashNext; entry.HashNext = null; _count--;
        if (entry.PreviousSlot < 0) _head = entry.NextSlot < 0 ? null : _slots[entry.NextSlot].Entry;
        else _slots[entry.PreviousSlot].Entry!.NextSlot = entry.NextSlot;
        if (entry.NextSlot < 0) _tail = entry.PreviousSlot < 0 ? null : _slots[entry.PreviousSlot].Entry;
        else _slots[entry.NextSlot].Entry!.PreviousSlot = entry.PreviousSlot;
        int slot = entry.Slot;
        _slots[slot].Entry = null; _slots[slot].FreeNext = _freeSlot; _freeSlot = slot;
        entry.Slot = entry.PreviousSlot = entry.NextSlot = -1;
    }

    private void Retire(Entry entry)
    {
        Remove(entry);
        Volatile.Write(ref entry.Retired, true);
        entry.DisposeRetiredBufferIfUnpinned();
    }

    internal void Expire(uint page)
    {
        // Internal writers consume UndoStore's image. A cache holding only an
        // unrelated header has no public copy of this page to retire.
        Entry? entry = _head?.Page == page ? _head :
            ReferenceEquals(_head, _tail) ? null : Find(page);
        if (entry is null || entry.Stale) return;
        if (Volatile.Read(ref entry.Pins) != 0) Retire(entry);
        else { entry.Stale = true; entry.ContentVersion = ++_contentVersion; }
    }
    internal void Invalidate(uint page) { if (Find(page) is { } entry) Retire(entry); }
    internal void Clear() { while (_head is { } first) Retire(first); }
    public void Dispose() => Clear();
}
