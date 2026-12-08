using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Extensions;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // SQLITE_TEST's fts5_structure table reads the real segment directory.
    private sealed class FtsStructureModule : VirtualTableModule
    {
        public override bool EponymousOnly => true;
        public override VirtualTable Connect(VirtualTableContext context, IReadOnlyList<string> arguments) => new FtsStructureTable();
    }

    private sealed class FtsStructureTable : VirtualTable
    {
        public override string Declaration => "CREATE TABLE x(level,segment,merge,segid,leaf1,leaf2,loc1,loc2,npgtombstone,nentrytombstone,nentry,struct HIDDEN)";
        public override void BestIndex(VirtualIndexInfo info)
        {
            foreach (var constraint in info.Constraints)
                if (constraint.Column == 11 && constraint.Operator == VirtualConstraintOperator.Equal && constraint.Usable)
                {
                    constraint.ArgumentIndex = 1;
                    constraint.Omit = true;
                    info.EstimatedCost = info.EstimatedRows = 100;
                    return;
                }
            throw new EngineException(ResultCode.Constraint, "structure argument required");
        }
        public override VirtualTableCursor Open() => new FtsStructureCursor();
    }

    private sealed class FtsStructureCursor : VirtualTableCursor
    {
        private readonly List<long[]> _rows = [];
        private int _at;
        public override bool Eof => _at >= _rows.Count;
        public override long RowId => _at;
        public override SqlValue Column(int ordinal) => ordinal == 11 ? SqlValue.Null : SqlValue.FromInteger(_rows[_at][ordinal]);
        public override void Next() => _at++;
        public override void Filter(int indexNumber, string? indexString, IReadOnlyList<VirtualTableArgument> arguments)
        {
            _rows.Clear(); _at = 0;
            var structure = Fts5Index.DecodeStructure(arguments[0].Value.Bytes);
            int previous = -1, offset = 0;
            foreach (var segment in structure.Segments)
            {
                if (segment.Level != previous) { previous = segment.Level; offset = 0; }
                _rows.Add([segment.Level, offset, offset < structure.Merges![segment.Level] ? 1 : 0,
                    segment.Id, segment.First, segment.Last, unchecked((long)segment.Origin1), unchecked((long)segment.Origin2),
                    segment.Tombstones, unchecked((long)segment.Deleted), unchecked((long)segment.Entries)]);
                offset++;
            }
        }
        public override void Dispose() => _rows.Clear();
    }
}
