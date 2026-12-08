using System.Buffers;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using NUnit.Framework;
using PumaDB.Extensions;

namespace PumaDB.Tests;

// A rejected/admitted decision must include consumers, not an append-only loop.
// This isolated experiment never changes a production FTS setting or format.
[TestFixture, NonParallelizable]
public sealed class M21FtsPendingExperiment
{
    private abstract class Store
    {
        protected readonly Dictionary<long, HashSet<FtsKey>> Documents = [];
        protected readonly Stack<(int Undo, int Documents)> Marks = [];
        private readonly List<(long Id, HashSet<FtsKey>? Before)> _documentUndo = [];
        private long _id;
        private HashSet<FtsKey> _current = [];
        private HashSet<FtsKey>? _previous;
        protected abstract int UndoCount { get; }
        protected abstract void Start(FtsKey key, long id);
        protected abstract void Append(FtsKey key, long id, FtsPosition position);
        protected abstract void Restore(int undo);
        protected abstract void ForgetUndo();
        internal abstract byte[] FlushImage();
        internal abstract long QueryChecksum();
        internal abstract long Capacity { get; }
        internal abstract long LiveBytes { get; }
        internal abstract long DeadBytes { get; }
        internal abstract void Compact();

        internal void BeginRow(long id)
        {
            _id = id;
            Documents.TryGetValue(id, out var old);
            _previous = old;
            if (Marks.Count > 0) _documentUndo.Add((id, old));
            _current = [];
            Documents[id] = _current;
            if (old is not null) foreach (var key in old) Start(key, id);
        }
        internal void Token(ReadOnlySpan<byte> bytes, int column, int position)
        {
            var key = new FtsKey(0, 0, FtsIndex.Key(bytes));
            if (_current.Add(key) && !(_previous?.Contains(key) ?? false)) Start(key, _id);
            Append(key, _id, new(column, position));
        }
        internal void Save() => Marks.Push((UndoCount, _documentUndo.Count));
        internal void Rollback()
        {
            var mark = Marks.Pop(); Restore(mark.Undo);
            for (int i = _documentUndo.Count - 1; i >= mark.Documents; i--)
            {
                var (id, old) = _documentUndo[i];
                if (old is null) Documents.Remove(id); else Documents[id] = old;
            }
            _documentUndo.RemoveRange(mark.Documents, _documentUndo.Count - mark.Documents);
            if (Marks.Count == 0) { ForgetUndo(); _documentUndo.Clear(); }
        }
        protected static void Header(ArrayBufferWriter<byte> output, FtsKey key, long id, int bytes)
        {
            byte[] term = FtsIndex.Bytes(key.Term);
            FtsVarint.Write(output, (uint)term.Length, true); FtsVarint.Put(output, term);
            FtsVarint.Write(output, unchecked((ulong)id), true); FtsVarint.Write(output, (uint)bytes, true);
        }
        protected static void Position(ArrayBufferWriter<byte> bytes, FtsPosition value, ref int column, ref int position)
        {
            if (value.Column != column)
            { FtsVarint.Write(bytes, 1, true); FtsVarint.Write(bytes, (uint)value.Column, true); column = value.Column; position = 0; }
            FtsVarint.Write(bytes, (uint)(value.Position - position + 2), true); position = value.Position;
        }
    }

