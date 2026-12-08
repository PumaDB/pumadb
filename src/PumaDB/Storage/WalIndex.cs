using System.Buffers;
using System.Runtime.InteropServices;
using PumaDB.Core;
using PumaDB.Platform;

namespace PumaDB.Storage;

internal sealed class WalIndex(IVfsFile file, bool writable, bool privateMemory = false) : IDisposable
{
    private readonly Dictionary<int, IVfsMapping> _blocks = [];
    private IVfsMapping? _firstBlock;
    private WalHeader? _lastReadHeader;
    internal IVfsFile File => file;
    internal bool Writable => writable;
    private Span<byte> Block(int number)
    {
        // Header/read-mark accesses dominate small transactions. Keep their
        // mapping directly, rather than hashing block zero on every word load.
        if (number == 0 && _firstBlock is not null) return _firstBlock.Bytes;
        if (!_blocks.TryGetValue(number, out var mapping))
        {
            if (privateMemory) mapping = new HeapBlock();
            else
            {
                long end = ((long)number + 1) * WalFormat.IndexBlockSize;
                if (file.Length < end)
                {
                    if (!writable) throw new EngineException(ResultCode.ReadOnlyCannotInitialize, "WAL shared memory cannot grow.");
                    file.Truncate(end);
                }
                mapping = file.Map((long)number * WalFormat.IndexBlockSize, WalFormat.IndexBlockSize, writable);
            }
            _blocks.Add(number, mapping);
        }
        if (number == 0) _firstBlock = mapping;
        return mapping.Bytes;
    }

    internal uint Get(int offset) => Volatile.Read(ref MemoryMarshal.AsRef<uint>(Block(0).Slice(offset, 4)));
    internal void Set(int offset, uint value) => Volatile.Write(ref MemoryMarshal.AsRef<uint>(Block(0).Slice(offset, 4)), value);
    internal static void Barrier() => Thread.MemoryBarrier();

    internal WalHeader? ReadHeader()
    {
        Span<byte> first = stackalloc byte[48];
        Span<byte> second = stackalloc byte[48];
        Block(0)[..48].CopyTo(first);
        Barrier();
        Block(0).Slice(48, 48).CopyTo(second);
        if (!first.SequenceEqual(second)) return null;
        return _lastReadHeader = WalHeader.Decode(first, _lastReadHeader);
    }

    internal void WriteHeader(WalHeader header)
    {
        Span<byte> bytes = stackalloc byte[48];
        header.Encode(bytes);
        bytes.CopyTo(Block(0)[48..]);
        Barrier();
        bytes.CopyTo(Block(0));
        Barrier();
        _lastReadHeader = header;
    }

    internal void WriteRecoveredHeader(WalHeader header, Action<string>? observer)
    {
        if (observer is null) { WriteHeader(header); return; }
        // Preserve the ordinary publication path. Recovery fixtures need the
        // actual boundary between the two copies while RECOVER is still held.
        Span<byte> bytes = stackalloc byte[48];
        header.Encode(bytes);
        bytes.CopyTo(Block(0)[48..]);
        Barrier();
        observer("wal-recovery-header-partial");
        bytes.CopyTo(Block(0));
        Barrier();
        _lastReadHeader = header;
    }

    internal static (int Block, int Local, uint Zero, int Start) Locate(uint frame)
    {
        if (frame == 0) throw new ArgumentOutOfRangeException(nameof(frame));
        if (frame <= WalFormat.FirstBlockPages) return (0, (int)frame, 0, 136);
        int block = checked((int)((frame - WalFormat.FirstBlockPages - 1) / 4096 + 1));
        uint zero = checked((uint)(WalFormat.FirstBlockPages + (block - 1L) * 4096));
        return (block, checked((int)(frame - zero)), zero, 0);
    }

    internal uint PageNumber(uint frame)
    {
        var loc = Locate(frame);
        return Volatile.Read(ref MemoryMarshal.AsRef<uint>(Block(loc.Block).Slice(loc.Start + (loc.Local - 1) * 4, 4)));
    }

    internal void Append(uint frame, uint page)
    {
        var loc = Locate(frame);
        Span<byte> block = Block(loc.Block);
        // Like walIndexAppend, only remove a previous writer's abandoned tail
        // when the next page-map slot is occupied. The first frame in a block
        // clears that entire block below, including stale later hash slots.
        // Checking here also avoids mapping the next block at BeginWrite.
        if (loc.Local > 1 && Volatile.Read(ref MemoryMarshal.AsRef<uint>(
                block.Slice(loc.Start + (loc.Local - 1) * 4, 4))) != 0)
            Cleanup(frame - 1);
        AppendTo(block, loc.Local, loc.Start, page);
    }

    private static void AppendTo(Span<byte> block, int local, int start, uint page)
    {
        if (local == 1) block[start..].Clear();
        WalFormat.PutLittle(block, start + (local - 1) * 4, page);
        Span<ushort> hash = MemoryMarshal.Cast<byte, ushort>(block.Slice(16384, 16384));
        int key = (int)(unchecked(page * 383) & 8191);
        for (int probes = 0; probes < 8192; probes++, key = (key + 1) & 8191)
        {
            // walIndexAppend probes while holding the exclusive writer lock:
            // no other writer can change these slots, and readers never do.
            // Acquire loads on every collision add no synchronization here.
            // Keep release publication of the selected slot (AtomicStore in
            // wal.c), plus the existing header publication barriers.
            ref ushort slot = ref hash[key];
            if (slot == 0)
            {
                Volatile.Write(ref slot, checked((ushort)local));
                return;
            }
        }
        throw EngineException.CorruptStorage("WAL index hash table is full.");
    }

