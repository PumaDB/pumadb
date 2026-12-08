using System.Buffers.Binary;

namespace PumaDB.Extensions;

internal static partial class Fts5Index
{
    // fts5IndexIntegrityCheckSegment validates sparse rowid indexes as well
    // as posting leaves. A forward scan alone never visits these index blobs.
    private static void CheckDoclistIntegrity(ReadSource source, Segment segment, int termPage, bool secure)
    {
        List<ReadOnlyMemory<byte>> roots = [];
        for (int height = 0; ; height++)
        {
            if (height >= 32) throw FtsVarint.Corrupt();
            var node = source.Read(NodeId(height, termPage));
            if (node.IsEmpty) throw source.MissingBlob(NodeId(height, termPage));
            roots.Add(node);
            if ((node.Span[0] & 1) == 0) break;
        }

        int previous = termPage;
        foreach (var entry in Entries(roots.Count - 1, termPage))
        {
            // Zero deltas in the index stand for leaves without new rowids.
            for (int page = previous + 1; page < entry.Page; page++)
            {
                var leaf = Leaf(page);
                if (BinaryPrimitives.ReadUInt16BigEndian(leaf.Span) != 0)
                    throw source.MissingBlob(LeafId(page));
            }
            var bytes = Leaf(entry.Page).Span;
            int at = BinaryPrimitives.ReadUInt16BigEndian(bytes);
            int footer = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
            if (at >= footer) throw source.MissingBlob(LeafId(entry.Page));
            if (!secure || at > 0)
            {
                long rowid = unchecked((long)FtsVarint.Read(bytes[..footer], ref at, true));
                if (rowid < entry.Rowid || !secure && rowid != entry.Rowid)
                    throw source.MissingBlob(LeafId(entry.Page));
            }
            previous = entry.Page;
        }

        long LeafId(int page) => ((long)segment.Id << 37) + page;
        long NodeId(int height, int page) => LeafId(page) + (1L << 36) + ((long)height << 31);
        ReadOnlyMemory<byte> Leaf(int page)
        {
            long id = LeafId(page);
            if (page < segment.First || page > segment.Last) throw source.MissingBlob(id);
            var leaf = source.Read(id);
            if (leaf.Length < 4) throw source.MissingBlob(id);
            int footer = BinaryPrimitives.ReadUInt16BigEndian(leaf.Span[2..]);
            if (footer < 4 || footer > leaf.Length) throw source.MissingBlob(id);
            return leaf;
        }

        IEnumerable<(int Page, long Rowid)> Entries(int height, int page)
        {
            var bytes = page == termPage ? roots[height] : source.Read(NodeId(height, page));
            int at = 1;
            int child = FtsVarint.Int(bytes.Span, ref at, true);
            long rowid = unchecked((long)FtsVarint.Read(bytes.Span, ref at, true));
            while (true)
            {
                if (child < segment.First || child > segment.Last)
                    throw source.MissingBlob(LeafId(child));
                if (height == 0) yield return (child, rowid);
                else foreach (var entry in Entries(height - 1, child)) yield return entry;
                ulong delta;
                do
                {
                    if (at == bytes.Length) yield break;
                    delta = FtsVarint.Read(bytes.Span, ref at, true);
                    if (++child > segment.Last) throw source.MissingBlob(LeafId(child));
                } while (delta == 0);
                long next = unchecked(rowid + (long)delta);
                if (next <= rowid) throw FtsVarint.Corrupt();
                rowid = next;
            }
        }
    }
}