    private sealed class Graph : Store
    {
        private readonly Dictionary<FtsKey, SortedDictionary<long, List<FtsPosition>>> _terms = [];
        private readonly List<(FtsKey Key, long Id, List<FtsPosition>? Before)> _undo = [];
        protected override int UndoCount => _undo.Count;
        protected override void Start(FtsKey key, long id)
        {
            if (!_terms.TryGetValue(key, out var rows)) _terms.Add(key, rows = []);
            rows.TryGetValue(id, out var old);
            if (Marks.Count > 0) _undo.Add((key, id, old));
            rows[id] = [];
        }
        protected override void Append(FtsKey key, long id, FtsPosition position) => _terms[key][id].Add(position);
        protected override void Restore(int undo)
        {
            for (int i = _undo.Count - 1; i >= undo; i--)
            {
                var (key, id, old) = _undo[i]; var rows = _terms[key];
                if (old is null) rows.Remove(id); else rows[id] = old;
                if (rows.Count == 0) _terms.Remove(key);
            }
            _undo.RemoveRange(undo, _undo.Count - undo);
        }
        protected override void ForgetUndo() => _undo.Clear();
        internal override long Capacity => _terms.Sum(t => 160 + t.Key.Term.Length * 2L + t.Value.Sum(r => 144 + r.Value.Capacity * 8L));
        internal override long LiveBytes => _terms.Sum(t => t.Value.Sum(r => r.Value.Count * 8L));
        internal override long DeadBytes => 0;
        internal override void Compact() { }
        internal override byte[] FlushImage()
        {
            var output = new ArrayBufferWriter<byte>(); var bytes = new ArrayBufferWriter<byte>();
            foreach (var (key, rows) in _terms.OrderBy(t => t.Key.Term, StringComparer.Ordinal)) foreach (var (id, positions) in rows)
            {
                bytes.ResetWrittenCount(); int column = 0, position = 0;
                foreach (var p in positions) Position(bytes, p, ref column, ref position);
                Header(output, key, id, bytes.WrittenCount); FtsVarint.Put(output, bytes.WrittenSpan);
            }
            return output.WrittenSpan.ToArray();
        }
        internal override long QueryChecksum()
        {
            long sum = 0;
            foreach (var rows in _terms.Values) foreach (var (id, positions) in rows)
                foreach (var p in positions) sum = unchecked(sum + id * 31 + p.Column * 17 + p.Position);
            return sum;
        }
    }

    private sealed class Packed : Store
    {
        private record struct Slot(int Offset, int Length, int Count, int Column, int Position);
        private sealed class Term
        {
            internal readonly Dictionary<long, int> Latest = [];
            internal readonly List<Slot> Slots = [];
            internal readonly ArrayBufferWriter<byte> Bytes = new(64);
        }
        private readonly Dictionary<FtsKey, Term> _terms = [];
        private readonly List<(FtsKey Key, long Id, int Old, int Slots, int Bytes)> _undo = [];
        protected override int UndoCount => _undo.Count;
        protected override void Start(FtsKey key, long id)
        {
            if (!_terms.TryGetValue(key, out var term)) _terms.Add(key, term = new());
            int old = term.Latest.GetValueOrDefault(id, -1);
            if (Marks.Count > 0) _undo.Add((key, id, old, term.Slots.Count, term.Bytes.WrittenCount));
            term.Latest[id] = term.Slots.Count;
            term.Slots.Add(new(term.Bytes.WrittenCount, 0, 0, 0, 0));
        }
        protected override void Append(FtsKey key, long id, FtsPosition position)
        {
            var term = _terms[key]; int index = term.Latest[id];
            ref var slot = ref CollectionsMarshal.AsSpan(term.Slots)[index];
            int column = slot.Column, previous = slot.Position;
            Position(term.Bytes, position, ref column, ref previous);
            slot.Column = column; slot.Position = previous;
            slot.Length = term.Bytes.WrittenCount - slot.Offset; slot.Count++;
        }
        protected override void Restore(int undo)
        {
            for (int i = _undo.Count - 1; i >= undo; i--)
            {
                var saved = _undo[i]; var term = _terms[saved.Key];
                if (saved.Old < 0) term.Latest.Remove(saved.Id); else term.Latest[saved.Id] = saved.Old;
                term.Slots.RemoveRange(saved.Slots, term.Slots.Count - saved.Slots);
                term.Bytes.ResetWrittenCount(); term.Bytes.Advance(saved.Bytes);
                if (term.Latest.Count == 0) _terms.Remove(saved.Key);
            }
            _undo.RemoveRange(undo, _undo.Count - undo);
        }
        protected override void ForgetUndo() => _undo.Clear();
        internal override long Capacity => _terms.Sum(t => 160 + t.Key.Term.Length * 2L + t.Value.Bytes.Capacity + t.Value.Slots.Capacity * 20L + t.Value.Latest.EnsureCapacity(0) * 32L);
        internal override long LiveBytes => _terms.Values.Sum(t => t.Latest.Values.Sum(i => (long)t.Slots[i].Length));
        internal override long DeadBytes => _terms.Values.Sum(t => (long)t.Bytes.WrittenCount) - LiveBytes;
        internal override void Compact()
        {
            // Old offsets are undo state. Rewriting them while checkpoints
            // exist needs relocation/snapshot ownership beyond this design.
            if (Marks.Count > 0) throw new InvalidOperationException("Pinned checkpoint prevents arena compaction");
            foreach (var key in _terms.Keys.ToArray())
            {
                var old = _terms[key]; var next = new Term();
                foreach (var (id, index) in old.Latest)
                {
                    var slot = old.Slots[index]; int offset = next.Bytes.WrittenCount;
                    FtsVarint.Put(next.Bytes, old.Bytes.WrittenSpan.Slice(slot.Offset, slot.Length));
                    next.Latest.Add(id, next.Slots.Count); next.Slots.Add(slot with { Offset = offset });
                }
                _terms[key] = next;
            }
        }
        internal override byte[] FlushImage()
        {
            var output = new ArrayBufferWriter<byte>();
            foreach (var (key, term) in _terms.OrderBy(t => t.Key.Term, StringComparer.Ordinal))
            foreach (var (id, index) in term.Latest.OrderBy(r => r.Key))
            {
                var slot = term.Slots[index]; Header(output, key, id, slot.Length);
                FtsVarint.Put(output, term.Bytes.WrittenSpan.Slice(slot.Offset, slot.Length));
            }
            return output.WrittenSpan.ToArray();
        }
        internal override long QueryChecksum()
        {
            long sum = 0;
            foreach (var term in _terms.Values) foreach (var (id, index) in term.Latest)
            {
                var slot = term.Slots[index];
                foreach (var p in new Fts5Positions(term.Bytes.WrittenSpan.Slice(slot.Offset, slot.Length), "full", 2))
                    sum = unchecked(sum + id * 31 + p.Column * 17 + p.Position);
            }
            return sum;
        }
    }

