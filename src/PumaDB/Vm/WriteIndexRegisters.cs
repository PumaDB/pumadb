using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.Vm;

internal sealed class WriteIndexRegisters(IndexDefinition index, IndexStorageLayout layout, ProjectionProgram? expressions = null, ProjectionProgram? predicate = null)
{
    internal sealed record Templates(IndexStorageLayout Layout, ProjectionProgram? Expressions, ProjectionProgram? Predicate, bool Supported);
    internal IndexDefinition Index => index;
    internal KeyField[] Fields => layout.Fields;
    internal SqlValue[] Values { get; } = new SqlValue[layout.Fields.Length];
    private byte[]? _record;
    private int _length;
    internal ReadOnlySpan<byte> Record => _record.AsSpan(0, _length);
    internal bool Changed;
    internal bool Included = true;
    // OLD/NEW retain separate key values but evaluate sequentially. Reuse this
    // statement's pure expression scratch; never share it across statements.
    internal WriteIndexRegisters PreviousFrame() => new(index,layout,expressions,predicate);
    internal void Load(ReadOnlySpan<SqlValue> row, long rowid, TextEncoding encoding, int maximumBytes)
    {
        LoadValues(row, rowid);
        _length = Included ? RecordCodec.EncodeBuffer(Values, encoding, maximumBytes, ref _record) : 0;
    }
    internal void LoadValues(ReadOnlySpan<SqlValue> row, long rowid)
    {
        Included = true;
        if (predicate is not null)
        {
            predicate.Start([]); row.CopyTo(predicate.Columns); predicate.SetRowid(rowid);
            Included = ExpressionRuntime.Truth(predicate.EvaluateValues()[0]) == true;
            if (!Included) return;
        }
        if (expressions is not null)
        {
            expressions.Start([]); row.CopyTo(expressions.Columns); expressions.SetRowid(rowid);
            expressions.EvaluateValues().CopyTo(Values);
        }
        else for (int i = 0; i < layout.Columns.Length; i++) Values[i] = row[layout.Columns[i]];
        Values[^1] = SqlValue.FromInteger(rowid);
        layout.CompactReals(Values);
    }
    internal bool SameValues(WriteIndexRegisters other)
    {
        if (Included != other.Included) return false;
        if (!Included) return true;
        for (int i = 0; i < Values.Length; i++)
        {
            ref readonly SqlValue a = ref Values[i]; ref readonly SqlValue b = ref other.Values[i];
            if (a.Type != b.Type) return false;
            bool same = a.Type switch
            {
                StorageClass.Null => true,
                StorageClass.Integer => a.Integer == b.Integer,
                StorageClass.Real => BitConverter.DoubleToInt64Bits(a.Real) == BitConverter.DoubleToInt64Bits(b.Real),
                StorageClass.Text => a.Encoding == b.Encoding && a.Bytes.SequenceEqual(b.Bytes),
                _ => a.Bytes.SequenceEqual(b.Bytes),
            };
            if (!same) return false;
        }
        return true;
    }
    internal bool HasNull()
    {
        for (int i = 0; i < index.Terms.Count; i++) if (Values[i].Type == StorageClass.Null) return true;
        return false;
    }
    internal void Clear() { SqlValue.ClearRegisters(Values); expressions?.Clear(); predicate?.Clear(); _length = 0; if (_record is { Length: > 65536 }) _record = null; }
    internal static WriteIndexRegisters[]? TryCreate(ResolvedTable target, int[]? changedColumns = null, bool allowExpressions = false)
    {
        List<WriteIndexRegisters> indexes = [];
        bool rowidChanges = changedColumns is null || changedColumns.Any(column => column < 0 || column == target.Table.RowidAlias);
        foreach (var index in target.Schema.Catalog.Indexes.Values)
        {
            if (!SchemaNames.Equal(index.TableName, target.Table.Name)) continue;
            if (index.Conflict == ConflictAction.Replace) return null;
            IndexStorageLayout layout = Database.IndexLayout(index, target.Table);
            if(!rowidChanges)
            {
                // Do this before compiling index expressions: an untouched
                // callback expression needs neither registers nor invocation.
                var referenced=Database.IndexReferencedColumns(index,layout);bool affected=false;
                foreach(int column in changedColumns!)if(referenced[column]){affected=true;break;}
                if(!affected)continue;
            }
            ProjectionProgram? expressions = null, predicate = null;
            bool needsExpressions = layout.Columns.Any(column => column < 0);
            if (index.WhereSql is not null || needsExpressions)
            {
                if (!allowExpressions) return null;
                if (index.WritePrograms is not { } templates || !ReferenceEquals(templates.Layout, layout))
                {
                    var expr = needsExpressions ? ProjectionProgram.TryCreate(index.Terms.Select(term => Parse(term.ExpressionSql)).ToArray(), target.Table, template:true,encoding:target.Schema.EncodingCache) : null;
                    var pred = index.WhereSql is not null ? ProjectionProgram.TryCreate([Parse(index.WhereSql)], target.Table, template:true,encoding:target.Schema.EncodingCache) : null;
                    index.WritePrograms = templates = new(layout, expr, pred, (!needsExpressions || expr is not null) && (index.WhereSql is null || pred is not null));
                }
                if (!templates.Supported) return null;
                expressions = templates.Expressions?.CloneRegisters(); predicate = templates.Predicate?.CloneRegisters();
            }
            indexes.Add(new(index, layout, expressions, predicate));
        }
        return indexes.ToArray();
        static SqlExpression Parse(string sql)
        { var parsed = SqlParser.ParseForExecution("SELECT " + sql); int at = 1; return ExpressionParser.Parse(parsed.Tokens, ref at); }
    }
}
