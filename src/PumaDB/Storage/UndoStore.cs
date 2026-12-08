using System.Buffers;
using System.Numerics;
using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Platform;

namespace PumaDB.Storage;

// Current page versions are pooled and mutable until a savepoint captures them. Captured
// versions remain immutable, including after migration to an append-only private spill file.
internal sealed partial class UndoStore(IVfs vfs, string databasePath, int pageSize, long memoryLimit) : IDisposable
{
    internal void ConfigureMemoryLimit(long bytes)
    {
        TrimSpillMemory(bytes);
        memoryLimit=bytes;
    }
    // Pager page sizes are fixed powers of two. Retain the byte-offset format
    // for spill/savepoints while avoiding division on every in-memory access.
    private readonly int _pageShift = PageShift(pageSize);
    private static int PageShift(int size) => BitOperations.IsPow2(size)
        ? BitOperations.Log2((uint)size) : throw new ArgumentOutOfRangeException(nameof(size));
    private readonly List<byte[]?> _memory = [];
    // Descriptors are lazy and reusable, while the byte arrays retain their
    // original private-memory budget and snapshot ownership. A descriptor is
    // retired before its image stops being current or returns to the pool.
    private readonly List<ResidentPage?> _residents = [];
    private ulong _residentVersion;
    private Stack<byte[]>? _sparePages;
    private long _spareBytes;
    private Stack<int>? _freeSlots;
    private Dictionary<uint, long> _offsets = [];
    private Dictionary<long, int>? _snapshotReferences;
    // Small statement savepoints repeatedly capture the same few private
    // slots. Index those reference counts directly, like pager savepoint
    // bitsets, while retaining the sparse map for larger images and spill.
    [InlineArray(16)]
    private struct SmallReferences { private int _first; }
    private SmallReferences _smallReferences;
    private HashSet<Dictionary<uint, long>>? _snapshots;
    private Dictionary<uint, long>? _idleSnapshot;
    private IVfsFile? _spill;
    private string? _spillPath;
    private long _memoryBytes;
    private long _length;
    private uint _recentPage;
    private long _recentOffset;
    private byte[]? _recentBytes;
    private ResidentPage? _recentResident;
    private readonly record struct PageHint(uint Page, long Offset, byte[] Bytes, ResidentPage? Resident, ulong Generation);
    [InlineArray(8)]
    private struct PageHints { private PageHint _first; }
    private PageHints _pageHints;
    private ulong _hintGeneration;
    private void InvalidatePageHints() { _recentBytes = null; _recentResident = null; _hintGeneration++; }
    internal int Count => _offsets.Count;
    internal bool Contains(uint page) => _offsets.ContainsKey(page);
    internal bool HasSpilled => _spill is not null;
    internal long RetainedBytes => _memoryBytes + _spareBytes + _spillMemoryBytes;
    internal IEnumerable<uint> Pages => _offsets.Keys;