    private static void Write(Store store, long id, int positions = 4, bool delete = false)
    {
        store.BeginRow(id);
        if (delete) return;
        int width = (positions + 1) / 2;
        for (int p = 0; p < positions; p++) store.Token("common"u8, p / width, p % width);
    }

    [Test]
    public void DirectProducerPendingQueriesFlushAndNestedUndoAgree()
    {
        Store graph = new Graph(), packed = new Packed();
        foreach (var store in new[] { graph, packed })
        {
            foreach (long id in new[] { long.MinValue, -1, 0, long.MaxValue, 8, 2, 8 }) Write(store, id);
            store.Save(); Write(store, 8, delete: true); Write(store, 99);
            store.Save(); Write(store, 2, 128); store.Rollback(); store.Rollback();
            store.BeginRow(7); store.Token([0xff, 0x80], 0, 0); store.Token([0xff, 0x80], 0, 0);
        }
        Assert.That(packed.QueryChecksum(), Is.EqualTo(graph.QueryChecksum()));
        Assert.That(packed.FlushImage(), Is.EqualTo(graph.FlushImage()));
        packed.Compact(); Assert.That(packed.DeadBytes, Is.Zero);
        Assert.That(packed.FlushImage(), Is.EqualTo(graph.FlushImage()));
    }

    [Test]
    public void MultipleTermsKeepIndependentOffsetsAcrossReplacementAndUndo()
    {
        Store graph = new Graph(), packed = new Packed();
        foreach (var store in new[] { graph, packed })
        {
            for (int id = -128; id < 128; id++) WriteMany(store, id);
            store.Save();
            for (int id = -64; id < 64; id++) Write(store, id, delete: id % 3 == 0);
            store.Save(); WriteMany(store, long.MaxValue); store.Rollback(); store.Rollback();
        }
        Assert.That(packed.QueryChecksum(), Is.EqualTo(graph.QueryChecksum()));
        Assert.That(packed.FlushImage(), Is.EqualTo(graph.FlushImage()));
    }

    private static void WriteMany(Store store, long id)
    {
        store.BeginRow(id);
        for (int position = 0; position < 16; position++)
        {
            // Revisit each term after another term, with independent byte arenas.
            ReadOnlySpan<byte> token = (position % 4) switch
            { 0 => "alpha"u8, 1 => "beta"u8, 2 => "gamma"u8, _ => "delta"u8 };
            store.Token(token, 0, position);
        }
    }

