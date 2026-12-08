using System.Buffers;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal static partial class Fts4Index
{
    // fts3NodeAddTerm reserves a height byte and a maximum-size child varint.
    // A separator that overflows a node moves up to its parent. The sibling
    // starts empty: it owns the child to the separator's right, not that key.
    private sealed class InteriorWriter(int nodeSize)
    {
        private sealed class Node
        {
            internal readonly ArrayBufferWriter<byte> Bytes = new();
            internal byte[] Previous = [];
            internal int Entries;
        }

        private readonly List<Node> _nodes = [new()];
        private InteriorWriter? _parent;

        internal void Add(byte[] term)
        {
            var node = _nodes[^1];
            int prefix = 0;
            while (prefix < Math.Min(node.Previous.Length, term.Length) && node.Previous[prefix] == term[prefix]) prefix++;
            int suffix = term.Length - prefix;
            if (suffix <= 0) throw FtsVarint.Corrupt();
            long needed = 11L + node.Bytes.WrittenCount + VarintLength(prefix) + VarintLength(suffix) + suffix;
            if (node.Entries != 0 && needed > nodeSize)
            {
                (_parent ??= new(nodeSize)).Add(term);
                _nodes.Add(new());
                return;
            }
            if (node.Entries != 0) FtsVarint.Write(node.Bytes, (uint)prefix);
            FtsVarint.Write(node.Bytes, (uint)suffix);
            FtsVarint.Put(node.Bytes, term.AsSpan(prefix));
            node.Previous = term;
            node.Entries++;
        }

        internal byte[] Finish(ShadowStore sql, string insert, long child, ref long block, bool measure = false, int height = 1)
        {
            if (height > 64) throw FtsVarint.Corrupt();
            long first = checked(block + 1);
            foreach (var node in _nodes)
            {
                var bytes = new ArrayBufferWriter<byte>(node.Bytes.WrittenCount + 11);
                FtsVarint.Write(bytes, (uint)height);
                FtsVarint.Write(bytes, (ulong)child);
                FtsVarint.Put(bytes, node.Bytes.WrittenSpan);
                byte[] blob = bytes.WrittenSpan.ToArray();
                if (_parent is null) return blob;
                sql.Write(insert, SqlValue.FromInteger(checked(++block)), SqlValue.FromOwnedBytes(StorageClass.Blob, blob));
                if (measure) WorkDiagnostics.Count(WorkCounter.MergeOutputBytes, blob.Length);
                child = checked(child + node.Entries + 1);
            }
            return _parent!.Finish(sql, insert, first, ref block, measure, height + 1);
        }
    }
}
