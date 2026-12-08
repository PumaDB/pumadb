using System.Buffers.Binary;
using PumaDB.Core;
using PumaDB.Values;

namespace PumaDB.Extensions;

internal sealed partial class RtreeTable
{
    public override IEnumerable<string> IntegrityCheck(bool quick)
    {
        var errors = CheckIntegrity();
        return errors.Count == 0 ? [] : [$"In RTree {_schema}.{_name}:\n" + string.Join('\n', errors)];
    }

    internal IReadOnlyList<string> CheckIntegrity()
    {
        // rtreeCheckNode reads raw shadow bytes. The normal cursor validates
        // nodes eagerly and therefore cannot produce a complete damage report.
        var errors = new List<string>();
        var visited = new HashSet<long>();
        long leaves = 0, branches = 0;
        void Report(string message) { if (errors.Count < 100) errors.Add(message); }
        void Visit(long id, int depth, double[]? parent)
        {
            _db.Tick();
            if (!visited.Add(id)) { Report($"Second reference to node {id}"); return; }
            var value = _sql.ScalarModule(ShadowSql(ShadowStatement.Node), I(id));
            if (value is null) { Report($"Node {id} missing from database"); return; }
            var bytes = value.Value.Cast(Affinity.Blob).Bytes;
            if (bytes.Length < 4) { Report($"Node {id} is too small ({bytes.Length} bytes)"); return; }
            if (parent is null)
            {
                depth = BinaryPrimitives.ReadUInt16BigEndian(bytes);
                if (depth > 40) { Report($"Rtree depth out of range ({depth})"); return; }
            }
            int count = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
            if (count > (bytes.Length - 4) / _cellSize)
            {
                Report($"Node {id} is too small for cell count of {count} ({bytes.Length} bytes)");
                return;
            }
            for (int cell = 0, offset = 4; cell < count; cell++, offset += _cellSize)
            {
                long key = BinaryPrimitives.ReadInt64BigEndian(bytes[offset..]);
                double[]? bounds = depth > 0 ? new double[2 * _dimensions] : null;
                for (int dimension = 0; dimension < _dimensions; dimension++)
                {
                    double lo = Coordinate(bytes, offset, 2 * dimension), hi = Coordinate(bytes, offset, 2 * dimension + 1);
                    if (lo > hi) Report($"Dimension {dimension} of cell {cell} on node {id} is corrupt");
                    if (parent is not null && (lo < parent[2 * dimension] || hi > parent[2 * dimension + 1]))
                        Report($"Dimension {dimension} of cell {cell} on node {id} is corrupt relative to parent");
                    if (bounds is not null) { bounds[2 * dimension] = lo; bounds[2 * dimension + 1] = hi; }
                }
                string suffix = depth == 0 ? "rowid" : "parent";
                var mapping = _sql.ScalarModule(ShadowSql(depth == 0 ? ShadowStatement.Rowid : ShadowStatement.Parent), I(key));
                if (mapping is null) Report($"Mapping ({key} -> {id}) missing from %_{suffix} table");
                else if (mapping.Value.ToInteger() != id)
                    Report($"Found ({key} -> {mapping.Value.ToInteger()}) in %_{suffix} table, expected ({key} -> {id})");
                if (depth > 0) { Visit(key, depth - 1, bounds); branches++; }
                else leaves++;
            }
        }
        Visit(1, 0, null);
        foreach (var (suffix, expected) in new[] { ("rowid", leaves), ("parent", branches) })
        {
            long actual = _sql.ScalarModule(new("SELECT count(*) FROM " + Table(suffix)))!.Value.ToInteger();
            if (actual != expected) Report($"Wrong number of entries in %_{suffix} table - expected {expected}, actual {actual}");
        }
        return errors;
    }
}
