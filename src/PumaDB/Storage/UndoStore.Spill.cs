using System.Buffers;

namespace PumaDB.Storage;

internal sealed partial class UndoStore
{
    // SQLite keeps dirty working pages in pcache after spilling. Keep a small
    // writable working set too: spilling must not turn each cell edit into a
    // full-page write. These buffers count against the SAME private-memory
    // budget, and no read-only scan admits pages or displaces active writers.
    private sealed class SpillPage(byte[] bytes)
    {
        internal readonly byte[] Bytes = bytes;
        internal readonly ResidentPage Resident = new(0, default) { Retired = true };
        internal uint Page;
        internal long Offset;
        internal ulong Used;
        internal bool Dirty;
    }
    private List<SpillPage>? _spillPages;
    private SpillPage? _recentSpillPage;
    private long _spillMemoryBytes;
    private ulong _spillClock;

    private SpillPage? FindSpillPage(uint page)
    {
        SpillPage? entry = _recentSpillPage;
        if (entry?.Page != page)
        {
            entry = null;
            if (_spillPages is not null)
                foreach (var candidate in _spillPages)
                    if (candidate.Page == page) { entry = candidate; break; }
        }
        if (entry is not null) { entry.Used = ++_spillClock; _recentSpillPage = entry; }
        return entry;
    }

    private void FlushSpillPage(SpillPage entry)
    {
        if (!entry.Dirty) return;
        // Until this write succeeds the complete current bytes stay resident.
        // Captured versions are never overwritten on disk or in memory.
        _spill!.Write(entry.Offset, entry.Bytes.AsSpan(0, pageSize));
        entry.Dirty = false;
    }

    private void RetireSpillPage(long offset)
    {
        if (_spillPages is null) return;
        foreach (var entry in _spillPages)
        {
            if (entry.Page == 0 || entry.Offset != offset) continue;
            if (IsCaptured(offset)) FlushSpillPage(entry);
            entry.Page = 0; entry.Dirty = false;
            entry.Resident.Retired = true; entry.Resident.Memory = default;
            _recentSpillPage = null;
            return;
        }
    }

    private bool TryPatchSpilled<TPatch>(uint page, TPatch patch)
        where TPatch : IPagePatch, allows ref struct
    {
        var entry = FindSpillPage(page);
        if (entry is null) return false;
        if (_snapshots is { Count: > 0 })
        {
            CaptureChange(page, entry.Offset);
            if (IsCaptured(entry.Offset))
            {
                FlushSpillPage(entry);
                entry.Offset = _length; _length += pageSize;
                _offsets[page] = entry.Offset;
            }
        }
        entry.Resident.ContentVersion = ++_residentVersion;
        entry.Dirty = true;
        patch.Apply(entry.Bytes.AsSpan(0, pageSize));
        return true;
    }

    private long WriteSpilled(uint page, ReadOnlySpan<byte> data)
    {
        var entry = FindSpillPage(page);
        if (entry is not null && !IsCaptured(entry.Offset))
        {
            data.CopyTo(entry.Bytes);
            entry.Resident.ContentVersion = ++_residentVersion;
            entry.Dirty = true;
            return entry.Offset;
        }
        if (entry is null)
        {
            if (_spillPages is not null)
                foreach (var candidate in _spillPages)
                    if (candidate.Page == 0) { entry = candidate; break; }
            if (entry is null && (_spillPages?.Count ?? 0) < 8 && _spillMemoryBytes + pageSize <= memoryLimit)
            {
                byte[] buffer = ArrayPool<byte>.Shared.Rent(pageSize);
                if (_spillMemoryBytes + buffer.Length <= memoryLimit)
                {
                    entry = new(buffer); (_spillPages ??= new(8)).Add(entry);
                    _spillMemoryBytes += buffer.Length;
                }
                else ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
            }
            if (entry is null && _spillPages is { Count: > 0 })
            {
                entry = _spillPages[0];
                foreach (var candidate in _spillPages) if (candidate.Used < entry.Used) entry = candidate;
            }
        }
        long offset = _length;
        if (entry is null) _spill!.Write(offset, data); // A zero/sub-page budget still writes through.
        else
        {
            FlushSpillPage(entry);
            data.CopyTo(entry.Bytes);
            entry.Page = page; entry.Offset = offset; entry.Used = ++_spillClock; entry.Dirty = true;
            entry.Resident.Page = page; entry.Resident.Memory = entry.Bytes.AsMemory(0, pageSize);
            entry.Resident.ContentVersion = ++_residentVersion; entry.Resident.Retired = false;
            _recentSpillPage = entry;
        }
        _length += pageSize;
        return offset;
    }

    private void TrimSpillMemory(long limit)
    {
        while (_spillMemoryBytes > limit && _spillPages is { Count: > 0 })
        {
            var entry = _spillPages[^1];
            FlushSpillPage(entry);
            entry.Resident.Retired = true; entry.Resident.Memory = default;
            ArrayPool<byte>.Shared.Return(entry.Bytes, clearArray: true);
            _spillMemoryBytes -= entry.Bytes.Length; _spillPages.RemoveAt(_spillPages.Count - 1);
            _recentSpillPage = null;
        }
    }

    private void ReleaseSpillMemory()
    {
        if (_spillPages is not null)
            foreach (var entry in _spillPages)
            {
                entry.Resident.Retired = true; entry.Resident.Memory = default;
                ArrayPool<byte>.Shared.Return(entry.Bytes, clearArray: true);
            }
        _spillPages?.Clear(); _recentSpillPage = null; _spillMemoryBytes = 0;
    }
}