    /// <summary>
    /// Recovery holds writer/checkpointer/recovery locks, but existing readers may
    /// still consult the index. Build one block privately so clearing/repopulating
    /// a hash table never temporarily removes a committed reader's mapping.
    /// See walIndexRecover and SQLITE_SAFER_WALINDEX_RECOVERY in upstream wal.c.
    /// </summary>
    internal Rebuilder BeginRebuild()
    {
        if (!writable) throw new EngineException(ResultCode.ReadOnlyRecovery, "Cannot rebuild a read-only WAL index.");
        return new Rebuilder(this);
    }

    internal sealed class Rebuilder(WalIndex owner) : IDisposable
    {
        private byte[]? _scratch = ArrayPool<byte>.Shared.Rent(WalFormat.IndexBlockSize);
        private int _number = -1;
        private uint _nextFrame = 1;
        private bool _finished;

        internal void Append(uint frame, uint page)
        {
            ObjectDisposedException.ThrowIf(_scratch is null, this);
            if (_finished || frame != _nextFrame) throw new InvalidOperationException("Recovery frames must be appended consecutively.");
            var loc = Locate(frame);
            if (_number != loc.Block)
            {
                PublishBlock();
                _number = loc.Block;
            }
            AppendTo(_scratch.AsSpan(0, WalFormat.IndexBlockSize), loc.Local, loc.Start, page);
            _nextFrame++;
        }

        internal void Finish()
        {
            ObjectDisposedException.ThrowIf(_scratch is null, this);
            if (_finished) throw new InvalidOperationException("Recovery is already finished.");
            PublishBlock();
            _finished = true;
        }

        private void PublishBlock()
        {
            if (_number < 0) return;
            int start = _number == 0 ? WalFormat.IndexHeaderSize : 0;
            Span<uint> source = MemoryMarshal.Cast<byte, uint>(_scratch.AsSpan(start, WalFormat.IndexBlockSize - start));
            Span<uint> destination = MemoryMarshal.Cast<byte, uint>(owner.Block(_number)[start..]);
            for (int i = 0; i < source.Length; i++)
            {
                // Committed mappings recover to the same values. Leave them
                // untouched; changed words belong only to unobservable tail data.
                // Aligned native-word stores also keep neighboring hash entries
                // coherent on both supported Darwin CPU architectures.
                uint value = source[i];
                if (Volatile.Read(ref destination[i]) != value) Volatile.Write(ref destination[i], value);
            }
            Barrier();
        }

        public void Dispose()
        {
            byte[]? scratch = Interlocked.Exchange(ref _scratch, null);
            if (scratch is not null) ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    internal uint Find(uint page, uint last, uint minimum)
    {
        if (last == 0 || minimum > last) return 0;
        var loc = Locate(last);
        for (int number = loc.Block; number >= 0; number--)
        {
            Span<byte> block = Block(number);
            int start = number == 0 ? 136 : 0;
            uint zero = number == 0 ? 0 : (uint)(WalFormat.FirstBlockPages + (number - 1L) * 4096);
            int limit = number == loc.Block ? loc.Local : (number == 0 ? WalFormat.FirstBlockPages : 4096);
            uint found = 0;
            int key = (int)(unchecked(page * 383) & 8191);
            int probes = 0;
            for (; probes < 8192; probes++, key = (key + 1) & 8191)
            {
                ushort slot = Volatile.Read(ref MemoryMarshal.AsRef<ushort>(block.Slice(16384 + key * 2, 2)));
                if (slot == 0) break;
                if (slot <= limit && WalFormat.Little(block, start + (slot - 1) * 4) == page)
                    found = Math.Max(found, zero + slot);
            }
            // walFindFrame returns CORRUPT on a saturated probe chain. A
            // missing result would otherwise expose an older database page.
            if (probes == 8192) throw EngineException.CorruptStorage("WAL index hash chain has no empty slot.");
            if (found >= minimum) return found;
            if (zero < minimum) break;
        }
        return 0;
    }

    internal void Cleanup(uint last)
    {
        // Remove abandoned/private frames without disturbing committed readers.
        var loc = last == 0 ? (Block: 0, Local: 0, Zero: 0U, Start: 136) : Locate(last);
        Span<byte> block = Block(loc.Block);
        for (int i = 0; i < 8192; i++)
        {
            ref ushort entry = ref MemoryMarshal.AsRef<ushort>(block.Slice(16384 + i * 2, 2));
            if (Volatile.Read(ref entry) > loc.Local) Volatile.Write(ref entry, (ushort)0);
        }
        block.Slice(loc.Start + loc.Local * 4, 16384 - loc.Start - loc.Local * 4).Clear();
    }

    public void Dispose()
    {
        foreach (var block in _blocks.Values) block.Dispose();
        _blocks.Clear();
        _firstBlock = null;
    }

    private sealed class HeapBlock : IVfsMapping
    {
        private byte[]? _bytes = ArrayPool<byte>.Shared.Rent(WalFormat.IndexBlockSize);
        internal HeapBlock() => _bytes.AsSpan(0, WalFormat.IndexBlockSize).Clear();
        public Span<byte> Bytes
        {
            get
            {
                ObjectDisposedException.ThrowIf(_bytes is null, this);
                return _bytes.AsSpan(0, WalFormat.IndexBlockSize);
            }
        }
        public void Barrier() => Thread.MemoryBarrier();
        public void Dispose()
        {
            byte[]? bytes = Interlocked.Exchange(ref _bytes, null);
            if (bytes is not null) ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
