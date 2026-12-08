using PumaDB.Core;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.Schema;

public sealed record SchemaEntry(long RowId, string Type, string Name, string TableName, uint RootPage, string? Sql);

/// <summary>A single-schema metadata snapshot loaded through managed sqlite_schema records.</summary>
public sealed class SchemaCatalog
{
    public uint Cookie { get; private init; }
    internal int ObjectCount { get; private set; }
    public IReadOnlyList<SchemaEntry> Entries { get; private init; } = [];
    internal Dictionary<string, VirtualTableDefinition> VirtualTables { get; } = new(SchemaNames.Comparer);
    public Dictionary<string, TableDefinition> Tables { get; } = new(SchemaNames.Comparer);
    public Dictionary<string, IndexDefinition> Indexes { get; } = new(SchemaNames.Comparer);
    public Dictionary<string, ViewDefinition> Views { get; } = new(SchemaNames.Comparer);
    public Dictionary<string, TriggerDefinition> Triggers { get; } = new(SchemaNames.Comparer);

    public static SchemaCatalog Load(BtreeDatabase tree,bool ignoreMalformedSql=false)
        =>Load(tree,ignoreMalformedSql,false);

    internal static SchemaCatalog Load(BtreeDatabase tree,bool ignoreMalformedSql,bool skipExtraSchemaChecks,
        bool reparseForDropColumn=false)
    {
        var entries = new List<SchemaEntry>();
        TextEncoding encoding = tree.Encoding;
        uint pageCount = tree.Pager.PageCount;
        // sqlite3Init uses an ordinary sqlite_schema scan. Unused freeblocks
        // are not consulted until writing or checking the complete image.
        var cursor = tree.CreateReadCursor(1);
        for (bool hasRow = cursor.SeekPosition(long.MinValue); hasRow; hasRow = cursor.NextPosition())
        {
            SqlValue[] values = RecordCodec.Decode(cursor.CurrentRecord(out long rowid), encoding);
            // OP_Column supplies NULL for omitted trailing record fields.
            // Older databases omit sqlite_schema.sql on implicit indexes.
            if (values.Length < 4 || values[0].Type != StorageClass.Text || values[1].Type != StorageClass.Text || values[2].Type != StorageClass.Text)
                throw new EngineException(ResultCode.Corrupt, "malformed database schema (" +
                    (values.Length > 1 && values[1].Type == StorageClass.Text ? values[1].GetText() : "?") + ")");
            long root = values[3].ToInteger();
            if (!skipExtraSchemaChecks && (root < 0 || root>uint.MaxValue || root > pageCount && !ignoreMalformedSql))
                throw new EngineException(ResultCode.Corrupt, $"malformed database schema ({values[1].GetText()}) - invalid rootpage");
            entries.Add(new(rowid, values[0].GetText(), values[1].GetText(), values[2].GetText(), (uint)root,
                values.Length == 4 || values[4].Type == StorageClass.Null ? null : PumaDB.Sql.SqlUtf8.GetString(values[4].Reencode(TextEncoding.Utf8).Bytes)));
        }
        var result = new SchemaCatalog { Cookie = tree.SchemaCookie, Entries = entries };
        foreach (SchemaEntry entry in entries)
        {
            if (!ObjectType(entry).Equals("table",StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
            if (entry.Sql == null) throw new EngineException(ResultCode.Corrupt, "table has no schema SQL");
            if (entry.Sql.Contains("VIRTUAL",StringComparison.OrdinalIgnoreCase) &&
                PumaDB.Sql.SqlTokenizer.Tokenize(entry.Sql) is {Count:>1} definition && definition[1].Kind==PumaDB.Sql.SqlTokenKind.VIRTUAL)
            {
                var virtualTable=VirtualTableDefinition.Parse(entry.Sql,entry.Name);
                ValidateIdentity(entry, virtualTable.Name, virtualTable.Name);
                if (!result.VirtualTables.TryAdd(virtualTable.Name,virtualTable))
                    throw new EngineException(ResultCode.Corrupt, "duplicate virtual table schema");
                continue;
            }
            TableDefinition table = SchemaParser.ParseTable(entry.Sql, entry.Name); table.RootPage = entry.RootPage;
            ValidateIdentity(entry, table.Name, table.Name);
            if (!result.Tables.TryAdd(table.Name, table)) throw new EngineException(ResultCode.Corrupt, "duplicate table schema");
            }
            catch(Exception error) when(ignoreMalformedSql && error is EngineException or PumaDB.Sql.SqlParseException) { }
            catch(PumaDB.Sql.SqlParseException error) { throw Malformed(entry, error); }
            catch(EngineException error) when(error.Code is ResultCode.Error or ResultCode.Corrupt) { throw Malformed(entry, error); }
        }
        Dictionary<string, IReadOnlyList<IndexDefinition>>? automaticIndexes = null;
        HashSet<(TableDefinition Table, uint Root)>? indexRoots = null;
        foreach (SchemaEntry entry in entries)
        {
            try
            {
            // sqlite3CheckObjectName compares sqlite_schema's object type
            // without case, just as it does the object and parent names.
            switch (ObjectType(entry).ToLowerInvariant())
            {
                case "table": break;
                case "index":
                    IndexDefinition index;
                    if (entry.Sql != null) index = SchemaParser.ParseIndex(entry.Sql, entry.Name);
                    else
                    {
                        if (!result.Tables.TryGetValue(entry.TableName, out TableDefinition? table)) throw new EngineException(ResultCode.Corrupt, "index table is missing");
                        automaticIndexes ??= new(SchemaNames.Comparer);
                        if (!automaticIndexes.TryGetValue(entry.TableName, out var indexes))
                        { indexes = AutoIndexes(table); automaticIndexes.Add(entry.TableName, indexes); }
                        IndexDefinition? matched = null;
                        foreach (IndexDefinition automatic in indexes)
                            if (SchemaNames.Equal(automatic.Name, entry.Name)) { matched = automatic; break; }
                        index = matched ?? throw new EngineException(ResultCode.Corrupt, "orphan index");
                    }
                    ValidateIdentity(entry, index.Name, index.TableName);
                    if (result.Tables.TryGetValue(entry.TableName, out TableDefinition? indexedTable))
                    {
                        // sqlite3CreateIndex resolves persisted column names
                        // while initializing the schema. A damaged name is
                        // corruption, not a later ordinary SQL lookup error.
                        // ALTER's INITFLAG_AlterDrop reloads the edited table
                        // before renameTestSchema resolves dependent SQL. That
                        // path must report the original quoted token as a SQL
                        // error; ordinary persisted schema loads stay strict.
                        if (!reparseForDropColumn)
                            foreach (var term in index.Terms)
                                if (term.ColumnName is not null) indexedTable.RequireColumn(term.ColumnName);
                        index.Terms = index.Terms.Select(term => !term.ExplicitCollation && term.ColumnName != null && indexedTable.FindColumn(term.ColumnName) is int ci && ci >= 0
                            ? term with { Collation = indexedTable.Columns[ci].Collation } : term).ToArray();
                    }
                    index.RootPage = entry.RootPage;
                    // prepare.c/build.c reject two sibling indexes sharing a
                    // root. This belongs to schema loading, not index seeks.
                    bool duplicateRoot = indexedTable is not null &&
                        (!(indexRoots ??= []).Add((indexedTable, entry.RootPage)) ||
                         indexedTable.WithoutRowid && indexedTable.RootPage == entry.RootPage);
                    if (duplicateRoot) indexedTable!.HasConflictingIndexRoots = true;
                    if ((entry.Sql != null || !skipExtraSchemaChecks) &&
                        (duplicateRoot || entry.Sql == null && (entry.RootPage < 2 || entry.RootPage > pageCount)) &&
                        !(entry.Sql == null && ignoreMalformedSql))
                        throw new EngineException(ResultCode.Corrupt, "invalid rootpage");
                    if (!result.Indexes.TryAdd(entry.Name, index)) throw new EngineException(ResultCode.Corrupt, "duplicate index schema");
                    break;
                case "view":
                    var view = SchemaParser.ParseView(entry.Sql ?? throw new EngineException(ResultCode.Corrupt, "view has no SQL"), entry.Name);
                    ValidateIdentity(entry, view.Name, view.Name);
                    if (!result.Views.TryAdd(entry.Name, view))
                        throw new EngineException(ResultCode.Corrupt, "duplicate view schema");
                    break;
                case "trigger":
                    var trigger = SchemaParser.ParseTrigger(entry.Sql ?? throw new EngineException(ResultCode.Corrupt, "trigger has no SQL"), entry.Name);
                    ValidateIdentity(entry, trigger.Name, trigger.TableName);
                    if (!result.Triggers.TryAdd(entry.Name, trigger))
                        throw new EngineException(ResultCode.Corrupt, "duplicate trigger schema");
                    break;
                default: throw new EngineException(ResultCode.Corrupt, $"malformed database schema ({entry.Name})");
            }
            }
            catch(Exception error) when(ignoreMalformedSql && error is EngineException or PumaDB.Sql.SqlParseException) { }
            catch(PumaDB.Sql.SqlParseException error) { throw Malformed(entry, error); }
            catch(EngineException error) when(error.Code is ResultCode.Error or ResultCode.Corrupt) { throw Malformed(entry, error); }
        }
        // Parsing CREATE TABLE in SQLite creates every implicit index before
        // sqlite3InitCallback fills in its root from sqlite_schema. A missing
        // entry leaves root 0; it must not silently remove a UNIQUE/PK contract.
        // Keep that invalid index so opening it reports CORRUPT, while scans
        // that do not need it remain possible. This is catalog-load work only.
        foreach (TableDefinition table in result.Tables.Values)
        {
            if (table.IndexConstraints.Count == 0) continue;
            IReadOnlyList<IndexDefinition> indexes = automaticIndexes is not null &&
                automaticIndexes.TryGetValue(table.Name, out var cached) ? cached : AutoIndexes(table);
            foreach (IndexDefinition index in indexes)
                if (!(table.WithoutRowid && index.PrimaryKey)) result.Indexes.TryAdd(index.Name, index);
        }
        // Native schema hashes include sqlite_schema itself and the implicit
        // primary-key index of each WITHOUT ROWID table, despite its shared root.
        result.ObjectCount = 1 + result.Tables.Count + result.VirtualTables.Count + result.Views.Count +
            result.Indexes.Count + result.Triggers.Count + result.Tables.Values.Count(t => t.WithoutRowid);
        return result;

        void ValidateIdentity(SchemaEntry entry, string name, string table)
        {
            // build.c sqlite3CheckObjectName validates all three identity
            // fields. writable_schema and the owned corruption fixture retain
            // their explicit bypass; ordinary catalog loads cannot use it.
            if (!ignoreMalformedSql && !skipExtraSchemaChecks &&
                (!SchemaNames.Equal(entry.Name, name) || !SchemaNames.Equal(entry.TableName, table)))
                throw new EngineException(ResultCode.Corrupt, $"malformed database schema ({entry.Name})");
        }

        string ObjectType(SchemaEntry entry)
        {
            // sqlite3InitCallback parses CREATE even when catalog type bytes
            // disagree. Only the extra schema check rejects that disagreement;
            // writable_schema and the owned corruption fixture bypass it.
            if((ignoreMalformedSql || skipExtraSchemaChecks) && entry.Sql?.StartsWith("cr",StringComparison.OrdinalIgnoreCase)==true)
            {
                var tokens=PumaDB.Sql.SqlTokenizer.Tokenize(entry.Sql);
                if(tokens.Count>1 && tokens[0].Kind==PumaDB.Sql.SqlTokenKind.CREATE)
                {
                    int i=1;
                    while(i<tokens.Count && tokens[i].Kind is PumaDB.Sql.SqlTokenKind.TEMP or PumaDB.Sql.SqlTokenKind.UNIQUE or PumaDB.Sql.SqlTokenKind.VIRTUAL)i++;
                    if(i<tokens.Count && tokens[i].Kind is PumaDB.Sql.SqlTokenKind.TABLE or PumaDB.Sql.SqlTokenKind.INDEX or PumaDB.Sql.SqlTokenKind.VIEW or PumaDB.Sql.SqlTokenKind.TRIGGER)
                        return tokens[i].Text;
                }
            }
            return entry.Type;
        }
    }

    // prepare.c sqlite3InitCallback/corruptSchema: syntax errors in persisted
    // CREATE statements are database corruption, not errors in caller SQL.
    private static EngineException Malformed(SchemaEntry entry, Exception error)
    {
        string message = $"malformed database schema ({entry.Name})";
        // Persisted-statement tail checks already report corruptSchema's
        // object-only diagnostic. Do not wrap it as a parser syntax error.
        if (error is EngineException { Code: ResultCode.Corrupt } corrupt && error.Message == message)
            return corrupt;
        // sqlite3InitCallback does not invoke the parser unless persisted SQL
        // starts with "cr". Only a parsed CREATE can contribute an extra
        // diagnostic; arbitrary corrupted bytes name the schema object alone.
        string extra=entry.Sql?.StartsWith("cr",StringComparison.OrdinalIgnoreCase)==true ||
            error.Message is "orphan index" or "invalid rootpage"?" - "+error.Message:"";
        return new(ResultCode.Corrupt, message + extra, error);
    }

    /// <summary>Automatic indexes in SQLite declaration order. WITHOUT ROWID's PK uses the table root and has no schema index row.</summary>
    public static IReadOnlyList<IndexDefinition> AutoIndexes(TableDefinition table)
    {
        var result = new List<IndexDefinition>(); int number = 0;
        foreach (UniqueConstraint constraint in table.IndexConstraints)
        {
            bool primary = table.PrimaryKey != null && SameKey(constraint, table.PrimaryKey);
            // INTEGER PRIMARY KEY itself needs no index. An explicitly
            // declared UNIQUE on the same column still creates one (build.c).
            if(table.RowidAlias>=0)
            {
                if(ReferenceEquals(constraint,table.PrimaryKey))continue;
                primary=false;
            }
            bool duplicate = false;
            foreach (IndexDefinition prior in result)
                if (SameTerms(prior.Terms, constraint.Columns)) { duplicate = true; break; }
            if (duplicate) continue;
            number++;
            result.Add(new() { Name = $"sqlite_autoindex_{table.Name}_{number}", TableName = table.Name, Unique = true,
                PrimaryKey = primary, Terms = constraint.Columns, Conflict = constraint.Conflict, RootPage = primary && table.WithoutRowid ? table.RootPage : 0 });
        }
        return result;
    }

    public static byte[] EncodeEntry(SchemaEntry entry, TextEncoding encoding, int maximumBytes = 1_000_000_000) => RecordCodec.Encode(
        [SqlValue.FromText(entry.Type), SqlValue.FromText(entry.Name), SqlValue.FromText(entry.TableName), SqlValue.FromInteger(entry.RootPage),
         entry.Sql == null ? SqlValue.Null : SqlValue.FromOwnedBytes(StorageClass.Text, PumaDB.Sql.SqlUtf8.GetBytes(entry.Sql))], encoding, maximumBytes);

    private static bool SameKey(UniqueConstraint a, UniqueConstraint b) => SameTerms(a.Columns, b.Columns);
    internal static bool SameTerms(IReadOnlyList<IndexTerm> a, IReadOnlyList<IndexTerm> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
            if (!SchemaNames.Equal(a[i].ColumnName ?? a[i].ExpressionSql, b[i].ColumnName ?? b[i].ExpressionSql) ||
                !SchemaNames.Equal(a[i].Collation, b[i].Collation)) return false;
        return true;
    }
}
