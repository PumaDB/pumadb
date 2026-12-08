using System.Runtime.CompilerServices;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

internal sealed record ResolvedTable(DatabaseSchema Schema, TableDefinition Table, ViewDefinition? View = null)
{
    internal VirtualBinding? Virtual;
    internal SqlColumnSymbol[]? Symbols;
    internal SqlColumnSymbol[]? AliasSymbols;
    internal bool PlannerUsed;
    internal Database.PlannerTableMetadata? PlannerMetadata;
    internal Database.TriggerBindings? Triggers;
    internal Database.ForeignChildBindings? ForeignChildren;
    internal SelectPlan? ViewQuery;
}

public sealed partial class Database
{
    private readonly Dictionary<string, (SqlExpression Value, SqlExpression Predicate)> _expressions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _resolvingViews = new(SchemaNames.Comparer);
    private string? _viewSchema;
    internal ResolvedTable ResolveTable(QualifiedName name)
    {
        string? selected = name.Schema ?? (_viewSchema is not null && _viewSchema != "temp" ? _viewSchema
            : _viewSchema is null ? TriggerSchema : null);
        if(selected is null)
        {
            if(SchemaNames.Equal(name.Name,"sqlite_temp_schema") || SchemaNames.Equal(name.Name,"sqlite_temp_master"))selected="temp";
            else if(SchemaNames.Equal(name.Name,"sqlite_schema") || SchemaNames.Equal(name.Name,"sqlite_master"))selected="main";
        }
        if(selected is not null && SchemaNames.Equal(selected,"temp"))SchemaForCreate("temp",true,pragma:true);
        ResolvedTable? result;
        if (selected is not null)
        {
            result = Schemas.TryGetValue(selected,out var selectedSchema)?TryResolveTable(selectedSchema,name):null;
            if (result is not null) return result;
        }
        else
        {
            if (Schemas.Count == 1)
            {
                result = TryResolveTable(_main, name);
                return result ?? throw new EngineException(ResultCode.Error, "no such table: " + name.Name);
            }
            if (Schemas.TryGetValue("temp", out DatabaseSchema? temp) && (result = TryResolveTable(temp, name)) is not null) return result;
            if (Schemas.TryGetValue("main", out DatabaseSchema? main) && (result = TryResolveTable(main, name)) is not null) return result;
            foreach (DatabaseSchema schema in Schemas.Values)
                if (schema.Name is not ("temp" or "main") && (result = TryResolveTable(schema, name)) is not null) return result;
        }
        throw new EngineException(ResultCode.Error, "no such table: " + (selected is null ? name.Name : selected + "." + name.Name));
    }
    private ResolvedTable? TryResolveTable(DatabaseSchema schema, QualifiedName name)
    {
        if (_bindingLoadedSchema) schema.EnsureLoaded(); else schema.Refresh();
        schema.ValidateEncoding();
        if (SchemaNames.Equal(name.Name, "sqlite_schema") || SchemaNames.Equal(name.Name, "sqlite_master") || schema.Name=="temp" && (SchemaNames.Equal(name.Name, "sqlite_temp_master") || SchemaNames.Equal(name.Name,"sqlite_temp_schema")))
        {
            // SQLite retains the schema table's fixed columns with the
            // loaded catalog. PRAGMA enumeration must not parse its CREATE
            // TABLE again for every filter. Refresh invalidates this owner.
            if(schema.SchemaTable is { } existing){WorkDiagnostics.Count(WorkCounter.SchemaTableCacheHits);return existing;}
            WorkDiagnostics.Count(WorkCounter.SchemaTableParses);
            var definition = TableDefinition.Parse("CREATE TABLE sqlite_schema(type TEXT,name TEXT,tbl_name TEXT,rootpage INT,sql TEXT)");
            definition.RootPage = 1; return schema.SchemaTable=new(schema, definition);
        }
        if(schema.Catalog.VirtualTables.Count!=0 && schema.Catalog.VirtualTables.TryGetValue(name.Name,out var virtualDefinition)) return ConnectVirtual(schema,virtualDefinition);
        if (schema.Catalog.Tables.TryGetValue(name.Name, out var table))
        {
            if (!schema.ResolvedTables.TryGetValue(table, out var resolved))
            {
                if (WritableSchema && !Defensive && !SchemaNameValidation)
                    SqlSemanticValidator.RecoverGeneratedExpressions(this, table, schema.Name);
                schema.ResolvedTables.Add(table, resolved = new(schema, table));
            }
            return resolved;
        }
        if (schema.Catalog.Views.TryGetValue(name.Name, out var view))
        {
            if(!ViewsEnabled && schema.Name!="temp")throw new EngineException(ResultCode.Error,"access to view \""+view.Name+"\" prohibited");
            string identity = schema.Name + "\0" + view.Name;
            if (!_resolvingViews.Add(identity)) throw new EngineException(ResultCode.Error, "view " + view.Name + " is circularly defined");
            string? previousViewSchema = _viewSchema; _viewSchema = schema.Name;
            string? previousAuthorization=AuthorizationContext;AuthorizationContext=view.Name;
            try
            {
                if (!RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw new EngineException(ResultCode.Error, "view resolution stack limit reached");
                int limit = Limits[LimitCategory.ParserDepth];
                if (limit > 0 && _resolvingViews.Count > limit) throw new EngineException(ResultCode.Error, "Recursion limit");
                int expressionLimit=Limits[LimitCategory.ExpressionDepth];
                if(!view.ColumnsResolved && expressionLimit>0 && _resolvingViews.Count>=expressionLimit)
                    throw new EngineException(ResultCode.Error,"VIEWs and/or subqueries nested too deep");
                var parsed = SqlParser.ParseForExecution(view.SelectSql, Limits);
                // A referenced view owns a different SQL token coordinate
                // space from the schema object currently being renamed.
                var observer=ExpressionParser.NameObserver;ExpressionParser.NameObserver=null;
                SqlProgram program;
                try{program=SqlCompiler.Compile(this,parsed);}
                finally{ExpressionParser.NameObserver=observer;}
                string[] columns = view.Columns.Count == 0 ? program.ColumnNames : view.Columns.ToArray();
                if (program.Command is not SelectCommand select) throw new EngineException(ResultCode.Error, "view does not contain an executable SELECT");
                if (columns.Length != select.Plan.Columns.Length) throw new EngineException(ResultCode.Error, $"expected {columns.Length} columns for '{view.Name}' but got {select.Plan.Columns.Length}");
                var sources = select.Plan.Sources.Select(source => new RowPart(SourceTable(source), source.Alias, 0, [])).ToArray();
                var metadata = new SqlRow(sources);
                var compoundTable=select.Plan.Compounds.Length!=0 || select.Plan.Values is {Length:>1}?SqlSemanticValidator.ResultTable(this,select.Plan,view.Name,null,null):null;
                var usedNames = new HashSet<string>(SchemaNames.Comparer);
                var definitions = columns.Select((column, i) => new ColumnDefinition
                {
                    Name = UniqueName(column), DeclaredType = compoundTable?.Columns[i].DeclaredType??ViewType(select.Plan.Columns[i], metadata),
                    NoExpressionAffinity=compoundTable?.Columns[i].NoExpressionAffinity??ExpressionRuntime.AffinityOf(select.Plan.Columns[i],metadata)is null,
                    Collation = CollationCallbacks.Name(ExpressionRuntime.CollationOf(select.Plan.Columns[i], metadata)),
                    BoundCollation = ExpressionRuntime.CollationOf(select.Plan.Columns[i], metadata)
                }).ToArray();
                string UniqueName(string column)
                {
                    string unique = column;
                    for (int suffix = 1; !usedNames.Add(unique); suffix++) unique = column + ":" + suffix;
                    return unique;
                }
                view.ColumnsResolved=true;
                return new(schema, new TableDefinition { Name = view.Name, Sql = view.Sql, Columns = definitions,WithoutRowid=true }, view){ViewQuery=select.Plan};
            }
            finally { AuthorizationContext=previousAuthorization;_viewSchema = previousViewSchema; _resolvingViews.Remove(identity); }
        }
        if(FindModule(name.Name,out var module) && (module.Eponymous || module.EponymousOnly))
            return ConnectVirtual(schema,new(name.Name,"",name.Name,[]));
        return null;
    }
    private static string ViewType(SqlExpression expression, SqlRow metadata)
    {
        if (expression is CollateExpression collate) return ViewType(collate.Operand, metadata);
        if (expression is CastExpression cast) return cast.TypeName;
        if (expression is not NameExpression name) return "";
        foreach (var source in metadata.Parts)
        {
            if (name.Parts.Count > 1 && !SchemaNames.Equal(name.Parts[^2], source.Alias)) continue;
            int column = source.Table.FindColumn(name.Parts[^1]);
            if (column >= 0) return source.Table.Columns[column].DeclaredType;
        }
        return metadata.GetAffinity(name.Parts) switch { Affinity.Integer => "INTEGER", Affinity.Real => "REAL", Affinity.Numeric => "NUMERIC", Affinity.Text => "TEXT", _ => "" };
    }
    internal List<SqlRow> ReadRows(ResolvedTable resolved, string? alias = null, SqlRow? outer = null)
    {
        if(resolved.Virtual is not null) return ReadVirtualRows(resolved,alias,outer);
        MarkSchemaRead(resolved.Schema);
        TableDefinition table = resolved.Table; BtreeDatabase tree = resolved.Schema.Tree;
        if (resolved.View is not null)
        {
            string? previousViewSchema = _viewSchema; _viewSchema = resolved.Schema.Name;
            string? previousAuthorization=AuthorizationContext;AuthorizationContext=resolved.View.Name;
            try
            {
                var program = SqlCompiler.Compile(this, SqlParser.ParseForExecution(resolved.View.SelectSql, Limits));
                if (program.Command is not SelectCommand query) throw new EngineException(ResultCode.Error, "view does not contain an executable SELECT");
                return SelectRows(query.Plan, [], outer).Select((r, i) => SqlRow.Single(table, i + 1, WithoutSubtypes(r), alias, outer)).ToList();
            }
            finally { AuthorizationContext=previousAuthorization;_viewSchema = previousViewSchema; }
        }
        TextEncoding encoding = tree.Encoding;
        List<SqlRow> result;
        if (table.WithoutRowid)
        {
            var records = tree.ReadIndex(table.RootPage, TableFields(table));
            result = new(records.Count);
            foreach (byte[] record in records)
            { Tick(); SqlValue[] values = DecodeRow(table, record, 0, encoding); result.Add(SqlRow.Single(table, 0, values, alias, outer)); }
        }
        else
        {
            var records = tree.ReadTable(table.RootPage);
            result = new(records.Count);
            foreach (BtreeRow row in records)
            { Tick(); SqlValue[] values = DecodeRow(table, row.Record, row.RowId, encoding); result.Add(SqlRow.Single(table, row.RowId, values, alias, outer)); }
        }
        return result;
    }
    internal SqlValue[] DecodeRow(TableDefinition table, ReadOnlySpan<byte> record, long rowid, TextEncoding encoding)
    {
        if(record.Length>Limits.ValueLength)throw new EngineException(ResultCode.TooBig,"string or blob too big");
        SqlValue[] values = RecordCodec.Decode(record, encoding);
        if (!table.WithoutRowid && values.Length == table.Columns.Count)
        {
            // Complete ordinary rowid records already have logical column order.
            // Keep their owned cells instead of copying into a second row array.
            for (int i = 0; i < values.Length; i++)
                if (table.Columns[i].GeneratedSql is not null) return DecodeRowWithExpressions(table, values, rowid);
            for (int i = 0; i < values.Length; i++)
                if (values[i].Type == StorageClass.Integer && table.Columns[i].Affinity == Affinity.Real)
                    values[i] = SqlValue.FromReal(values[i].Integer);
            if (table.RowidAlias >= 0) values[table.RowidAlias] = SqlValue.FromInteger(rowid);
            return values;
        }
        return DecodeRowWithExpressions(table, values, rowid);
    }
    private SqlValue[] DecodeRowWithExpressions(TableDefinition table, SqlValue[] values, long rowid)
        => RowConstraints.FromStored(table, values, rowid, (sql, row) => EvalSql(sql, SqlRow.Single(table, rowid, row), [],pure:true,generated:true));
    internal SqlValue EvalSql(string sql, SqlRow? row, SqlValue[] bindings,bool pure=false,bool predicate=false,bool generated=false)
    {
        if(!pure)return ExpressionRuntime.Evaluate(this,ParsedExpression(sql,predicate),row,bindings);
        var prior=PureContext;bool priorTemporary=PureTemporarySchema;
        PureContext=predicate?PureFunctionContext.Check:generated?PureFunctionContext.GeneratedColumn:PureFunctionContext.Index;
        PureTemporarySchema=row?.Parts is {Length:>0} parts && parts[0].Table.TemporarySchema;
        try{return ExpressionRuntime.Evaluate(this,ParsedExpression(sql,predicate),row,bindings);}
        finally{PureContext=prior;PureTemporarySchema=priorTemporary;}
    }
    private SqlExpression ParsedExpression(string sql,bool predicate=false)
    {
        if (!_expressions.TryGetValue(sql, out var expression))
        {
            var parsed = SqlParser.ParseForExecution("SELECT " + sql); int index = 1;
            var value = ExpressionParser.Parse(parsed.Tokens, ref index);
            // Cached schema expressions bypass SELECT name binding. Resolve
            // their explicit COLLATE nodes on this connection before publishing
            // the tree; registration changes clear this connection-owned cache.
            if (parsed.Tokens.Any(token => token.Kind == SqlTokenKind.COLLATE)) BindExpressionCollations(value);
            expression = (value, SimplifyCheckPredicate(value)); _expressions[sql] = expression;
        }
        return predicate ? expression.Predicate : expression.Value;
    }
    private void BindExpressionCollations(SqlExpression expression)
    {
        if (expression is CollateExpression collate) collate.BoundCollation = ResolveCollation(collate.Collation);
        foreach (var child in QueryChildren(expression)) BindExpressionCollations(child);
    }
    internal static KeyField[] TableFields(TableDefinition table)
    {
        if (table.StorageKeyFields is { } existing) return existing;
        int[] order = table.StorageOrder;
        var keys = new KeyField[order.Length];
        for (int i = 0; i < order.Length; i++)
        {
            IndexTerm? term = i < table.PrimaryKey!.Columns.Count ? table.PrimaryKey.Columns[i] : null;
            keys[i] = new(term?.ResolvedCollation ?? table.Columns[order[i]].ResolvedCollation, term?.Descending ?? false);
        }
        return table.StorageKeyFields = keys;
    }
    internal SqlValue[] IndexValues(IndexDefinition index, TableDefinition table, SqlRow row)
    {
        IndexStorageLayout layout = IndexLayout(index, table);
        var key = new SqlValue[layout.Fields.Length];
        for (int i = 0; i < layout.Columns.Length; i++)
            key[i] = layout.Columns[i] >= 0 ? row.Values[layout.Columns[i]] : EvalSql(index.Terms[i].ExpressionSql, row, [],pure:true);
        int offset = layout.Columns.Length;
        if (!table.WithoutRowid) key[offset] = SqlValue.FromInteger(row.RowId);
        else foreach (int column in layout.Suffix) key[offset++] = row.Values[column];
        layout.CompactReals(key);
        return key;
    }
    internal static KeyField[] IndexFields(IndexDefinition index, TableDefinition table) => IndexLayout(index, table).Fields;
    internal static IndexStorageLayout IndexLayout(IndexDefinition index, TableDefinition table)
    {
        if (index.StorageLayout is { } existing && ReferenceEquals(existing.Table, table) && ReferenceEquals(existing.Terms, index.Terms)) return existing;
        int[] columns = new int[index.Terms.Count];
        var fields = new KeyField[IndexFieldCount(index, table)];
        for (int i = 0; i < index.Terms.Count; i++)
        {
            IndexTerm term = index.Terms[i]; columns[i] = term.ColumnName is string name ? table.FindColumn(name) : -1;
            fields[i] = new(term.ResolvedCollation, term.Descending);
        }
        int offset = index.Terms.Count;
        int[] suffix = table.WithoutRowid ? new int[fields.Length - offset] : [];
        IndexTerm[]? searchTerms=suffix.Length==0?null:new IndexTerm[fields.Length];
        if(searchTerms is not null)for(int i=0;i<index.Terms.Count;i++)searchTerms[i]=index.Terms[i];
        if (table.WithoutRowid) for (int i = 0; i < table.PrimaryKey!.Columns.Count; i++)
        {
            IndexTerm pk = table.PrimaryKey.Columns[i];
            if (!IncludesPrimaryKey(index, pk))
            {
                suffix[offset - index.Terms.Count] = table.RequireColumn(pk.ColumnName!);
                searchTerms![offset]=pk;
                fields[offset++] = new(pk.ResolvedCollation, pk.Descending);
            }
        }
        // Immutable for this table/term identity, just like the comparison fields.
        // Reusing the complete map avoids reconstructing it for every join path.
        int[] recordColumns=table.WithoutRowid?[..columns,..suffix]:[..columns,table.RowidAlias];
        int realCount = 0;
        foreach (int column in recordColumns)
            if (column >= 0 && table.Columns[column].Affinity == Affinity.Real) realCount++;
        int[] realColumns = realCount == 0 ? [] : new int[realCount];
        for (int ordinal = 0, at = 0; ordinal < recordColumns.Length && at < realCount; ordinal++)
            if (recordColumns[ordinal] >= 0 && table.Columns[recordColumns[ordinal]].Affinity == Affinity.Real)
                realColumns[at++] = ordinal;
        return index.StorageLayout = new(table, index.Terms, columns, suffix, fields, recordColumns)
            {
                SearchTerms=searchTerms??index.Terms,
                RealColumns=realColumns
            };
    }
    private static int IndexFieldCount(IndexDefinition index, TableDefinition table)
    {
        if (!table.WithoutRowid) return index.Terms.Count + 1;
        int count = index.Terms.Count;
        for (int i = 0; i < table.PrimaryKey!.Columns.Count; i++)
            if (!IncludesPrimaryKey(index, table.PrimaryKey.Columns[i])) count++;
        return count;
    }
    private static bool IncludesPrimaryKey(IndexDefinition index, IndexTerm primary)
    {
        for (int i = 0; i < index.Terms.Count; i++)
        {
            IndexTerm term = index.Terms[i];
            if (term.ColumnName is not null && SchemaNames.Equal(term.ColumnName, primary.ColumnName!) && SchemaNames.Equal(term.Collation, primary.Collation)) return true;
        }
        return false;
    }
    internal void WriteRow(ResolvedTable table, SqlRow row, bool recordForeignKeys = true)
    {
        EnlistWrite(table.Schema);
        BtreeDatabase tree = table.Schema.Tree;
        TextEncoding encoding = tree.Encoding;
        byte[] record = RecordCodec.EncodeStored(row.Values, table.Table.StorageOrder, table.Table.RowidAlias, encoding, Limits[LimitCategory.Length], table.Table.StoredRealAffinities);
        if (table.Table.WithoutRowid) tree.InsertIndex(table.Table.RootPage, record, TableFields(table.Table));
        else tree.UpsertTable(table.Table.RootPage, row.RowId, record);
        foreach (IndexDefinition index in table.Schema.Catalog.Indexes.Values)
        {
            if (!SchemaNames.Equal(index.TableName, table.Table.Name)) continue;
            if (index.WhereSql is not null && ExpressionRuntime.Truth(EvalSql(index.WhereSql, row, [],pure:true)) != true) continue;
            SqlValue[] key = IndexValues(index, table.Table, row);
            tree.InsertIndex(index.RootPage, RecordCodec.Encode(key, encoding), key, IndexFields(index, table.Table));
        }
        MarkRowChanged(table.Schema, table.Table.Name, row.RowId);
        if (recordForeignKeys && ForeignKeys && table.Table.ForeignKeys.Count != 0) ActiveWriteScope?.RecordForeignKeyRow(table, row);
    }
    internal void DeleteRow(ResolvedTable table, SqlRow row)
    {
        EnlistWrite(table.Schema);
        BtreeDatabase tree = table.Schema.Tree;
        TextEncoding encoding = tree.Encoding;
        DeleteRowIndexes(table, row, encoding);
        if (table.Table.WithoutRowid)
        {
            var fields = TableFields(table.Table);
            byte[] record = RecordCodec.EncodeStored(row.Values, table.Table.StorageOrder, table.Table.RowidAlias, encoding, Limits[LimitCategory.Length], table.Table.StoredRealAffinities);
            if (!tree.DeleteIndex(table.Table.RootPage, record, fields))
            {
                // ALTER ADD COLUMN may leave a shorter physical record. The
                // logical row includes defaults; locate its original bytes by PK.
                var key = table.Table.PrimaryKey!.Columns.Select(c => row.Values[table.Table.RequireColumn(c.ColumnName!)]).ToArray();
                var cursor = tree.CreateIndexReadCursor(table.Table.RootPage, fields);
                if (cursor.Seek(key) && BtreeRecordComparer.CompareValidatedValues(cursor.CurrentRecord(), key, fields, encoding, prefixOnly: true) == 0)
                {
                    byte[] stored = cursor.CurrentRecord().ToArray();
                    tree.DeleteIndex(table.Table.RootPage, stored, fields);
                }
            }
        }
        else tree.DeleteTable(table.Table.RootPage, row.RowId);
        MarkRowChanged(table.Schema, table.Table.Name, row.RowId);
    }
    private void DeleteRowIndexes(ResolvedTable table, SqlRow row, TextEncoding encoding)
    {
        foreach (IndexDefinition index in table.Schema.Catalog.Indexes.Values)
        {
            if (!SchemaNames.Equal(index.TableName, table.Table.Name)) continue;
            if (index.WhereSql is not null && ExpressionRuntime.Truth(EvalSql(index.WhereSql, row, [],pure:true)) != true) continue;
            SqlValue[] key = IndexValues(index, table.Table, row);
            var fields=IndexFields(index,table.Table);
            if(!table.Schema.Tree.DeleteIndex(index.RootPage,RecordCodec.Encode(key,encoding),key,fields))
                DeleteStaleIndexKey(table,index,key,fields);
        }
    }
    internal void ReplaceRow(ResolvedTable table, SqlRow original, SqlRow current,string[]? updatedColumns=null)
    {
        if (!table.Table.WithoutRowid && original.RowId == current.RowId)
        {
            EnlistWrite(table.Schema);
            var tree=table.Schema.Tree;var encoding=tree.Encoding;
            foreach(var index in table.Schema.Catalog.Indexes.Values)
            {
                if(!SchemaNames.Equal(index.TableName,table.Table.Name))continue;
                if(updatedColumns is not null && !IndexAffectedByUpdate(index,table.Table,updatedColumns))continue;
                bool wasIncluded=index.WhereSql is null || ExpressionRuntime.Truth(EvalSql(index.WhereSql,original,[],pure:true))==true;
                bool included=index.WhereSql is null || ExpressionRuntime.Truth(EvalSql(index.WhereSql,current,[],pure:true))==true;
                if(!wasIncluded && !included)continue;
                var previous=wasIncluded?IndexValues(index,table.Table,original):null;
                var next=included?IndexValues(index,table.Table,current):null;
                byte[]? oldRecord=previous is null?null:RecordCodec.Encode(previous,encoding);
                byte[]? record=next is null?null:RecordCodec.Encode(next,encoding);
                // insert.c's index-key comparison also applies to generic
                // UPDATEs. Preserve exact stored types/bytes; unchanged
                // expression keys need no delete/reinsert or dirty WAL page.
                if(oldRecord is not null && record is not null && oldRecord.AsSpan().SequenceEqual(record))continue;
                var fields=IndexFields(index,table.Table);
                if(previous is not null && next is not null && tree.TryReplaceEncodedIndex(index.RootPage,previous,record!,next,fields))continue;
                if(previous is not null && !tree.DeleteIndex(index.RootPage,oldRecord!,previous,fields))
                    DeleteStaleIndexKey(table,index,previous,fields);
                if(next is not null)tree.InsertIndex(index.RootPage,record!,next,fields);
            }
            tree.UpsertTable(table.Table.RootPage,current.RowId,RecordCodec.EncodeStored(current.Values,table.Table.StorageOrder,
                table.Table.RowidAlias,encoding,Limits[LimitCategory.Length],table.Table.StoredRealAffinities));
            MarkRowChanged(table.Schema,table.Table.Name,current.RowId);
            return;
        }
        DeleteRow(table, original);
        WriteRow(table, current, recordForeignKeys: false);
    }
    internal void RebuildIndexes(ResolvedTable table, IndexDefinition? onlyIndex = null)
    {
        EnlistWrite(table.Schema);
        List<SqlRow>? rows = null;
        TextEncoding encoding = table.Schema.Tree.Encoding;
        IEnumerable<IndexDefinition> indexes=onlyIndex is null?table.Schema.Catalog.Indexes.Values:[onlyIndex];
        foreach (IndexDefinition index in indexes)
        {
            if (!SchemaNames.Equal(index.TableName, table.Table.Name) || onlyIndex is not null && !ReferenceEquals(index, onlyIndex)) continue;
            if(Authorizer is not null)
            {
                var decision=InvokeAuthorizer(new("REINDEX",index.Name,null,table.Schema.Name));
                if(decision==AuthorizationResult.Deny)throw new EngineException(ResultCode.Authorization,"not authorized");
                if(decision==AuthorizationResult.Ignore)continue;
            }
            List<SqlValue[]> keys;
            bool primary=table.Table.WithoutRowid && index.PrimaryKey && index.RootPage==table.Table.RootPage;
            IndexStorageLayout layout = IndexLayout(index, table.Table);
            if (onlyIndex is not null && !HasProgress && !table.Table.WithoutRowid &&
                index.WhereSql is null && layout.Columns.All(column => column >= 0) &&
                table.Table.Columns.All(column => column.GeneratedSql is null))
                keys = ReadSimpleIndexKeys(table, layout, encoding);
            else
            {
                rows ??= ReadRows(table);
                keys = new(rows.Count);
                foreach (SqlRow row in rows)
                    if (index.WhereSql is null || ExpressionRuntime.Truth(EvalSql(index.WhereSql, row, [],pure:true)) == true)
                        keys.Add(primary?table.Table.StorageOrder.Select(column=>row.Values[column]).ToArray():IndexValues(index, table.Table, row));
            }
            KeyField[] fields = primary?TableFields(table.Table):IndexFields(index, table.Table);
            // vdbesort.c selects a first-INTEGER comparator after observing the
            // sort keys. Avoid generic storage-class/collation work on every
            // comparison, but still compare the complete suffix for ties.
            bool integerFirst = keys.Count != 0;
            foreach (SqlValue[] key in keys)
                if (key[0].Type != StorageClass.Integer) { integerFirst = false; break; }
            Comparison<SqlValue[]> compare = integerFirst
                ? (a, b) => CompareIntegerIndexKeys(a, b, fields, encoding)
                : (a, b) => RecordCodec.Compare(a, b, fields, encoding);
            // sqlite3RefillIndex feeds one sorter, then checks adjacent keys and
            // builds the index. Do not sort decoded keys and serialized records
            // independently. Already-ordered input needs only the adjacent scan.
            bool sorted = true;
            for (int i = 1; i < keys.Count; i++)
                if (compare(keys[i - 1], keys[i]) > 0) { sorted = false; break; }
            if (!sorted)
            {
                if (integerFirst) SortIntegerIndexKeys(keys, fields, encoding);
                else keys.Sort(compare);
            }
            for (int i = 1; i < keys.Count; i++)
            {
                if (compare(keys[i - 1], keys[i]) == 0)
                    throw new EngineException(ResultCode.ConstraintPrimaryKey, "Duplicate index key.");
                if (!index.Unique) continue;
                bool hasNull = false;
                for (int column = 0; column < index.Terms.Count; column++) hasNull |= keys[i][column].Type == StorageClass.Null;
                if (!hasNull && RecordCodec.Compare(keys[i].AsSpan(0, index.Terms.Count), keys[i - 1].AsSpan(0, index.Terms.Count), fields, encoding) == 0)
                    ThrowUnique(table.Table, index, ConflictAction.Abort);
            }
            var records = new List<byte[]>(keys.Count);
            foreach (var key in keys) records.Add(RecordCodec.Encode(key, encoding));
            table.Schema.Tree.ReplaceSortedIndex(index.RootPage, records);
        }
    }

    private static int CompareIntegerIndexKeys(SqlValue[] a, SqlValue[] b, KeyField[] fields, TextEncoding encoding)
    {
        int compared = a[0].Integer.CompareTo(b[0].Integer);
        return compared != 0 ? fields[0].Descending ? -compared : compared
            : RecordCodec.Compare(a.AsSpan(1), b.AsSpan(1), fields.AsSpan(1), encoding);
    }

    private static void SortIntegerIndexKeys(List<SqlValue[]> keys, KeyField[] fields, TextEncoding encoding)
    {
        // vdbesort.c specializes the first INTEGER field. Decode that prefix
        // once into contiguous numeric keys, keeping each owned payload paired
        // with its prefix. Only equal-prefix runs need the full suffix comparer.
        long[] buffer = System.Buffers.ArrayPool<long>.Shared.Rent(keys.Count);
        try
        {
            Span<long> prefixes = buffer.AsSpan(0, keys.Count);
            Span<SqlValue[]> values = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(keys);
            bool descending = fields[0].Descending;
            for (int i = 0; i < values.Length; i++)
            {
                long value = values[i][0].Integer;
                prefixes[i] = descending ? ~value : value;
            }
            prefixes.Sort(values);
            Comparison<SqlValue[]>? suffix = null;
            for (int start = 0; start < values.Length;)
            {
                int end = start + 1;
                while (end < values.Length && prefixes[end] == prefixes[start]) end++;
                if (end - start > 1)
                {
                    suffix ??= (a, b) => RecordCodec.Compare(a.AsSpan(1), b.AsSpan(1), fields.AsSpan(1), encoding);
                    values[start..end].Sort(suffix);
                }
                start = end;
            }
        }
        finally { System.Buffers.ArrayPool<long>.Shared.Return(buffer); }
    }

    private List<SqlValue[]> ReadSimpleIndexKeys(ResolvedTable target, IndexStorageLayout layout, TextEncoding encoding)
    {
        MarkSchemaRead(target.Schema);
        TableDefinition table = target.Table;
        var cursor = target.Schema.Tree.CreateReadCursor(table.RootPage);
        var row = new SqlValue[table.Columns.Count]; var keys = new List<SqlValue[]>();
        var required = new bool[row.Length];
        foreach (int column in layout.Columns) required[column] = column != table.RowidAlias;
        int[] realColumns = layout.Columns.Where(column => table.Columns[column].Affinity == Affinity.Real).Distinct().ToArray();
        bool positioned = cursor.SeekPosition(long.MinValue);
        while (positioned)
        {
            Tick();
            ReadOnlySpan<byte> record = cursor.CurrentRecord(out long rowid);
            int decoded = RecordCodec.DecodeInto(record, row, encoding, required);
            if (decoded < row.Length) DecodeRow(table, record, rowid, encoding).CopyTo(row, 0);
            foreach (int column in realColumns)
                if (row[column].Type == StorageClass.Integer)
                    row[column] = SqlValue.FromReal(row[column].Integer);
            if (table.RowidAlias >= 0) row[table.RowidAlias] = SqlValue.FromInteger(rowid);
            var key = new SqlValue[layout.Fields.Length];
            for (int i = 0; i < layout.Columns.Length; i++) key[i] = row[layout.Columns[i]];
            key[^1] = SqlValue.FromInteger(rowid); layout.CompactReals(key); keys.Add(key);
            positioned = cursor.NextPosition();
        }
        return keys;
    }
}