    internal bool TryPatch<TPatch>(uint page, TPatch patch) where TPatch : IPagePatch, allows ref struct
    {
        if (_spill is not null) return TryPatchSpilled(page, patch);
        if (!TryFindMemory(page, out long offset, out byte[] current)) return false;
        // sqlite3PagerWrite returns immediately for writable pages without
        // savepoints. Keep snapshot copies out of the resident edit's frame.
        if (_snapshots is { Count: > 0 })
        {
            CaptureChange(page, offset);
            if (IsCaptured(offset)) return PatchCaptured(page, offset, current, patch);
        }
        if (_recentResident is { } entry) entry.ContentVersion = ++_residentVersion;
        patch.Apply(current.AsSpan(0, pageSize));
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private bool PatchCaptured<TPatch>(uint page, long offset, byte[] current, TPatch patch)
        where TPatch : IPagePatch, allows ref struct
    {
        InvalidatePageHints();
        byte[]? replacement = RentPage();
        if (replacement is null) return false;
        try
        {
            current.AsSpan(0, pageSize).CopyTo(replacement);
            patch.Apply(replacement.AsSpan(0, pageSize));
            long next = StoreMemory(replacement, page); replacement = null;
            _offsets[page] = next;
            RetireResident(offset);
        }
        finally { if (replacement is not null) ArrayPool<byte>.Shared.Return(replacement, clearArray: true); }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryFindMemory(uint page, out long offset, out byte[] current)
    {
        if (_spill is not null)
        {
            var entry = FindSpillPage(page);
            offset = entry?.Offset ?? 0; current = entry?.Bytes!;
            _recentResident = entry?.Resident;
            return entry is not null;
        }
        if (_recentBytes is not null && _recentPage == page) { offset = _recentOffset; current = _recentBytes; }
        else
        {
            ref PageHint hint = ref _pageHints[(int)(page & 7)];
            if (hint.Bytes is not null && hint.Page == page && hint.Generation == _hintGeneration)
            { offset = hint.Offset; current = hint.Bytes; _recentResident = hint.Resident; }
            else
            {
                if (!_offsets.TryGetValue(page, out offset)) { current = null!; return false; }
                current = _memory[checked((int)(offset >> _pageShift))]!;
                int slot = checked((int)(offset >> _pageShift));
                _recentResident = (uint)slot < (uint)_residents.Count ? _residents[slot] : null;
                hint = new(page, offset, current, _recentResident, _hintGeneration);
            }
            _recentPage = page; _recentOffset = offset; _recentBytes = current;
        }
        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryReference(uint page, out PageReference reference, bool create = true)
    {
        if (!TryFindMemory(page, out long offset, out byte[] bytes)) { reference = default; return false; }
        if (!create && _recentResident is null) { reference = default; return false; }
        ResidentPage entry = _recentResident ?? CreateResident(offset, page, bytes);
        reference = new(entry); return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private ResidentPage CreateResident(long offset, uint page, byte[] bytes)
    {
        int slot = checked((int)(offset >> _pageShift));
        while (_residents.Count <= slot) _residents.Add(null);
        ResidentPage entry = _residents[slot] = new(page, bytes.AsMemory(0, pageSize)) { ContentVersion = ++_residentVersion };
        _pageHints[(int)(page & 7)] = new(page, offset, bytes, entry, _hintGeneration);
        return _recentResident = entry;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AdvanceResident(long offset)
    {
        int slot = checked((int)(offset >> _pageShift));
        if ((uint)slot < (uint)_residents.Count && _residents[slot] is { } entry)
            entry.ContentVersion = ++_residentVersion;
    }

    private void RetireResident(long offset)
    {
        if (_spill is not null) { RetireSpillPage(offset); return; }
        int slot = checked((int)(offset >> _pageShift));
        if ((uint)slot < (uint)_residents.Count && _residents[slot] is { } entry)
        { entry.Retired = true; entry.Memory = default; }
    }

    private void RefreshResident(long offset, uint page)
    {
        if (_spill is not null) return;
        int slot = checked((int)(offset >> _pageShift));
        if ((uint)slot < (uint)_residents.Count && _residents[slot] is { } entry)
        {
            entry.Page = page; entry.Memory = _memory[slot]!.AsMemory(0, pageSize);
            entry.ContentVersion = ++_residentVersion; entry.Retired = false;
        }
    }

    internal void Write(uint page, ReadOnlySpan<byte> data)
    {
        InvalidatePageHints();
        if (data.Length != pageSize) throw new ArgumentException("An undo page must have the configured page size.", nameof(data));
        bool replacing = _offsets.TryGetValue(page, out long previous);
        CaptureChange(page, replacing ? previous : -1);
        if (_spill is null && replacing && !IsCaptured(previous))
        {
            AdvanceResident(previous);
            byte[] bytes = _memory[checked((int)(previous >> _pageShift))]!;
            data.CopyTo(bytes); RememberMemory(page, previous, bytes);
            return;
        }

        byte[]? rented = RentPage();
        if (_spill is null && rented is null) Migrate();

        long offset;
        if (_spill is not null)
        {
            offset = WriteSpilled(page, data);
        }
        else
        {
            data.CopyTo(rented);
            offset = StoreMemory(rented!, page);
        }
        _offsets[page] = offset;
        if (replacing && previous != offset) { RetireResident(previous); ReleaseUnused(previous); }
    }

    private byte[]? RentPage()
    {
        if (_spill is not null || _memoryBytes + pageSize > memoryLimit) return null;
        if (_sparePages is not null && _sparePages.TryPop(out byte[]? spare)) { _spareBytes -= spare.Length; return spare; }
        byte[] bytes = ArrayPool<byte>.Shared.Rent(pageSize);
        if (_memoryBytes + bytes.Length <= memoryLimit) return bytes;
        ArrayPool<byte>.Shared.Return(bytes, clearArray: true); return null;
    }

    private long StoreMemory(byte[] bytes, uint page)
    {
        int slot;
        if (_freeSlots is not null && _freeSlots.TryPop(out slot)) _memory[slot] = bytes;
        else { slot = _memory.Count; _memory.Add(bytes); _length += pageSize; }
        _memoryBytes += bytes.Length;
        long offset = (long)slot * pageSize; RefreshResident(offset, page);
        RememberMemory(page, offset, bytes); return offset;
    }

    private void RememberMemory(uint page, long offset, byte[] bytes)
    {
        _recentPage = page; _recentOffset = offset; _recentBytes = bytes;
        int slot = checked((int)(offset >> _pageShift));
        _recentResident = (uint)slot < (uint)_residents.Count ? _residents[slot] : null;
        _pageHints[(int)(page & 7)] = new(page, offset, bytes, _recentResident, _hintGeneration);
    }

    private void Migrate()
    {
        _spillPath ??= databasePath + "-puma-undo-" + Guid.NewGuid().ToString("N");
        IVfsFile? staged = null;
        byte[]? scratch = null;
        try
        {
            staged = vfs.Open(_spillPath);
            int capacity=Math.Max(1,65536/pageSize);
            for (int i = 0; i < _memory.Count;)
            {
                if (_memory[i] is not { } bytes) { i++;continue; }
                int count=1;
                while(count<capacity && i+count<_memory.Count && _memory[i+count] is not null)count++;
                if(count==1)staged.Write((long)i*pageSize,bytes.AsSpan(0,pageSize));
                else
                {
                    // Private spill offsets are already contiguous. Preserve
                    // holes/captured versions and the original memory limit,
                    // using at most 64 KiB of temporary copy workspace.
                    scratch??=ArrayPool<byte>.Shared.Rent(capacity*pageSize);
                    for(int j=0;j<count;j++)_memory[i+j]!.AsSpan(0,pageSize).CopyTo(scratch.AsSpan(j*pageSize,pageSize));
                    staged.Write((long)i*pageSize,scratch.AsSpan(0,count*pageSize));
                }
                i+=count;
            }
            _spill = staged; staged = null;
            ReleaseMemory();
        }
        finally
        {
            if(scratch is not null)ArrayPool<byte>.Shared.Return(scratch,clearArray:true);
            if (staged is not null)
            {
                try { staged.Dispose(); }
                finally { vfs.Delete(_spillPath); }
            }
        }
    }

    internal bool Read(uint page, Span<byte> destination)
    {
        if (!_offsets.TryGetValue(page, out long offset)) return false;
        if (destination.Length < pageSize) throw new ArgumentException("Destination is shorter than a page.", nameof(destination));
        if (_spill is null) _memory[checked((int)(offset >> _pageShift))]!.AsSpan(0, pageSize).CopyTo(destination);
        else if (FindSpillPage(page) is { } entry) entry.Bytes.AsSpan(0, pageSize).CopyTo(destination);
        else if (_spill.Read(offset, destination[..pageSize]) != pageSize)
            throw new EngineException(ResultCode.IoErrorShortRead, "Private undo storage is truncated.");
        return true;
    }

    // Valid only until the next mutation or disposal of this store; callers consume it immediately.
    internal bool TryGetMemory(uint page, out ReadOnlyMemory<byte> memory)
    {
        if (TryFindMemory(page, out _, out byte[] bytes))
        { memory = bytes.AsMemory(0, pageSize); return true; }
        memory = default; return false;
    }

    internal int CopyPages(Span<uint> destination)
    {
        if (destination.Length < _offsets.Count) throw new ArgumentException("Destination is shorter than the page count.", nameof(destination));
        int i = 0; foreach (uint page in _offsets.Keys) destination[i++] = page; return i;
    }

    internal Dictionary<uint, long> Capture()
    {
        InvalidatePageHints();
        // Like pager.c's pInSavepoint/subjRequiresPage, retain a page's prior
        // version only when that page actually changes after the savepoint.
        // Opening a statement must not copy the transaction's whole dirty map.
        var snapshot = _idleSnapshot ?? new Dictionary<uint, long>(); _idleSnapshot = null;
        (_snapshots ??= new(ReferenceEqualityComparer.Instance)).Add(snapshot);
        return snapshot;
    }

    private void CaptureChange(uint page, long previous, Dictionary<uint, long>? restoring = null)
    {
        if (_snapshots is null || _snapshots.Count == 0) return;
        foreach (var snapshot in _snapshots)
        {
            if (ReferenceEquals(snapshot, restoring) || !snapshot.TryAdd(page, previous)) continue;
            if (previous < 0) continue; // Page was not in the private image yet.
            try
            {
                long slot = previous >> _pageShift;
                if (slot < 16) _smallReferences[(int)slot]++;
                else
                {
                    _snapshotReferences ??= [];
                    _snapshotReferences[previous] = _snapshotReferences.GetValueOrDefault(previous) + 1;
                }
            }
            catch { snapshot.Remove(page); throw; }
        }
    }

    internal void Restore(Dictionary<uint, long> snapshot)
    {
        InvalidatePageHints();
        foreach (var (page, offset) in snapshot)
        {
            bool exists = _offsets.TryGetValue(page, out long previous);
            if (exists ? previous == offset : offset < 0) continue;
            // Snapshots can be independently released/restored (including
            // overlapping SQL statements), so preserve their current view too.
            CaptureChange(page, exists ? previous : -1, snapshot);
            if (exists) RetireResident(previous);
            if (offset < 0) _offsets.Remove(page);
            else { _offsets[page] = offset; RefreshResident(offset, page); }
            if (exists) ReleaseUnused(previous);
        }
    }

    internal void ReleaseSnapshot(Dictionary<uint, long> snapshot)
    {
        if (_snapshots?.Remove(snapshot) != true) return;
        foreach (var (page, offset) in snapshot)
        {
            if (offset < 0) continue;
            long slot = offset >> _pageShift;
            int references;
            if (slot < 16) references = --_smallReferences[(int)slot];
            else
            {
                references = _snapshotReferences![offset] - 1;
                if (references != 0) _snapshotReferences[offset] = references;
                else _snapshotReferences.Remove(offset);
            }
            if (references == 0 && (!_offsets.TryGetValue(page, out long current) || current != offset)) ReleaseUnused(offset);
        }
        // Internal snapshot handles cease to be valid at release. Keep one small
        // empty map for the next statement, never a large transaction's capacity.
        if (_idleSnapshot is null && snapshot.EnsureCapacity(0) <= 128)
        { snapshot.Clear(); _idleSnapshot = snapshot; }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsCaptured(long offset)
    {
        long slot = offset >> _pageShift;
        return slot < 16 ? _smallReferences[(int)slot] != 0 : _snapshotReferences?.ContainsKey(offset) == true;
    }

    private void ReleaseUnused(long offset)
    {
        // Every slot belongs to one page. Callers establish that it is no longer
        // the current version; lookup by page keeps bulk rollback/release linear.
        if (_spill is not null || IsCaptured(offset)) return;
        int slot = checked((int)(offset >> _pageShift));
        if (_memory[slot] is not { } bytes) return;
        RetireResident(offset);
        _memory[slot] = null; (_freeSlots ??= new()).Push(slot); _memoryBytes -= bytes.Length;
        // A small table-plus-index working set can alternate private versions
        // without clearing/returning/renting pages at every statement boundary.
        // Retained spare bytes count against the same hard private-memory limit.
        if ((_sparePages?.Count ?? 0) < 8 && RetainedBytes + bytes.Length <= memoryLimit)
        { (_sparePages ??= new()).Push(bytes); _spareBytes += bytes.Length; }
        else ArrayPool<byte>.Shared.Return(bytes, clearArray: true);
    }

    internal void TruncateImage(uint pages)
    {
        InvalidatePageHints();
        foreach (uint key in _offsets.Keys.Where(p => p > pages).ToArray())
        { long offset = _offsets[key]; CaptureChange(key, offset); _offsets.Remove(key); RetireResident(offset); ReleaseUnused(offset); }
    }

    private void ReleaseMemory()
    {
        ReleaseSpillMemory();
        InvalidatePageHints(); _pageHints = default;
        foreach (ResidentPage? entry in _residents)
            if (entry is not null) { entry.Retired = true; entry.Memory = default; }
        foreach (byte[]? bytes in _memory)
            if (bytes is not null) ArrayPool<byte>.Shared.Return(bytes, clearArray: true);
        if (_sparePages is not null) while (_sparePages.TryPop(out byte[]? spare)) ArrayPool<byte>.Shared.Return(spare, clearArray: true);
        _spareBytes = 0;
        _memory.Clear(); _freeSlots?.Clear(); _memoryBytes = 0;
    }

    internal void Reset()
    {
        ReleaseMemory(); _offsets.Clear(); _smallReferences = default; _snapshotReferences?.Clear(); _snapshots?.Clear();
        _length = 0;
        // Complete resource cleanup before trimming can allocate replacement
        // metadata. A trimming failure must not retain an open private file.
        if (_spill is not null)
        {
            try { _spill.Dispose(); }
            finally { _spill = null; vfs.Delete(_spillPath!); }
        }
        // Retain modest transaction bookkeeping, never the high-water mark of
        // a large bulk transaction or its private page buffers.
        if (_memory.Capacity > 128) _memory.TrimExcess();
        if (_residents.Count > 128) { _residents.Clear(); _residents.TrimExcess(); }
        if (_offsets.EnsureCapacity(0) > 128) _offsets = [];
        if (_freeSlots?.EnsureCapacity(0) > 128) _freeSlots = null;
        if (_snapshotReferences?.EnsureCapacity(0) > 128) _snapshotReferences = null;
        if (_snapshots?.EnsureCapacity(0) > 16) _snapshots = null;
    }

    public void Dispose() => Reset();
}