    [Test, Explicit("Serial complete producer/query/undo/flush feasibility measurement")]
    public void MeasureCompleteAppendStore()
    {
        string path = Environment.GetEnvironmentVariable("PUMADB_M21_PENDING_OUTPUT")!;
        Assert.That(File.Exists(path), Is.False); List<object> rows = [];
        foreach (string order in new[] { "ascending", "permuted", "reused", "many-terms", "large-postings" })
        for (int repeat = -1; repeat < 4; repeat++)
        {
            byte[]? expected = null; long? expectedSum = null;
            foreach (bool packed in repeat % 2 == 0 ? new[] { false, true } : new[] { true, false })
            {
                Store store = packed ? new Packed() : new Graph();
                long allocated = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
                int count = order == "large-postings" ? 32 : 8192;
                for (int i = 0; i < count; i++)
                    if (order == "many-terms") WriteMany(store, i);
                    else Write(store, order == "ascending" || order == "large-postings" ? i : order == "permuted" ? i * 4051 % 8192 - 4096 : i % 512, order == "large-postings" ? 16384 : 4, i % 19 == 0);
                double appendMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds; long undoStart = Stopwatch.GetTimestamp();
                store.Save(); for (int i = 0; i < 512; i++) Write(store, i, delete: i % 7 == 0);
                store.Save(); for (int i = 0; i < 128; i++) Write(store, i, 16);
                store.Rollback(); store.Rollback();
                double undoMs = Stopwatch.GetElapsedTime(undoStart).TotalMilliseconds; long queryStart = Stopwatch.GetTimestamp();
                long sum = store.QueryChecksum(); double queryMs = Stopwatch.GetElapsedTime(queryStart).TotalMilliseconds;
                long flushStart = Stopwatch.GetTimestamp(); byte[] image = store.FlushImage();
                double flushMs = Stopwatch.GetElapsedTime(flushStart).TotalMilliseconds;
                long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                expected ??= image; expectedSum ??= sum; Assert.That(image, Is.EqualTo(expected)); Assert.That(sum, Is.EqualTo(expectedSum));
                long capacity = store.Capacity, live = store.LiveBytes, dead = store.DeadBytes;
                long compactStart = Stopwatch.GetTimestamp(); store.Compact(); double compactMs = Stopwatch.GetElapsedTime(compactStart).TotalMilliseconds;
                Assert.That(store.FlushImage(), Is.EqualTo(expected));
                if (repeat >= 0) rows.Add(new { order, repeat, packed, appendMs, undoMs, queryMs, flushMs, completeMs = appendMs + undoMs + queryMs + flushMs,
                    allocatedBytes = bytes, capacityCharge = capacity, livePositionBytes = live, deadPositionBytes = dead, compactMs, capacityAfterCompaction = store.Capacity, checksum = sum, outputBytes = image.Length });
            }
        }
        List<object> pressure = [];
        foreach (int budgetMiB in new[] { 1, 2, 4 })
        {
            var store = new Packed(); Write(store, 1, 131072); store.Save();
            int writes = 0;
            while (store.Capacity < budgetMiB * 1048576L)
            {
                Write(store, 1, 131072); writes++;
                Assert.That(store.Capacity, Is.LessThan(16 * 1048576L), "Stop this experiment below its arena ceiling");
            }
            long before = store.Capacity, live = store.LiveBytes, dead = store.DeadBytes;
            Assert.Throws<InvalidOperationException>(store.Compact);
            store.Rollback(); long rolledBack = store.Capacity;
            store.Compact();
            pressure.Add(new { budgetMiB, writes, capacityCharge = before, livePositionBytes = live,
                deadPositionBytes = dead, afterRollbackCharge = rolledBack, afterCompactionCharge = store.Capacity,
                checkpointCompaction = "rejected: undo pins old offsets" });
        }
        File.WriteAllText(path, JsonSerializer.Serialize(new { kind = "m21-pending-direct-producer-consumer-prototype", rows, pressure,
            contract = "One warmup and four reversed pairs; direct byte-token producers, signed rowids, replacements/deletes, nested undo, full position query and direct encoded flush image. No intermediate decoded graph in packed path. Allocation includes every timed stage. Capacity is an accounting model; document maps and undo metadata are not process-memory caps. Flush image uses native position encoding inside an experimental envelope, not a persisted SQLite segment. No native SQL slowdown or shipping integration is claimed. Compaction is separate and cannot run across pinned checkpoint offsets." }, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }
}
