using PumaDB.Schema;
using PumaDB.Core;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // sqlite3VdbeCursorRestore invalidates Column/Rowid after a recursive
    // write. Keep that lifetime on the active input cursor, not on a retained
    // result row: materialized CTEs, sorter records and closed inputs stay owned.
    internal sealed class LiveRowRead(Database database, ResolvedTable target, QueryAccess? path = null)
    {
        private RowPart? _current;
        private long _rowid;
        private SqlValue[]? _indexKey;
        private bool _tableRead, _tableMissing;

        internal bool IsActive(RowPart part) => ReferenceEquals(_current, part);
        internal void Activate(RowPart part, SqlValue[]? indexKey = null)
        {
            _current = part; _rowid = part.RowId; _indexKey = indexKey;
            _tableRead = _tableMissing = false;
            part.NullExtended = false; part.LiveRead = this;
        }
        internal void Deactivate() { _current = null; _indexKey = null; }

        internal void ReadColumn(RowPart part, int column)
        {
            if (!IsActive(part) || path?.Index is null || path.Index.PrimaryKey && target.Table.WithoutRowid ||
                column < 0 || column == target.Table.RowidAlias || path.IndexColumns.Contains(column)) return;
            if(path.ConstantOutputs is { } constants)
                foreach(var output in constants)if(output.Column==column)return;
            // OP_DeferredSeek reports a missing table row if its first Column
            // executes after a callback deleted that entry. A table cursor
            // already read before the callback restores to a NULL row instead.
            if (!_tableRead && _tableMissing) throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
            _tableRead = true;
        }

        internal void Refresh(RowPart part)
        {
            if (!IsActive(part)) return;
            var table = target.Table; var tree = target.Schema.Tree;
            var encoding = tree.Encoding;
            SqlValue[]? values;
            if (table.WithoutRowid)
            {
                var key = table.PrimaryKey!.Columns.Select(t =>
                    _indexKey is not null && path is not null
                        ? _indexKey[Array.IndexOf(path.IndexColumns, table.RequireColumn(t.ColumnName!))]
                        : part.Values[table.RequireColumn(t.ColumnName!)]).ToArray();
                var record = tree.SeekIndex(table.RootPage, key, TableFields(table));
                values = record is null ? null : database.DecodeRow(table, record, 0, encoding);
            }
            else values = tree.TryBorrowTableRecord(table.RootPage, _rowid, out var record)
                ? database.DecodeRow(table, record, _rowid, encoding) : null;

            if (values is null) Array.Clear(part.Values);
            else values.CopyTo(part.Values, 0);
            _tableMissing = values is null;
            part.NullExtended = values is null;

            // A secondary index and its deferred table cursor have separate
            // identities. Moving an indexed key invalidates only columns read
            // from that old index entry; the table row can still exist.
            if (path?.Index is { } index && !(table.WithoutRowid && index.PrimaryKey) && _indexKey is not null)
            {
                var record = tree.SeekIndex(index.RootPage, _indexKey, path.Fields);
                var cells = record is null ? null : RecordCodec.Decode(record, encoding);
                for (int i = 0; i < path.IndexColumns.Length; i++)
                    if (path.IndexColumns[i] is int column && column >= 0)
                        part.Values[column] = cells is null ? SqlValue.Null : table.Columns[column].Affinity==Affinity.Real && cells[i].Type==StorageClass.Integer
                            ? SqlValue.FromReal(cells[i].Integer) : cells[i];
                // wherePartIdxExpr guards its constant only for a nullable
                // outer input. An ordinary input still reads the constant
                // after a callback deletes its current index entry.
                if(path.ConstantOutputs is { } constants)
                    foreach(var output in constants)part.Values[output.Column]=
                        cells is null && path.Source.Join=="LEFT"?SqlValue.Null:output.Value;
                if (!table.WithoutRowid)
                {
                    part.NullExtended = cells is null;
                    if (table.RowidAlias >= 0) part.Values[table.RowidAlias] = cells is null ? SqlValue.Null : SqlValue.FromInteger(_rowid);
                }
            }
        }
    }

    internal void RefreshLiveReads(SqlRow? row)
    {
        for (; row is not null; row = row.Outer)
            foreach (var part in row.Parts) part.LiveRead?.Refresh(part);
    }

    private static IEnumerable<SqlRow> LiveAccessIterator(IEnumerable<SqlRow> input, LiveRowRead read)
    {
        try
        {
            foreach (var row in input)
            {
                if (!read.IsActive(row.Parts[0])) read.Activate(row.Parts[0]);
                try { yield return row; }
                finally { read.Deactivate(); }
            }
        }
        finally { read.Deactivate(); }
    }
}
