using System.Buffers;
using System.Globalization;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts4Index
{
    // fts3_write.c sqlite3Fts3Incrmerge: stop at a term boundary after the
    // requested leaf work, chomp consumed inputs, and persist native hints.
    // No private sidecar or in-memory continuation is required after reopen.
    internal static void IncrementalMerge(ShadowStore sql, Func<string, string> table,
        int indexes, bool descending, int minimum, int work, int nodeSize)
    {
        ValidateMergeHints(sql, table, indexes);
        var hintValue = sql.Scalar("SELECT value FROM " + table("stat") + " WHERE id=1");
        var hints = new List<(long Level, int Count)>();
        if (hintValue is { } value)
        {
            var bytes = value.Cast(Affinity.Blob).Bytes;
            for (int at = 0; at < bytes.Length;)
            {
                long level = checked((long)FtsVarint.Read(bytes, ref at));
                ulong count = FtsVarint.Read(bytes, ref at);
                hints.Add((level, (int)Math.Min(count, int.MaxValue)));
            }
        }
        bool changedHints = false;
        while (work > 0)
        {
            var selected = sql.One("SELECT level,count(*) FROM " + table("segdir") +
                " GROUP BY level HAVING count(*)>=?1 ORDER BY level%1024,count(*) DESC LIMIT 1", I(minimum));
            long level = selected?[0].ToInteger() ?? 0;
            int count = selected is null ? -1 : checked((int)selected[1].ToInteger());
            bool resume = false;
            if (hints.Count > 0 && (count < 0 || level % (indexes * 1024L) >= hints[^1].Level % (indexes * 1024L)))
            {
                var hint = hints[^1]; hints.RemoveAt(hints.Count - 1);
                level = hint.Level; count = Math.Min(Math.Max(minimum, count), hint.Count);
                resume = changedHints = true;
            }
            if (count <= 0) break;
            if (level < 0 || level >= ((long)indexes * 1024 << 32) || level % 1024 == 1023) throw FtsVarint.Corrupt();
            var rows = sql.Read("SELECT level,idx,start_block,leaves_end_block,end_block,root FROM " + table("segdir") +
                " WHERE level=?1 ORDER BY idx LIMIT ?2", I(level), I(count));
            if (rows.Count != count) continue;
            string read = "SELECT block FROM " + table("segments") + " WHERE blockid=?1";
            var inputs = rows.Select((row, age) => new MergeInput(sql, read, row, descending, age)).ToArray();
            var heap = new PriorityQueue<MergeInput, MergeInput>(count, new MergeOrder());
            foreach (var input in inputs) if (!input.Eof) heap.Enqueue(input, input);
            long nextIndex = sql.Scalar("SELECT coalesce(max(idx),-1)+1 FROM " + table("segdir") + " WHERE level=?1", I(level + 1))!.Value.ToInteger();
            AppendableOutput? output = null;
            if (resume && nextIndex > 0 && heap.Count > 0)
            {
                var row = sql.One("SELECT level,idx,start_block,leaves_end_block,end_block,root FROM " + table("segdir") +
                    " WHERE level=?1 AND idx=?2", I(level + 1), I(nextIndex - 1));
                if (row is not null) output = AppendableOutput.Resume(sql, table, row, heap.Peek().Term, nodeSize);
                // A stale hint must not append out-of-order terms to a newer
                // output. Drop the hint and select an ordinary merge again.
                if (output is null) continue;
            }
            output ??= new AppendableOutput(sql, table, level + 1, nextIndex, rows, nodeSize);
            bool preserveDeletes = sql.Scalar("SELECT 1 FROM " + table("segdir") +
                " WHERE level>?1 AND level/1024=?2 LIMIT 1", I(level), I(level / 1024)) is not null;
            if (nextIndex == 1 && resume)
                preserveDeletes = sql.Scalar("SELECT 1 FROM " + table("segdir") +
                    " WHERE level>?1 AND level/1024=?2 LIMIT 1", I(level + 1), I(level / 1024)) is not null;
            var docs = new ArrayBufferWriter<byte>();
            var active = new List<MergeInput>(count);
            var postings = new PriorityQueue<MergeInput, RowPriority>(count, new RowOrder(descending));
            while (heap.Count > 0)
            {
                byte[] term = MergeTerm(heap, active, postings, docs, descending, preserveDeletes);
                if (docs.WrittenCount > 0) output.Append(term, docs.WrittenSpan);
                if (output.Work >= work) break;
            }
            int remaining = 0;
            for (int i = inputs.Length - 1; i >= 0; i--)
            {
                var row = rows[i];
                if (inputs[i].Eof)
                {
                    if (row[2].ToInteger() > 0) sql.Write("DELETE FROM " + table("segments") +
                        " WHERE blockid>=?1 AND blockid<=?2", row[2], I(row[4].ToInteger()));
                    sql.Write("DELETE FROM " + table("segdir") + " WHERE level=?1 AND idx=?2", row[0], row[1]);
                }
                else { TruncateSegment(sql, table, row, inputs[i].Term); remaining++; }
            }
            if (remaining != inputs.Length)
            {
                var ids = sql.Read("SELECT idx FROM " + table("segdir") + " WHERE level=?1 ORDER BY idx", I(level));
                for (int i = 0; i < ids.Count; i++) if (ids[i][0].ToInteger() != i)
                    sql.Write("UPDATE " + table("segdir") + " SET idx=?1 WHERE level=?2 AND idx=?3", I(i), I(level), ids[i][0]);
            }
            if (remaining > 0) { hints.Add((level, remaining)); changedHints = true; }
            output.Finish(remaining > 0);
            work -= 1 + output.Work;
        }
        if (changedHints)
        {
            var encoded = new ArrayBufferWriter<byte>();
            foreach (var hint in hints) { FtsVarint.Write(encoded, (ulong)hint.Level); FtsVarint.Write(encoded, (uint)hint.Count); }
            sql.Write("INSERT OR REPLACE INTO " + table("stat") + " VALUES(1,?1)", SqlValue.FromBlob(encoded.WrittenSpan));
        }
    }

    private sealed class AppendNode(long block)
    {
        internal long Block = block;
        internal readonly ArrayBufferWriter<byte> Bytes = new();
        internal byte[] Key = [];
    }

    private sealed class AppendableOutput
    {
        private const int HeightLimit = 16;
        private readonly ShadowStore _sql;
        private readonly Func<string, string> _table;
        private readonly long _level, _index, _start, _end, _estimate;
        private readonly int _nodeSize;
        private readonly AppendNode[] _nodes;
        private long _leafBytes;
        private bool _unknownSize;
        internal int Work { get; private set; }

        private AppendableOutput(ShadowStore sql, Func<string, string> table, long level, long index,
            long start, long end, long estimate, int nodeSize)
        {
            if (start <= 0 || estimate <= 0 || end < start) throw FtsVarint.Corrupt();
            _sql = sql; _table = table; _level = level; _index = index; _start = start; _end = end;
            _estimate = estimate; _nodeSize = nodeSize;
            _nodes = Enumerable.Range(0, HeightLimit).Select(i => new AppendNode(checked(start + i * estimate))).ToArray();
        }
        internal AppendableOutput(ShadowStore sql, Func<string, string> table, long level, long index,
            IReadOnlyList<SqlValue[]> inputs, int nodeSize)
            : this(sql, table, level, index, NextBlock(sql, table), inputs, nodeSize) { }
        private AppendableOutput(ShadowStore sql, Func<string, string> table, long level, long index,
            long start, IReadOnlyList<SqlValue[]> inputs, int nodeSize)
            : this(sql, table, level, index, start, checked(start + Estimate(inputs) * HeightLimit - 1), Estimate(inputs), nodeSize)
        {
            // A NULL end marker both reserves the range and identifies this
            // as an appendable segment to native SQLite after reopen.
            sql.Write("INSERT INTO " + table("segments") + " VALUES(?1,NULL)", I(_end));
        }
        private static long NextBlock(ShadowStore sql, Func<string, string> table)
            => checked(sql.Scalar("SELECT coalesce(max(blockid),0) FROM " + table("segments"))!.Value.ToInteger() + 1);
        private static long Estimate(IReadOnlyList<SqlValue[]> inputs)
        {
            long pages = 0;
            foreach (var row in inputs)
            {
                long first = row[2].ToInteger(), last = row[3].ToInteger();
                if (first < 0 || last < first) throw FtsVarint.Corrupt();
                pages = checked(pages + 1 + last - first);
            }
            return checked(pages * 2);
        }
        internal static AppendableOutput? Resume(ShadowStore sql, Func<string, string> table,
            SqlValue[] row, ReadOnlySpan<byte> firstTerm, int nodeSize)
        {
            // fts3IncrmergeLoad rejects an absent root before deciding that
            // a hint is stale or that its output is no longer appendable.
            if(row[5].ByteLength==0)throw FtsVarint.Corrupt();
            long start = row[2].ToInteger(), last = row[3].ToInteger(), end = row[4].ToInteger();
            if (start <= 0 || last < start || end < last) return null;
            var marker = sql.One("SELECT block FROM " + table("segments") + " WHERE blockid=?1", I(end));
            if (marker is null || marker[0].Type != StorageClass.Null) return null;
            long estimate = checked((end - start + 1) / HeightLimit);
            var output = new AppendableOutput(sql, table, row[0].ToInteger(), row[1].ToInteger(), start, end, estimate, nodeSize);
            string size = row[4].Cast(Affinity.Text).GetText(); int space = size.IndexOf(' ');
            if (space >= 0 && !long.TryParse(size.AsSpan(space + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out output._leafBytes)) throw FtsVarint.Corrupt();
            if (output._leafBytes == long.MinValue) throw FtsVarint.Corrupt();
            output._leafBytes = Math.Abs(output._leafBytes); output._unknownSize = output._leafBytes == 0;
            byte[] root = row[5].Bytes.ToArray();
            if (root.Length == 0 || root[0] is < 1 or >= HeightLimit) throw FtsVarint.Corrupt();
            int height = root[0];
            FtsVarint.Put(output._nodes[height].Bytes, root);
            for (int i = height; i >= 0; i--)
            {
                var node = output._nodes[i]; var reader = new MergeNodeReader(node.Bytes.WrittenSpan);
                if (reader.Height != i) throw FtsVarint.Corrupt();
                while (reader.Next()) { }
                node.Key = reader.Term.ToArray();
                if (i == 0) break;
                long child = reader.Child;
                if (child < start + (i - 1) * estimate || child >= start + i * estimate) throw FtsVarint.Corrupt();
                output._nodes[i - 1].Block = child;
                var block = sql.Scalar("SELECT block FROM " + table("segments") + " WHERE blockid=?1", I(child)) ?? throw FtsVarint.Corrupt();
                FtsVarint.Put(output._nodes[i - 1].Bytes, block.Bytes);
            }
            if (output._nodes[0].Block != last) throw FtsVarint.Corrupt();
            return firstTerm.SequenceCompareTo(output._nodes[0].Key) > 0 ? output : null;
        }
        private void Write(AppendNode node)
        {
            if (node.Block < _start || node.Block >= _end) throw FtsVarint.Corrupt();
            _sql.Write("INSERT OR REPLACE INTO " + _table("segments") + " VALUES(?1,?2)", I(node.Block), SqlValue.FromBlob(node.Bytes.WrittenSpan));
        }
        internal void Append(byte[] term, ReadOnlySpan<byte> docs)
        {
            var leaf = _nodes[0]; int prefix = CommonPrefix(leaf.Key, term);
            int space = VarintLength(prefix) + VarintLength(term.Length - prefix) + term.Length - prefix + VarintLength(docs.Length) + docs.Length;
            if (leaf.Bytes.WrittenCount > 0 && leaf.Bytes.WrittenCount + (long)space > _nodeSize && leaf.Block + 1 < _start + _estimate)
            {
                Write(leaf); Work++; Push(term.AsSpan(0, prefix + 1));
                leaf.Block++; leaf.Bytes.ResetWrittenCount(); leaf.Key = [];
                space = 1 + VarintLength(term.Length) + term.Length + VarintLength(docs.Length) + docs.Length;
            }
            _leafBytes = checked(_leafBytes + space);
            if (leaf.Bytes.WrittenCount == 0) FtsVarint.Write(leaf.Bytes, 0);
            AppendTerm(leaf.Bytes, leaf.Key, term, docs, true); leaf.Key = term;
        }
        private void Push(ReadOnlySpan<byte> term)
        {
            long pointer = _nodes[0].Block;
            for (int i = 1; i < HeightLimit; i++)
            {
                var node = _nodes[i]; int prefix = CommonPrefix(node.Key, term);
                int size = VarintLength(prefix) + VarintLength(term.Length - prefix) + term.Length - prefix;
                if (node.Key.Length == 0 || node.Bytes.WrittenCount + size <= _nodeSize)
                {
                    if (node.Bytes.WrittenCount == 0) { FtsVarint.Write(node.Bytes, (uint)i); FtsVarint.Write(node.Bytes, (ulong)pointer); }
                    AppendTerm(node.Bytes, node.Key, term, default, false); node.Key = term.ToArray(); return;
                }
                Write(node); node.Bytes.ResetWrittenCount();
                FtsVarint.Write(node.Bytes, (uint)i); FtsVarint.Write(node.Bytes, (ulong)(pointer + 1));
                pointer = node.Block++; node.Key = [];
                if (node.Block >= _start + (i + 1) * _estimate) throw FtsVarint.Corrupt();
            }
            throw FtsVarint.Corrupt();
        }
        internal void Finish(bool incomplete)
        {
            int root = HeightLimit - 1;
            while (root >= 0 && _nodes[root].Bytes.WrittenCount == 0) root--;
            if (root < 0) { _sql.Write("DELETE FROM " + _table("segments") + " WHERE blockid=?1", I(_end)); return; }
            if (root == 0)
            {
                root = 1; FtsVarint.Write(_nodes[1].Bytes, 1); FtsVarint.Write(_nodes[1].Bytes, (ulong)_nodes[0].Block);
            }
            for (int i = 0; i < root; i++) if (_nodes[i].Bytes.WrittenCount != 0) Write(_nodes[i]);
            long bytes = _unknownSize ? 0 : incomplete ? -_leafBytes : _leafBytes;
            // An old writer's missing size must stay missing after resume;
            // an explicit zero would invent metadata for only the new tail.
            SqlValue endBlock = _unknownSize ? I(_end) :
                SqlValue.FromText(_end.ToString(CultureInfo.InvariantCulture) + " " + bytes.ToString(CultureInfo.InvariantCulture));
            _sql.Write("INSERT OR REPLACE INTO " + _table("segdir") + " VALUES(?1,?2,?3,?4,?5,?6)",
                I(_level), I(_index), I(_start), I(_nodes[0].Block), endBlock, SqlValue.FromBlob(_nodes[root].Bytes.WrittenSpan));
            if (bytes > 0) PromoteSegments(_sql, _table, _level, bytes);
        }
    }

    private static int CommonPrefix(ReadOnlySpan<byte> previous, ReadOnlySpan<byte> term)
    {
        int prefix = 0; while (prefix < Math.Min(previous.Length, term.Length) && previous[prefix] == term[prefix]) prefix++;
        if (prefix == term.Length) throw FtsVarint.Corrupt(); return prefix;
    }
    private static int VarintLength(int value)
    { int length = 1; while ((value >>= 7) != 0) length++; return length; }
    private static void AppendTerm(ArrayBufferWriter<byte> buffer, ReadOnlySpan<byte> previous,
        ReadOnlySpan<byte> term, ReadOnlySpan<byte> docs, bool leaf)
    {
        int prefix = CommonPrefix(previous, term);
        if (!previous.IsEmpty) FtsVarint.Write(buffer, (uint)prefix);
        FtsVarint.Write(buffer, (uint)(term.Length - prefix)); FtsVarint.Put(buffer, term[prefix..]);
        if (leaf) { FtsVarint.Write(buffer, (uint)docs.Length); FtsVarint.Put(buffer, docs); }
    }

    private ref struct MergeNodeReader
    {
        private readonly ReadOnlySpan<byte> _bytes;
        private byte[] _term;
        private int _at, _length, _docAt, _docLength;
        internal readonly int Height;
        internal long Child;
        internal ReadOnlySpan<byte> Term => _term.AsSpan(0, _length);
        internal ReadOnlySpan<byte> Docs => _bytes.Slice(_docAt, _docLength);
        internal MergeNodeReader(ReadOnlySpan<byte> bytes)
        {
            _bytes = bytes; _term = new byte[64]; _at = _length = _docAt = _docLength = 0;
            Height = FtsVarint.Int(bytes, ref _at);
            if (Height >= 16) throw FtsVarint.Corrupt();
            Child = Height == 0 ? 0 : checked((long)FtsVarint.Read(bytes, ref _at));
            if (Height > 0 && Child <= 0) throw FtsVarint.Corrupt();
        }
        internal bool Next()
        {
            if (Height > 0 && _length > 0) Child = checked(Child + 1);
            if (_at == _bytes.Length) return false;
            int prefix = _length == 0 ? 0 : FtsVarint.Int(_bytes, ref _at), suffix = FtsVarint.Int(_bytes, ref _at);
            if (prefix > _length || suffix <= 0 || suffix > _bytes.Length - _at ||
                _length > 0 && _bytes.Slice(_at, suffix).SequenceCompareTo(Term[prefix..]) <= 0) throw FtsVarint.Corrupt();
            int length = checked(prefix + suffix);
            if (length > _term.Length) Array.Resize(ref _term, Math.Max(length, _term.Length * 2));
            _bytes.Slice(_at, suffix).CopyTo(_term.AsSpan(prefix)); _at += suffix; _length = length;
            if (Height == 0)
            {
                _docLength = FtsVarint.Int(_bytes, ref _at); _docAt = _at;
                if (_docLength > _bytes.Length - _at) throw FtsVarint.Corrupt(); _at += _docLength;
            }
            return true;
        }
    }

    private static (byte[] Bytes, long Child) TruncateNode(ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> first)
    {
        var reader = new MergeNodeReader(bytes); var output = new ArrayBufferWriter<byte>(); byte[] previous = [];
        long child = 0;
        while (reader.Next())
        {
            if (output.WrittenCount == 0)
            {
                int compare = reader.Term.SequenceCompareTo(first);
                if (compare < 0 || reader.Height > 0 && compare == 0) continue;
                FtsVarint.Write(output, (uint)reader.Height); child = reader.Child;
                if (reader.Height > 0) FtsVarint.Write(output, (ulong)child);
            }
            AppendTerm(output, previous, reader.Term, reader.Docs, reader.Height == 0); previous = reader.Term.ToArray();
        }
        if (output.WrittenCount == 0)
        {
            FtsVarint.Write(output, (uint)reader.Height); child = reader.Child;
            if (reader.Height > 0) FtsVarint.Write(output, (ulong)child);
        }
        return (output.WrittenSpan.ToArray(), child);
    }
    private static void TruncateSegment(ShadowStore sql, Func<string, string> table, SqlValue[] row, ReadOnlySpan<byte> term)
    {
        var root = TruncateNode(row[5].Bytes, term); long child = root.Child, first = 0;
        int height = row[5].Bytes[0];
        while (child != 0)
        {
            if (height-- <= 0 || child < row[2].ToInteger() || child > row[4].ToInteger()) throw FtsVarint.Corrupt();
            var value = sql.Scalar("SELECT block FROM " + table("segments") + " WHERE blockid=?1", I(child)) ?? throw FtsVarint.Corrupt();
            if (value.ByteLength == 0 || value.Bytes[0] != height) throw FtsVarint.Corrupt();
            var trimmed = TruncateNode(value.Bytes, term); first = child;
            sql.Write("UPDATE " + table("segments") + " SET block=?1 WHERE blockid=?2", SqlValue.FromBlob(trimmed.Bytes), I(child));
            child = trimmed.Child;
        }
        if (first != 0) sql.Write("DELETE FROM " + table("segments") + " WHERE blockid>=?1 AND blockid<?2", row[2], I(first));
        sql.Write("UPDATE " + table("segdir") + " SET start_block=?1,root=?2 WHERE level=?3 AND idx=?4",
            I(first), SqlValue.FromBlob(root.Bytes), row[0], row[1]);
    }

    private static SqlValue I(long value) => SqlValue.FromInteger(value);
}
