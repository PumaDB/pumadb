using System.Text;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    private bool IsAlterConstant(string sql)
    {
        var parsed=SqlParser.ParseForExecution("SELECT "+sql,Limits);int position=1;
        return Constant(ExpressionParser.Parse(parsed.Tokens,ref position));
        static bool Constant(SqlExpression expression)=>expression switch
        {
            LiteralExpression=>true,
            NameExpression {Parts.Count:1} name=>SchemaNames.Equal(name.Parts[0],"true") || SchemaNames.Equal(name.Parts[0],"false"),
            UnaryExpression {Operator:"+" or "-"} unary=>Constant(unary.Operand),
            CastExpression cast=>Constant(cast.Operand),
            _=>false
        };
    }

    internal IReadOnlyList<SqlValue[]> ExecuteSchema(ControlCommand command, SqlValue[]? bindings = null)
    {
        // OP_Transaction opens virtual statement savepoints before DDL. In
        // particular, FTS4 flushes pending postings even if ALTER later fails.
        // Nested module DDL already belongs to that outer statement boundary.
        if(_virtualCallbackDepth==0 && ActiveWriteScope is { } scope)scope.SchemaOperation=true;
        bindings ??= [];
        var p = new CommandTokens(command.Tokens);
        if (p.Take("CREATE")) CreateSchemaObject(command.Sql, ref p, bindings, command.TemporaryTriggerTarget);
        else if (p.Take("DROP")) DropSchemaObject(ref p);
        else if (p.Take("ALTER")) AlterSchemaObject(command.Sql, ref p);
        else if (p.Take("REINDEX"))
            foreach(var target in ReindexTargets(ref p))
                RebuildIndexes(new(target.Schema,target.Table),target.Index);
        else if (p.Take("VACUUM")) VacuumSchema(ref p, bindings);
        else throw new EngineException(ResultCode.Error, "Unsupported schema operation.");
        return [];
    }

    internal void ValidateReindex(ControlCommand command)
    {
        var tokens=new CommandTokens(command.Tokens);tokens.Expect("REINDEX");
        // Resolve callbacks while preparing, before the REINDEX statement is
        // active. This preserves the collation-needed registration contract.
        foreach(var target in ReindexTargets(ref tokens))
        {
            // A WITHOUT ROWID primary key owns the table root. A writable-
            // schema edit can redirect its automatic-index name to a distinct
            // secondary root; rebuilding that entry would silently discard
            // the actual UNIQUE index. Native refill detects this corruption.
            if(target.Table.WithoutRowid && target.Index.PrimaryKey && target.Index.RootPage!=target.Table.RootPage)
                throw new EngineException(ResultCode.Corrupt,"database disk image is malformed");
            BindCollations(target.Index);
        }
    }

    private List<(DatabaseSchema Schema,TableDefinition Table,IndexDefinition Index)> ReindexTargets(ref CommandTokens tokens)
    {
        QualifiedName? name=tokens.End || tokens.Is(";")?null:tokens.Name();
        DatabaseSchema? selected=name?.Schema is { } schema?Schema(schema):null;
        bool all=name is null;
        bool expressions=name is {Schema:null} && SchemaNames.Equal(name.Value.Name,"expressions");
        bool collation=name is {Schema:null} && (SchemaNames.Equal(name.Value.Name,"BINARY") ||
            SchemaNames.Equal(name.Value.Name,"NOCASE") || SchemaNames.Equal(name.Value.Name,"RTRIM") ||
            _collations?.ContainsKey(name.Value.Name)==true || Schemas.Values.Any(s=>
                s.Catalog.Tables.Values.Any(t=>t.Columns.Any(c=>SchemaNames.Equal(c.Collation,name.Value.Name))) ||
                s.Catalog.Indexes.Values.Any(i=>i.Terms.Any(t=>SchemaNames.Equal(t.Collation,name.Value.Name)))));
        bool found=all || expressions || collation;
        TableDefinition? selectedTable=null;
        IndexDefinition? selectedIndex=null;
        DatabaseSchema? selectedPrimarySchema=null;
        if(!all && !collation)
        {
            // Unqualified names resolve once, with TEMP before MAIN and
            // attachments. Identical names in other schemas are independent.
            foreach(var owner in Schemas.Values.OrderBy(s=>s.Name=="temp"?0:s.Name=="main"?1:2))
            {
                if(selected is not null && !ReferenceEquals(owner,selected))continue;
                if(selectedTable is null && owner.Catalog.Tables.TryGetValue(name!.Value.Name,out var table))selectedTable=table;
                if(selectedIndex is null && owner.Catalog.Indexes.TryGetValue(name!.Value.Name,out var index))selectedIndex=index;
                if(selectedIndex is null)
                    foreach(var candidate in owner.Catalog.Tables.Values.Where(t=>t.WithoutRowid))
                        if(SchemaCatalog.AutoIndexes(candidate).FirstOrDefault(i=>i.PrimaryKey && SchemaNames.Equal(i.Name,name!.Value.Name)) is { } primary)
                        {selectedIndex=primary;selectedPrimarySchema=owner;}
                if(owner.Catalog.Views.ContainsKey(name!.Value.Name) || owner.Catalog.VirtualTables.ContainsKey(name.Value.Name))found=true;
            }
            found|=selectedTable is not null || selectedIndex is not null;
        }
        var result=new List<(DatabaseSchema,TableDefinition,IndexDefinition)>();
        foreach(var owner in Schemas.Values)
        {
            if(selected is not null && !ReferenceEquals(owner,selected))continue;
            var indexes=owner.Catalog.Indexes.Values.Concat(owner.Catalog.Tables.Values.Where(t=>t.WithoutRowid)
                .SelectMany(SchemaCatalog.AutoIndexes).Where(i=>i.PrimaryKey && !owner.Catalog.Indexes.ContainsKey(i.Name)));
            foreach(var index in indexes)
            {
                var table=owner.Catalog.Tables[index.TableName];
                // build.c/collationMatch includes appended identity columns.
                // Every rowid index therefore also uses BINARY, even when all
                // declared terms use a different collation.
                bool match=all || collation && (index.Terms.Any(t=>SchemaNames.Equal(t.Collation,name!.Value.Name)) ||
                    (!table.WithoutRowid?SchemaNames.Equal(name!.Value.Name,"BINARY"):
                        table.PrimaryKey!.Columns.Any(t=>SchemaNames.Equal(t.Collation,name!.Value.Name)) ||
                        index.PrimaryKey && table.Columns.Any(c=>(c.GeneratedSql is null || c.Stored) && !index.Terms.Any(t=>t.ColumnName is { } key && SchemaNames.Equal(key,c.Name)) && SchemaNames.Equal(c.Collation,name!.Value.Name)))) ||
                    expressions && index.Terms.Any(t=>t.ColumnName is null) ||
                    ReferenceEquals(table,selectedTable) || ReferenceEquals(index,selectedIndex) ||
                    index.PrimaryKey && selectedIndex is {PrimaryKey:true} && SchemaNames.Equal(index.Name,selectedIndex.Name) &&
                    ReferenceEquals(owner,selectedPrimarySchema);
                if(match)result.Add((owner,table,index));
            }
        }
        if(!found)throw new EngineException(ResultCode.Error,"unable to identify the object to be reindexed");
        return result;
    }

    private DatabaseSchema SchemaForCreate(string? explicitSchema, bool temporary,bool pragma=false)
    {
        string name = explicitSchema ?? (temporary ? "temp" : "main");
        if (temporary && !SchemaNames.Equal(name, "temp")) throw new EngineException(ResultCode.Error, "temporary table name must be unqualified");
        if (SchemaNames.Equal(name, "temp") && !Schemas.ContainsKey("temp"))
        {
            var storage=Options.Storage with { ReadOnly = false, Immutable = false,Create=true,PageSize=Main.Pager.PageSize };
            var pager = _tempStore==2 ? PagePager.CreateMemory(storage) : PagePager.CreateTemporary(storage,Options.Vfs);
            try
            {
                var temp = ConfigureAttached("temp", pager);
                temp.Refresh();
                if (!pragma) temp.CacheSize = 0;
                Schemas.Add("temp", temp);
            }
            catch
            {
                // The connection owns a schema only after publication. A
                // failed first TEMP access must release its unpublished pager.
                try { pager.Dispose(); }
                finally { _interruptPagers = Schemas.Values.Select(s => s.Pager).ToArray(); }
                throw;
            }
        }
        return Schema(name);
    }

    private void CreateSchemaObject(string sql, ref CommandTokens p, SqlValue[] bindings, ResolvedTable? temporaryTarget = null)
    {
        if(p.Is("VIRTUAL")) {CreateVirtual(sql,ref p);return;}
        bool temporary = p.Take("TEMP") || p.Take("TEMPORARY"); bool unique = p.Take("UNIQUE");
        string type = p.Identifier().ToLowerInvariant();
        if (type is not ("table" or "index" or "view" or "trigger")) throw new EngineException(ResultCode.Error, "Unsupported CREATE object.");
        bool conditional = p.Take("IF"); if (conditional) { p.Expect("NOT"); p.Expect("EXISTS"); }
        int nameStart=p.Position;
        QualifiedName name = p.Name(); DatabaseSchema schema = SchemaForCreate(name.Schema, temporary); schema.Refresh();
        // An unqualified index/trigger on a temp table belongs to temp even
        // without an explicit TEMP keyword (build.c / trigger.c).
        if(name.Schema is null && !temporary && type is "index" or "trigger")
        {
            var probe=p;
            while(!probe.End && !probe.Take("ON"))probe.Position++;
            if(!probe.End)
            {
                var target=probe.Name();
                var owner=type=="trigger"?SchemaSearch().FirstOrDefault(s=>(target.Schema is null || SchemaNames.Equal(s.Name,target.Schema)) &&
                    (s.Catalog.Tables.ContainsKey(target.Name) || s.Catalog.Views.ContainsKey(target.Name))):ResolveTable(target).Schema;
                if(owner?.Name=="temp")schema=owner;
            }
        }
        if ((!WritableSchema || Defensive) && name.Name.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase)) throw new EngineException(ResultCode.Error, $"object name reserved for internal use: {name.Name}");
        if(_defensive && _virtualCallbackDepth==0 && ShadowTable(schema,name.Name))
            throw new EngineException(ResultCode.Error,"object name reserved for internal use: "+name.Name);
        if (CreateNameExists(schema, type, name.Name, conditional,
            type is "table" or "view" or "trigger" ? p.Tokens[nameStart+(name.Schema is null?0:2)].Text : name.Name)) return;
        string tail = SliceSql(sql, p.Tokens, p.Position, p.Tokens.Count);
        int last=p.Tokens.Count-1;
        if(p.Tokens[last].Is(";"))last--;
        // build.c stores CREATE INDEX and table-option text through the final
        // input token, including whitespace before a semicolon or EOF. Plain
        // tables, views and triggers use their own closing-token boundary.
        bool throughEnd=type=="index" || type=="table" && (p.Tokens[last].Is("STRICT") || p.Tokens[last].Is("ROWID"));
        int nameOffset=p.Tokens[nameStart+(name.Schema is null?0:2)].Start;
        string normalized = "CREATE " + (unique ? "UNIQUE " : "") + type.ToUpperInvariant() + " " +
            (throughEnd?SqlText.SliceUtf8(sql,nameOffset,SqlUtf8.GetByteCount(sql)-nameOffset-(sql.EndsWith(';')?1:0)):
                SliceSql(sql,p.Tokens,nameStart+(name.Schema is null?0:2),p.Tokens.Count).TrimEnd().TrimEnd(';').TrimEnd());
        // OP_Transaction obtains the writer before schema mutation. Reserve
        // separately so an autocommit statement may retry a stale snapshot
        // if a competing writer committed while our busy callback waited.
        EnlistWrite(schema, reserveOnly: true);
        EnlistWrite(schema);
        if (type == "table")
        {
            if (p.Take("AS"))
            {
                string selectSql = SliceSql(sql, p.Tokens, p.Position, p.Tokens.Count);
                ParsedSqlStatement select = SqlParser.ParseForExecution(selectSql); SqlProgram program = SqlCompiler.Compile(this, select);
                if (program.Command is not SelectCommand query) throw new EngineException(ResultCode.Error, "CREATE TABLE AS requires a SELECT statement.");
                // select.c sqlite3ResultSetOfSelect derives types from the
                // complete result, including mixed-affinity compound arms.
                // Looking only at the first arm changes later comparisons.
                var resultTable=SqlSemanticValidator.ResultTable(this,query.Plan,name.Name,null,null);
                // build.c createTableStmt/identPut omit unnecessary quotes and
                // use a multiline declaration at the same conservative width.
                static int IdentifierLength(string value)=>Encoding.UTF8.GetByteCount(value)+value.Count(c=>c=='"')+2;
                static string Identifier(string value)=>value.Length!=0 && !char.IsAsciiDigit(value[0]) &&
                    value.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_') && !SqlGrammar.Keywords.ContainsKey(value)
                    ?value:SchemaNames.Quote(value);
                bool multiline=IdentifierLength(name.Name)+resultTable.Columns.Sum(c=>IdentifierLength(c.Name)+5)>=50;
                string[] declarations = resultTable.Columns.Select(column=>Identifier(column.Name)+
                    (column.Affinity!=Affinity.Blob && column.DeclaredType is {Length:>0} typeName?" "+typeName:"")).ToArray();
                normalized = "CREATE TABLE " + Identifier(name.Name) + "(" + (multiline?"\n  ":"")+
                    string.Join(multiline?",\n  ":",", declarations) + (multiline?"\n)":")");
                // build.c reserves a NULL sqlite_schema row before executing
                // CTAS. Queries of the schema (including nested callbacks) see
                // that real placeholder until the finished definition replaces it.
                uint root = schema.Tree.CreateTable();
                long schemaRowId = checked((schema.Tree.LastRowId(1) ?? 0) + 1);
                schema.Tree.UpsertTable(1, schemaRowId, [6, 0, 0, 0, 0, 0]);
                List<SqlValue[]> rows = SelectRows(query.Plan, bindings);
                StoreSchemaEntry(schema, new(schemaRowId, "table", name.Name, name.Name, root, normalized));
                TextEncoding encoding = schema.Tree.Encoding;
                schema.Tree.ReplaceTable(root, rows.Select((values, i) => new BtreeRow(i + 1L, RecordCodec.Encode(values, encoding))));
                SchemaChanged(schema); return;
            }
            TableDefinition table = TableDefinition.Parse(normalized);
            BindCollations(table);
            table.RootPage = table.WithoutRowid ? schema.Tree.CreateIndex() : schema.Tree.CreateTable();
            InsertSchemaEntry(schema, "table", table.Name, table.Name, table.RootPage, normalized);
            foreach (IndexDefinition index in SchemaCatalog.AutoIndexes(table))
            {
                if (index.PrimaryKey && table.WithoutRowid) continue;
                index.RootPage = schema.Tree.CreateIndex(); InsertSchemaEntry(schema, "index", index.Name, table.Name, index.RootPage, null);
            }
            if (table.AutoIncrement && !schema.Catalog.Tables.ContainsKey("sqlite_sequence"))
            {
                uint root = schema.Tree.CreateTable();
                InsertSchemaEntry(schema, "table", "sqlite_sequence", "sqlite_sequence", root, "CREATE TABLE sqlite_sequence(name,seq)");
            }
        }
        else if (type == "index")
        {
            IndexDefinition index = IndexDefinition.Parse(normalized);
            BindCollations(index);
            if (!schema.Catalog.Tables.TryGetValue(index.TableName, out TableDefinition? table)) throw new EngineException(ResultCode.Error, $"no such table: {schema.Name}.{index.TableName}");
            if (table.Name.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase)) throw new EngineException(ResultCode.Error, $"table {table.Name} may not be indexed");
            foreach (IndexTerm term in index.Terms) if (term.ColumnName != null) table.RequireColumn(term.ColumnName);
            index.RootPage = schema.Tree.CreateIndex(); InsertSchemaEntry(schema, "index", index.Name, table.Name, index.RootPage, normalized);
            SchemaChanged(schema); RebuildIndexes(new(schema, schema.Catalog.Tables[table.Name]), schema.Catalog.Indexes[index.Name]); return;
        }
        else if (type == "view")
        {
            if(p.Tokens.Any(t=>t.Kind==SqlTokenKind.VARIABLE))throw new EngineException(ResultCode.Error,"parameters are not allowed in views");
            // Parse the caller's valid IF NOT EXISTS clause before storing the
            // normalized schema SQL. Schema reload owns errors in that SQL.
            ViewDefinition view = ViewDefinition.Parse(sql);
            if (schema.Name != "temp") ValidateViewSchema(view, schema.Name);
            InsertSchemaEntry(schema, "view", view.Name, view.Name, 0, normalized);
        }
        else
        {
            if(p.Tokens.Any(t=>t.Kind==SqlTokenKind.VARIABLE))throw new EngineException(ResultCode.Error,"trigger cannot use variables");
            TriggerDefinition trigger = TriggerDefinition.Parse(normalized);
            DatabaseSchema targetSchema = schema;
            if (schema.Name == "temp")
            {
                ResolvedTable target = temporaryTarget ?? ResolveTable(new(trigger.TableSchema, trigger.TableName)); targetSchema = target.Schema;
            }
            else if (trigger.TableSchema != null && !SchemaNames.Equal(trigger.TableSchema, schema.Name)) throw new EngineException(ResultCode.Error, $"trigger {trigger.Name} cannot reference objects in database {trigger.TableSchema}");
            if (schema.Name != "temp")
                foreach (string body in trigger.Statements)
                {SchemaParser.ValidateTriggerTarget(body,allowQualified:false);ValidateSchemaReferences(body, schema.Name, "trigger", trigger.Name);}
            bool view = temporaryTarget is not null ? temporaryTarget.View is not null : targetSchema.Catalog.Views.ContainsKey(trigger.TableName);
            if(trigger.TableName.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase))throw new EngineException(ResultCode.Error,"cannot create trigger on system table");
            if(targetSchema.Catalog.VirtualTables.ContainsKey(trigger.TableName))throw new EngineException(ResultCode.Error,"cannot create triggers on virtual tables");
            if (!view && temporaryTarget is null && !targetSchema.Catalog.Tables.ContainsKey(trigger.TableName)) throw new EngineException(ResultCode.Error, $"no such table: {targetSchema.Name}.{trigger.TableName}");
            if (view != (trigger.Timing == TriggerTiming.InsteadOf)) throw new EngineException(ResultCode.Error, view ? "cannot create "+trigger.Timing.ToString().ToUpperInvariant()+" trigger on view: "+trigger.TableName : "cannot create INSTEAD OF trigger on table: "+trigger.TableName);
            InsertSchemaEntry(schema, "trigger", trigger.Name, trigger.TableName, 0, normalized);
        }
        SchemaChanged(schema);
    }

    private static bool CreateNameExists(DatabaseSchema schema, string type, string name, bool conditional, string displayName)
    {
        bool exists = type == "trigger" ? schema.Catalog.Triggers.ContainsKey(name)
            : schema.Catalog.Tables.ContainsKey(name) || schema.Catalog.Indexes.ContainsKey(name) || schema.Catalog.Views.ContainsKey(name);
        if (exists)
        {
            if(type=="index" && (schema.Catalog.Tables.ContainsKey(name) || schema.Catalog.Views.ContainsKey(name)))
                throw new EngineException(ResultCode.Error,$"there is already a table named {name}");
            if(type is "table" or "view" && schema.Catalog.Indexes.ContainsKey(name))
                throw new EngineException(ResultCode.Error,$"there is already an index named {name}");
            if (conditional) return true;
            string existing=type is "table" or "view" && schema.Catalog.Views.ContainsKey(name)?"view":type;
            throw new EngineException(ResultCode.Error, $"{existing} {displayName} already exists");
        }
        return false;
    }

    internal void ValidateCreateViewOrTriggerName(ControlCommand command)
    {
        // build.c/trigger.c reject duplicate names during prepare. ALTER's
        // validation reparses existing definitions and must not use this check.
        if (SchemaNameValidation) return;
        var p = new CommandTokens(command.Tokens); p.Expect("CREATE");
        bool temporary = p.Take("TEMP") || p.Take("TEMPORARY");
        string type = p.Take("VIEW") ? "view" : p.Take("TRIGGER") ? "trigger" : "";
        if (type.Length == 0) return;
        bool conditional = p.Take("IF"); if (conditional) { p.Expect("NOT"); p.Expect("EXISTS"); }
        int nameStart = p.Position; var name = p.Name();
        // trigger.c checks this before schema lookup or duplicate-name checks,
        // including TEMP and IF NOT EXISTS names that already exist.
        if (temporary && type == "trigger" && name.Schema is not null)
            throw new EngineException(ResultCode.Error, "temporary trigger may not have qualified name");
        var schema = SchemaForCreate(name.Schema, temporary); schema.Refresh();
        if (type == "trigger" && name.Schema is null && !temporary)
        {
            var probe = p; while (!probe.End && !probe.Take("ON")) probe.Position++;
            if (!probe.End)
            {
                var target = probe.Name();
                var owner = SchemaSearch().FirstOrDefault(s => (target.Schema is null || SchemaNames.Equal(s.Name, target.Schema)) &&
                    (s.Catalog.Tables.ContainsKey(target.Name) || s.Catalog.Views.ContainsKey(target.Name)));
                if (owner?.Name == "temp") schema = owner;
            }
        }
        CreateNameExists(schema, type, name.Name, conditional, p.Tokens[nameStart + (name.Schema is null ? 0 : 2)].Text);
    }

    private (string Type,QualifiedName Name,DatabaseSchema? Schema,SchemaEntry? Entry) ResolveDropObject(ref CommandTokens p)
    {
        string type = p.Identifier().ToLowerInvariant(); bool conditional = p.Take("IF"); if (conditional) p.Expect("EXISTS");
        bool tableOrView=type is "table" or "view";
        QualifiedName name = p.Name();
        if(name.Schema is not null && SchemaNames.Equal(name.Schema,"temp"))SchemaForCreate("temp",true,pragma:true);
        DatabaseSchema? schema = name.Schema == null
            ? SchemaSearch().FirstOrDefault(s => s.Catalog.Entries.Any(e => (e.Type == type || tableOrView && e.Type is "table" or "view") && SchemaNames.Equal(e.Name, name.Name) && (type!="trigger" || s.Catalog.Triggers.ContainsKey(e.Name)))) : Schemas.GetValueOrDefault(name.Schema);
        SchemaEntry? entry = schema?.Catalog.Entries.FirstOrDefault(e => (e.Type == type || tableOrView && e.Type is "table" or "view") && SchemaNames.Equal(e.Name, name.Name));
        if(type=="trigger" && schema is not null && !schema.Catalog.Triggers.ContainsKey(name.Name))entry=null;
        // build.c locates the object before reporting a missing DROP target.
        // An unknown qualifier is an absent object, including IF EXISTS and
        // names that would designate a protected table in a real schema.
        if(tableOrView && (name.Schema is null || schema is not null) && (SchemaNames.Equal(name.Name,"sqlite_schema") || SchemaNames.Equal(name.Name,"sqlite_master") ||
            (name.Schema is null || SchemaNames.Equal(name.Schema,"temp")) && (SchemaNames.Equal(name.Name,"sqlite_temp_schema") || SchemaNames.Equal(name.Name,"sqlite_temp_master"))))
            throw new EngineException(ResultCode.Error,"table "+(name.Name.Contains("temp",StringComparison.OrdinalIgnoreCase)?"sqlite_temp_master":"sqlite_master")+" may not be dropped");
        if(entry is null)
        {if(!conditional)throw new EngineException(ResultCode.Error,$"no such {type}: "+(name.Schema is null?name.Name:name.Schema+"."+name.Name));return(type,name,schema,null);}
        if(type=="index" && schema!.Catalog.Indexes.TryGetValue(name.Name,out var index) && index.Sql is null)
            throw new EngineException(ResultCode.Error,"index associated with UNIQUE or PRIMARY KEY constraint cannot be dropped");
        if(name.Name.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase) &&
            !(type=="table" && (name.Name.StartsWith("sqlite_stat",StringComparison.OrdinalIgnoreCase) || name.Name.StartsWith("sqlite_parameters",StringComparison.OrdinalIgnoreCase))))
            throw new EngineException(ResultCode.Error,$"{type} {name.Name} may not be dropped");
        if(tableOrView && entry.Type!=type)
            throw new EngineException(ResultCode.Error,$"use DROP {entry.Type.ToUpperInvariant()} to delete {entry.Type} {entry.Name}");
        return(type,name,schema,entry);
    }

    internal void ValidateDropSchemaObject(ControlCommand command)
    {
        var tokens=new CommandTokens(command.Tokens);tokens.Expect("DROP");
        var (type,name,schema,entry)=ResolveDropObject(ref tokens);
        if(entry is null)return;
        // build.c/sqlite3ClearStatTables emits a real DELETE while preparing
        // table/index drops. Views do not remove statistics.
        if(type is "table" or "index" && schema!.Catalog.Tables.ContainsKey("sqlite_stat1"))
            Authorize("DELETE","sqlite_stat1",schema:schema.Name);
    }

    private void DropSchemaObject(ref CommandTokens p)
    {
        var (type,name,owner,entry)=ResolveDropObject(ref p);
        if(entry is null)return;
        var schema=owner!;
        // OP_Destroy protects other active programs, including suspended
        // RETURNING writers and readers in another attached database.
        // Virtual tables use OP_VDestroy's per-instance protection below;
        // unrelated active table readers do not block their destruction.
        bool virtualTable = type == "table" && schema.Catalog.VirtualTables.ContainsKey(name.Name);
        if (!virtualTable && type is "table" or "index" && (_rowGenerations.Count != 0 || Schemas.Values.Any(HasSchemaReader)))
            throw new EngineException(ResultCode.Locked, "database table is locked");
        EnlistWrite(schema, reserveOnly: true);
        EnlistWrite(schema);
        if(_defensive && _virtualCallbackDepth==0 && ShadowTable(schema,name.Name))throw new EngineException(ResultCode.Error,"table "+name.Name+" may not be dropped");
        if(type=="table" && DropVirtual(schema,name.Name)) return;
        if (type == "table" && ForeignKeys)
        {
            var droppingTable = new ResolvedTable(schema, schema.Catalog.Tables[name.Name]);
            // fkey.c sqlite3FkDropTable only emits DELETE for a referenced parent,
            // or a deferred child while the transaction has outstanding violations.
            bool incoming = schema.Catalog.Tables.Values.Any(t => t.ForeignKeys.Any(k => SchemaNames.Equal(k.ParentTable, name.Name)));
            bool deferred = droppingTable.Table.ForeignKeys.Any(k => k.Deferred || DeferForeignKeys);
            if (incoming || deferred) Changes = 0;
            if (incoming || deferred && HasDeferredForeignKeyViolation())
            {
                Changes = 0;
                long deleted = 0;
                foreach (SqlRow row in ReadRows(droppingTable))
                { RemoveOne(droppingTable, row, fireTriggers: false, ignoreForeignKeyMismatch: true); deleted++; }
                // Validate the affected children before roots move. Unrelated
                // malformed constraints are not part of DROP's implicit DELETE.
                ActiveWriteScope?.ValidateBeforeReturning();
                Changes = deleted; TotalChanges += deleted; ActiveWriteScope?.RecordChanges(deleted);
            }
        }
        if (type is "table" or "index" && schema.Catalog.Tables.TryGetValue("sqlite_stat1", out var stats))
        {
            int column = stats.RequireColumn(type=="table"?"tbl":"idx");
            var target=new ResolvedTable(schema,stats);
            foreach (SqlRow row in ReadRows(target))
            {
                if (SchemaNames.Equal(row.Values[column].GetText(), name.Name))DeleteRow(target,row);
            }
        }
        var entries = schema.Catalog.Entries.ToList();
        List<SchemaEntry> dropping = type is "table" or "view" ? entries.Where(e => SchemaNames.Equal(e.TableName, name.Name)).ToList() : [entry];
        // Drop higher roots first so auto-vacuum relocation does not move another root being deleted.
        foreach (SchemaEntry item in dropping.OrderByDescending(e => e.RootPage))
        {
            if (item.RootPage != 0)
            {
                uint moved = schema.Tree.DropTree(item.RootPage);
                if (moved != 0)
                {
                    int i = entries.FindIndex(e => e.RootPage == moved);
                    if (i >= 0) { entries[i] = entries[i] with { RootPage = item.RootPage }; StoreSchemaEntry(schema, entries[i]); }
                }
            }
            schema.Tree.DeleteTable(1, item.RowId);
            // Auto-vacuum may move a surviving root into the slot just freed.
            // A later DROP root must resolve that live entry, not the deleted
            // index/table entry that previously occupied the same page.
            entries.RemoveAll(e => e.RowId == item.RowId);
        }
        if (type == "table" && schema.Catalog.Tables.TryGetValue("sqlite_sequence", out TableDefinition? sequence))
        {
            var target=new ResolvedTable(schema,sequence);int column=sequence.RequireColumn("name");
            foreach(SqlRow row in ReadRows(target))
                if(SchemaNames.Equal(row.Values[column].GetText(),name.Name))DeleteRow(target,row);
        }
        if (type is "table" or "view" && schema.Name != "temp" && Schemas.TryGetValue("temp", out DatabaseSchema? temp))
        {
            bool changed = false;
            foreach (TriggerDefinition trigger in temp.Catalog.Triggers.Values.Where(t => SchemaNames.Equal(t.TableName, name.Name) && SchemaNames.Equal(t.TableSchema ?? "temp", schema.Name)).ToArray())
            { EnlistWrite(temp); temp.Tree.DeleteTable(1, temp.Catalog.Entries.Single(e => e.Type == "trigger" && SchemaNames.Equal(e.Name, trigger.Name)).RowId); changed = true; }
            if (changed) SchemaChanged(temp);
        }
        SchemaChanged(schema);
    }

    private void AlterSchemaObject(string sql, ref CommandTokens p)
    {
        p.Expect("TABLE"); QualifiedName name = p.Name(); ResolvedTable resolved = ResolveTable(name);
        DatabaseSchema schema = resolved.Schema; TableDefinition table = resolved.Table;
        if (table.Name.StartsWith("sqlite_", StringComparison.OrdinalIgnoreCase)) throw new EngineException(ResultCode.Error,
            $"table {(SchemaNames.Equal(table.Name,"sqlite_schema")?"sqlite_master":table.Name)} may not be altered");
        if(_defensive && _virtualCallbackDepth==0 && ShadowTable(schema,table.Name))
            throw new EngineException(ResultCode.Error,"table "+table.Name+" may not be altered");
        if(resolved.View is not null || resolved.Virtual is not null)
        {
            bool rename=p.Is("RENAME"),renameTable=rename && p.Position+1<p.Tokens.Count && p.Tokens[p.Position+1].Is("TO");
            if(resolved.View is not null && renameTable)throw new EngineException(ResultCode.Error,"view "+table.Name+" may not be altered");
            if(!renameTable)
            {
                if(p.Is("ADD") && !p.Tokens[p.Position+1].Is("CONSTRAINT") && !p.Tokens[p.Position+1].Is("CHECK"))
                    throw new EngineException(ResultCode.Error,resolved.View is not null?"Cannot add a column to a view":"virtual tables may not be altered");
                if (resolved.Virtual is not null && !schema.Catalog.VirtualTables.ContainsKey(table.Name))
                    throw new EngineException(ResultCode.Error, "table " + table.Name + " may not be altered");
                string operation=rename?"rename columns of":p.Is("DROP") && !p.Tokens[p.Position+1].Is("CONSTRAINT")?"drop column from":"edit constraints of";
                throw new EngineException(ResultCode.Error,"cannot "+operation+" "+(resolved.View is not null?"view":"virtual table")+" \""+table.Name+"\"");
            }
            var targetName=p;targetName.Expect("RENAME");targetName.Expect("TO");string renamed=targetName.Identifier();
            if(schema.Catalog.Entries.Any(e=>SchemaNames.Equal(e.Name,renamed)))
                throw new EngineException(ResultCode.Error,"there is already another table or index with this name: "+renamed);
        }
        EnlistWrite(schema, reserveOnly: true);
        EnlistWrite(schema);
        SchemaEntry entry = schema.Catalog.Entries.FirstOrDefault(e => e.Type == "table" && SchemaNames.Equal(e.Name, table.Name))
            ??throw new EngineException(ResultCode.Error,"table "+table.Name+" may not be altered");
        CheckShadowWrite(resolved);
        string definitionSql = table.Sql;
        if (WritableSchema && schema.Tree.SeekTable(1, entry.RowId) is { } storedDefinition)
            definitionSql = RecordCodec.Decode(storedDefinition.Record, schema.Tree.Encoding)[4].GetText();
        if(resolved.Virtual is not null)
        {
            if(!p.Take("RENAME") || !p.Take("TO"))throw new EngineException(ResultCode.Error,"virtual tables may not be altered");
            RenameVirtual(resolved,p.Identifier());return;
        }
        if (p.Take("RENAME"))
        {
            if (p.Take("TO")) RenameTable(schema, table, p.Identifier());
            else
            {
                p.Take("COLUMN"); string oldName=p.Identifier();p.Expect("TO");
                bool quoted=p.Tokens[p.Position].Text[0] is '\'' or '"' or '`' or '[';
                RenameColumn(schema,table,oldName,p.Identifier(),quoted);
            }
            return;
        }
        if (p.Take("ADD"))
        {
            if (p.Is("CONSTRAINT") || p.Is("CHECK"))
            {
                string constraint = ConstraintSql(sql, p.Tokens, p.Position);
                if (p.Is("CONSTRAINT"))
                {
                    string constraintName = SqlText.UnquoteIdentifier(p.Tokens[p.Position + 1].Text);
                    if (table.Checks.Any(c => c.Name != null && SchemaNames.Equal(c.Name, constraintName)) || table.ForeignKeys.Any(c => c.Name != null && SchemaNames.Equal(c.Name, constraintName)))
                        throw new EngineException(ResultCode.Error, $"constraint {constraintName} already exists");
                }
                ApplyTableSql(schema, entry, InsertTableColumn(definitionSql, constraint, true), validate: true); return;
            }
            p.Take("COLUMN"); string definition = SliceSql(sql, p.Tokens, p.Position, p.Tokens.Count).TrimEnd().TrimEnd(';').TrimEnd();
            string newSql = InsertTableColumn(table.Sql, definition); TableDefinition changed;
            try{changed=TableDefinition.Parse(newSql);}
            catch(EngineException error) when(error.Message.StartsWith("unknown datatype for ",StringComparison.Ordinal) || error.Message.StartsWith("missing datatype for ",StringComparison.Ordinal))
            {throw new EngineException(ResultCode.Error,$"error in table {table.Name} after add column: {error.Message}",error);}
            ColumnDefinition column = changed.Columns[^1];
            CheckAlterRowidAlias(table,column.Name,"add");
            if(column.PrimaryKeyPosition!=0)throw new EngineException(ResultCode.Error,"Cannot add a PRIMARY KEY column");
            if(changed.UniqueConstraints.Count!=table.UniqueConstraints.Count)throw new EngineException(ResultCode.Error,"Cannot add a UNIQUE column");
            // alter.c/sqlite3ValueFromExpr accepts literal values, CAST, and
            // nested unary signs. Parentheses alone do not make a default
            // non-constant. The native restrictions apply to nonempty tables.
            bool? empty=null;
            bool Empty()=>empty??=schema.Tree.HasEmptyRoot(table.RootPage);
            if (column.GeneratedSql != null && column.Stored && !Empty()) throw new EngineException(ResultCode.Error, "cannot add a STORED column");
            // alter.c checks a REFERENCES default before evaluating whether
            // it is constant. Only an absent/literal NULL default is exempt.
            if (ForeignKeys && changed.ForeignKeys.Count != table.ForeignKeys.Count && column.GeneratedSql is null &&
                column.DefaultExpressionSql is { } foreignDefault && ParsedExpression(foreignDefault) is not LiteralExpression { Value.Type:StorageClass.Null } && !Empty())
                throw new EngineException(ResultCode.Error, "Cannot add a REFERENCES column with non-NULL default value");
            if (column.DefaultExpressionSql is { } defaultSql && !IsAlterConstant(defaultSql) && !Empty()) throw new EngineException(ResultCode.Error, "Cannot add a column with non-constant default");
            if (column.NotNull && column.GeneratedSql is null && !Empty() && EvalSql(column.DefaultExpressionSql??"NULL",null,[],pure:true).Type==StorageClass.Null)
                throw new EngineException(ResultCode.Error, "Cannot add a NOT NULL column with default value NULL");
            if(changed.Strict && column.DefaultExpressionSql is { } strictDefault && !Empty())
            {
                var value=EvalSql(strictDefault,null,[],pure:true);
                if(!column.IsAnyType)value=value.ApplyAffinity(column.Affinity);
                if(value.Type!=StorageClass.Null && (column.StrictStorageMask & (1 << (int)value.Type))==0)
                    throw new EngineException(ResultCode.Error,"type mismatch on DEFAULT");
            }
            try{SqlSemanticValidator.ValidateTableExpressions(this,changed,schema.Name);}
            catch(Exception error) when(error is EngineException or SqlParseException)
            {
                // resolve.c suppresses absent application functions while
                // reloading schema. The subsequent quick_check compilation
                // reports them through expr.c; private ALTER functions are
                // rejected earlier by the init.busy==2 guard instead.
                if(error.Message.StartsWith("no such function: ",StringComparison.Ordinal))
                {
                    string function=error.Message[18..];
                    if(function.ToLowerInvariant() is not ("sqlite_rename_column" or "sqlite_rename_table" or
                        "sqlite_rename_test" or "sqlite_drop_column" or "sqlite_rename_quotefix" or
                        "sqlite_drop_constraint" or "sqlite_fail" or "sqlite_add_constraint" or "sqlite_find_constraint"))
                        throw new EngineException(ResultCode.Error,$"unknown function: {function}()",error);
                }
                throw new EngineException(ResultCode.Error,$"error in table {table.Name} after add column: {error.Message}",error);
            }
            StoreSchemaEntry(schema, entry with { Sql = newSql }); SchemaChanged(schema);
            // alter.c only scans existing records when constraints or STRICT typing
            // require it. Ordinary added columns are supplied from their default
            // when an older, shorter record is subsequently read.
            if (changed.Checks.Count != 0 || column.NotNull && column.GeneratedSql != null || changed.Strict)
            {
                TableDefinition current = schema.Catalog.Tables[table.Name];
                try
                {
                    foreach (SqlRow row in ReadRows(new(schema, current)))
                        RowConstraints.Validate(current, row.Values,
                            (expression, values) => EvalSql(expression, SqlRow.Single(current, row.RowId, values), [], pure:true, generated:true),
                            overrideConflict: ConflictAction.Abort,
                            evaluateCheck: (expression, values) => EvalSql(expression, SqlRow.Single(current, row.RowId, values), [], pure:true, predicate:true));
                }
                catch (EngineException error) when (error.Data.Contains(RowConstraints.ConflictActionDataKey) &&
                    error.Code is ResultCode.ConstraintCheck or ResultCode.ConstraintNotNull or ResultCode.ConstraintDatatype)
                {
                    // alter.c reads quick_check in row order. Its RAISE reports
                    // SQLITE_ERROR, without a constraint name or column suffix;
                    // existing-row validation never applies IGNORE/REPLACE.
                    string message = error.Code switch
                    {
                        ResultCode.ConstraintCheck => "CHECK constraint failed",
                        ResultCode.ConstraintDatatype => "type mismatch on DEFAULT",
                        _ => "NOT NULL constraint failed"
                    };
                    throw new EngineException(ResultCode.Error, message, error);
                }
            }
            return;
        }
        if (p.Take("DROP"))
        {
            if (p.Take("CONSTRAINT"))
            {
                // Direct writable_schema updates do not reload the parsed
                // catalog. ALTER edits the current sqlite_schema row, as does
                // SQLite's nested UPDATE using sqlite_drop_constraint().
                ApplyTableSql(schema, entry, RemoveConstraint(definitionSql, p.Identifier(), null), false);
                return;
            }
            p.Take("COLUMN"); string column = p.Identifier(); DropColumn(schema, table, entry, column); return;
        }
        if (p.Take("ALTER"))
        {
            p.Take("COLUMN"); string column = p.Identifier();
            if(table.FindColumn(column)<0)throw new EngineException(ResultCode.Error,"no such column: "+column);
            if (p.Take("DROP")) { p.Expect("NOT"); p.Expect("NULL"); ApplyTableSql(schema, entry, RemoveConstraint(definitionSql, null, column), false); return; }
            p.Expect("SET"); string constraint = ConstraintSql(sql, p.Tokens, p.Position); p.Expect("NOT"); p.Expect("NULL");
            string newSql = AppendColumnConstraint(RemoveConstraint(definitionSql, null, column), column, constraint);
            ApplyTableSql(schema, entry, newSql, true); return;
        }
        throw new EngineException(ResultCode.Error, "Unsupported ALTER TABLE operation.");
    }

    private void ApplyTableSql(DatabaseSchema schema, SchemaEntry entry, string sql, bool validate)
    {
        if (WritableSchema && !Defensive && !validate)
        {
            StoreSchemaEntry(schema, entry with { Sql = sql }); SchemaChanged(schema);
            return;
        }
        TableDefinition table = TableDefinition.Parse(sql);
        _ = SqlCompiler.Compile(this, SqlParser.ParseForExecution(sql, Limits));
        StoreSchemaEntry(schema, entry with { Sql = sql }); SchemaChanged(schema);
        if (!validate) return;
        foreach (SqlRow row in ReadRows(new(schema, schema.Catalog.Tables[entry.Name])))
            try { RowConstraints.Validate(table, row.Values, (expression, values) => EvalSql(expression, SqlRow.Single(table, row.RowId, values), [],pure:true,generated:true), evaluateCheck: (expression, values) => EvalSql(expression, SqlRow.Single(table, row.RowId, values), [],pure:true,predicate:true)); }
            catch (EngineException e) when (e.PrimaryCode == ResultCode.Constraint) { throw new EngineException(ResultCode.Constraint, "constraint failed", e); }
    }

    private void RenameTable(DatabaseSchema schema, TableDefinition table, string newName)
    {
        if((!WritableSchema || Defensive) && newName.StartsWith("sqlite_",StringComparison.OrdinalIgnoreCase))throw new EngineException(ResultCode.Error,$"object name reserved for internal use: {newName}");
        if (schema.Catalog.Tables.ContainsKey(newName) || schema.Catalog.Views.ContainsKey(newName) || schema.Catalog.Indexes.ContainsKey(newName)) throw new EngineException(ResultCode.Error, $"there is already another table or index with this name: {newName}");
        ValidateAlterSchema(schema,"");
        foreach (SchemaEntry cached in schema.Catalog.Entries)
        {
            var entry = cached;
            // alter.c rewrites the persisted catalog, even when a prior
            // writable_schema update left parsed definitions cached.
            if (schema.Tree.SeekTable(1, entry.RowId) is not { } stored) continue;
            var storedValues = RecordCodec.Decode(stored.Record, schema.Tree.Encoding);
            entry = entry with { Sql = storedValues[4].Type == StorageClass.Null ? null : SqlUtf8.GetString(storedValues[4].Reencode(TextEncoding.Utf8).Bytes) };
            bool owner = SchemaNames.Equal(entry.TableName, table.Name);
            Dictionary<int,bool>? sources=null;
            // alter.c leaves an unresolvable view/trigger unchanged when
            // writable_schema explicitly permits a malformed schema.
            if(entry.Sql is not null && entry.Type is "view" or "trigger")
                try{sources=[];_=ResolveRenameColumns(schema,entry,table,sources);}
                catch(Exception error) when(WritableSchema && !Defensive && error is EngineException or SqlParseException){continue;}
            string? rewritten = entry.Sql == null ? null : RewriteTableReferences(entry.Sql, table.Name, newName, entry.Type == "table" && owner,sources);
            string name = entry.Type == "table" && owner ? newName : entry.Name;
            if (entry.Type == "index" && owner && entry.Sql == null && entry.Name.StartsWith("sqlite_autoindex_", StringComparison.Ordinal))
                name = "sqlite_autoindex_" + newName + entry.Name[("sqlite_autoindex_" + table.Name).Length..];
            if (owner || rewritten != entry.Sql) StoreSchemaEntry(schema, entry with { Name = name, TableName = owner ? newName : entry.TableName, Sql = rewritten });
        }
        if (schema.Catalog.Tables.TryGetValue("sqlite_sequence", out TableDefinition? sequence))
        {
            // writable_schema permits a custom sqlite_sequence, including an
            // index-root table. alter.c's nested UPDATE uses its declared
            // storage layout and updates any indexes on the name column.
            var target=new ResolvedTable(schema,sequence);
            int nameColumn=sequence.RequireColumn("name");
            foreach (SqlRow row in ReadRows(target))
            {
                if(!SchemaNames.Equal(row.Values[nameColumn].GetText(),table.Name))continue;
                DeleteRow(target,row);
                row.Values[nameColumn]=SqlValue.FromText(newName);
                WriteRow(target,row,recordForeignKeys:false);
            }
        }
        DatabaseSchema? changedTemp=RewriteTempTableReferences(schema,table,newName);
        SchemaChanged(schema);
        if(changedTemp is not null){SchemaChanged(changedTemp);ValidateAlterSchema(changedTemp," after rename");}
        ValidateAlterSchema(schema," after rename");
    }

    private void RenameColumn(DatabaseSchema schema, TableDefinition table, string oldName, string newName,bool quoted)
    {
        CheckAlterRowidAlias(table,oldName,"rename from");CheckAlterRowidAlias(table,newName,"rename to");
        int column=table.FindColumn(oldName);
        if(column<0)throw new EngineException(ResultCode.Error,"no such column: "+SchemaNames.Quote(oldName));
        if (table.FindColumn(newName) is var existing && existing>=0 && existing!=column) throw new EngineException(ResultCode.Error, $"error in table {table.Name} after rename: duplicate column name: {newName}");
        ValidateAlterSchema(schema,"");
        foreach (SchemaEntry entry in schema.Catalog.Entries)
        {
            if (entry.Sql == null) continue;
            bool owner = SchemaNames.Equal(entry.TableName, table.Name);
            Dictionary<int,bool>? resolved;
            try{resolved=entry.Type is "view" or "trigger" ? ResolveRenameColumns(schema,entry,table):null;}
            catch(Exception error) when(WritableSchema && !Defensive && error is EngineException or SqlParseException){continue;}
            string rewritten = owner || entry.Type is "view" or "trigger"
                ? RewriteColumnReferences(entry.Sql, entry.Type, table.Name, oldName, newName,quoted,resolved,owner)
                : RewriteForeignKeyColumn(entry.Sql, table.Name, oldName, newName,quoted);
            if (rewritten != entry.Sql) StoreSchemaEntry(schema, entry with { Sql = rewritten });
        }
        DatabaseSchema? changedTemp=null;
        if(schema.Name!="temp")
        {
            var temp=SchemaForCreate("temp",true,pragma:true);
            ValidateAlterSchema(temp,"");
            foreach(var entry in temp.Catalog.Entries)
            {
                if(entry.Sql is null || entry.Type is not ("view" or "trigger"))continue;
                bool owner=entry.Type=="trigger" && SchemaNames.Equal(entry.TableName,table.Name) &&
                    SchemaNames.Equal(temp.Catalog.Triggers[entry.Name].TableSchema??"temp",schema.Name);
                Dictionary<int,bool> resolved;
                try{resolved=ResolveRenameColumns(temp,entry,table);}
                catch(Exception error) when(WritableSchema && !Defensive && error is EngineException or SqlParseException){continue;}
                string rewritten=RewriteColumnReferences(entry.Sql,entry.Type,table.Name,oldName,newName,quoted,resolved,owner);
                if(rewritten!=entry.Sql){EnlistWrite(temp);StoreSchemaEntry(temp,entry with {Sql=rewritten});changedTemp=temp;}
            }
        }
        SchemaChanged(schema);
        if(changedTemp is not null){SchemaChanged(changedTemp);ValidateAlterSchema(changedTemp," after rename");}
        ValidateAlterSchema(schema," after rename");
    }

    private void DropColumn(DatabaseSchema schema, TableDefinition table, SchemaEntry entry, string name)
    {
        CheckAlterRowidAlias(table,name,"drop");
        int column = table.FindColumn(name);
        if(column<0)throw new EngineException(ResultCode.Error,$"no such column: \"{name}\"");
        ColumnDefinition definition = table.Columns[column];
        if(definition.PrimaryKeyPosition!=0)throw new EngineException(ResultCode.Error,$"cannot drop PRIMARY KEY column: \"{name}\"");
        if(table.UniqueConstraints.Any(k=>k.Columns.Count==1 && SchemaNames.Equal(k.Columns[0].ColumnName??"",name)))
            throw new EngineException(ResultCode.Error,$"cannot drop UNIQUE column: \"{name}\"");
        if (table.Columns.Count == 1) throw new EngineException(ResultCode.Error, $"cannot drop column \"{name}\": no other columns exist");
        // alter.c renameTestSchema resolves the complete schema before and
        // after editing sqlite_schema. Token-name searches miss quoted index
        // columns and incorrectly reject unrelated string literals/columns.
        if(schema.Name!="temp")SchemaForCreate("temp",true,pragma:true);
        ValidateAlterSchema(schema,"");
        string definitionSql=table.Sql;
        if(schema.Tree.SeekTable(1,entry.RowId) is { } stored)
        {
            definitionSql=RecordCodec.Decode(stored.Record,schema.Tree.Encoding)[4].GetText();
            if(definitionSql!=table.Sql)
            {
                try{if(!SchemaNames.Equal(TableDefinition.Parse(definitionSql).Name,table.Name))throw new EngineException(ResultCode.Corrupt,"database disk image is malformed");}
                catch(Exception error) when(error is SqlParseException or EngineException)
                {throw new EngineException(ResultCode.Corrupt,"database disk image is malformed",error);}
            }
        }
        string newSql=RemoveTableColumn(definitionSql,name);TableDefinition changed;
        try{changed=TableDefinition.Parse(newSql);_=SqlCompiler.Compile(this,SqlParser.ParseForExecution(newSql,Limits));}
        catch(Exception error) when(error is EngineException or SqlParseException)
        {throw new EngineException(ResultCode.Error,$"error in table {table.Name} after drop column: {error.Message}",error);}
        StoreSchemaEntry(schema,entry with {Sql=newSql});SchemaChanged(schema,reparseForDropColumn:true);
        ValidateAlterSchema(schema," after drop column");
        int storedIndex = Array.IndexOf(table.StorageOrder, column);
        if (storedIndex >= 0)
        {
            TextEncoding encoding = schema.Tree.Encoding;
            byte[] Rewrite(byte[] record)
            {
                SqlValue[] values = RecordCodec.Decode(record, encoding);
                int count = values.Length;
                if (storedIndex < count)
                {
                    Array.Copy(values, storedIndex + 1, values, storedIndex, count - storedIndex - 1);
                    count--;
                }
                return RecordCodec.Encode(values.AsSpan(0, count), encoding);
            }
            if (table.WithoutRowid) schema.Tree.ReplaceIndex(table.RootPage, schema.Tree.ReadIndex(table.RootPage).Select(Rewrite), TableKeyFields(changed));
            else schema.Tree.ReplaceTable(table.RootPage, schema.Tree.ReadTable(table.RootPage).Select(r => new BtreeRow(r.RowId, Rewrite(r.Record))));
        }
    }

    private static void CheckAlterRowidAlias(TableDefinition table,string column,string operation)
    {
        if(!table.WithoutRowid && (SchemaNames.Equal(column,"rowid") || SchemaNames.Equal(column,"oid") || SchemaNames.Equal(column,"_rowid_")))
            throw new EngineException(ResultCode.Error,$"cannot {operation} rowid alias: {column}");
    }

    private void ValidateAlterSchema(DatabaseSchema schema,string context)
    {
        if(WritableSchema && !Defensive)return;
        string? previousSchema=TriggerSchema;
        var previousBinding=TriggerBinding;
        bool previousValidation=SchemaNameValidation;SchemaNameValidation=true;
        try
        {
            TriggerSchema=schema.Name=="temp"?null:schema.Name;
            // ALTER reparses the current sqlite_schema text, which can differ
            // from its cached definition after a writable_schema update.
            foreach(var cached in schema.Catalog.Entries)
            {
                var entry=cached;
                if(schema.Tree.SeekTable(1,entry.RowId) is not { } stored)continue;
                var values=RecordCodec.Decode(stored.Record,schema.Tree.Encoding);
                entry=entry with {Sql=values[4].Type==StorageClass.Null?null:values[4].GetText()};
                if(entry.Sql is null || entry.Type is not ("index" or "view" or "trigger"))continue;
                try
                {
                    if(string.IsNullOrWhiteSpace(entry.Sql))throw new EngineException(ResultCode.Error,"");
                    if(entry.Type=="index")_=SqlCompiler.Compile(this,SqlParser.ParseForExecution(entry.Sql,Limits));
                    else if(entry.Type=="view")_=SqlCompiler.Compile(this,SqlParser.ParseForExecution(ViewDefinition.Parse(entry.Sql).SelectSql,Limits));
                    else
                    {
                        var trigger=TriggerDefinition.Parse(entry.Sql);
                        string? targetSchema=trigger.TableSchema??(schema.Name=="temp"?null:schema.Name);
                        if(schema.Name=="temp" && entry.Sql==cached.Sql &&
                            schema.Catalog.Triggers.TryGetValue(entry.Name,out var bound))targetSchema=bound.TableSchema;
                        var owner=ResolveTable(new(targetSchema,trigger.TableName));
                        TriggerBinding=(owner.Table,trigger.Event);TriggerDepth++;
                        try
                        {
                            if(trigger.WhenSql is { } when)_=SqlCompiler.Compile(this,SqlParser.ParseForExecution("SELECT "+when,Limits));
                            foreach(string body in trigger.Statements)_=SqlCompiler.Compile(this,SqlParser.ParseForExecution(body,Limits));
                        }
                        finally{TriggerDepth--;TriggerBinding=previousBinding;}
                    }
                }
                catch(Exception error) when(error is EngineException or SqlParseException)
                {throw new EngineException(ResultCode.Error,$"error in {entry.Type} {entry.Name}{context}: {error.Message}",error);}
            }
        }
        finally{TriggerSchema=previousSchema;TriggerBinding=previousBinding;SchemaNameValidation=previousValidation;}
    }

    private void VacuumSchema(ref CommandTokens p, SqlValue[] bindings)
    {
        if (!AutoCommit) throw new EngineException(ResultCode.Error, "cannot VACUUM from within a transaction");
        // backup.c permits same-connection VACUUM between backup steps. The
        // schema mutation version restarts that copy; live statements still
        // prohibit rebuilding the pages their cursors reference.
        if (ActiveReaders != ActiveBackupSources || WriteScopes.Count != 0) throw new EngineException(ResultCode.Error, "cannot VACUUM - SQL statements in progress");
        string name = !p.End && !p.Is("INTO") && !p.Is(";") ? p.Identifier() : "main"; DatabaseSchema schema = Schema(name);
        // vacuum.c leaves the temporary database alone for an in-place VACUUM.
        if(SchemaNames.Equal(name,"temp") && !p.Is("INTO"))return;
        // vacuum.c suppresses rowid publication while copying table data, then
        // inserts views/triggers/virtual tables into the new schema normally.
        // That final schema INSERT publishes its last (dense) catalog rowid.
        long? schemaInsertRowid=schema.Catalog.Entries.Any(e=>e.Type is "view" or "trigger" || e.Type=="table" && e.RootPage==0)
            ?schema.Catalog.Entries.Count:null;
        if (p.Take("INTO"))
        {
            SqlValue filename = ExpressionRuntime.Evaluate(this, p.Expression(), null, bindings);
            if (filename.Type != StorageClass.Text) throw new EngineException(ResultCode.Error, "non-text filename");
            string path = filename.GetText();
            var vfs = Options.Vfs ?? PumaDB.Platform.PlatformVfs.Default;
            if (path != ":memory:" && path.Length != 0 && vfs.Exists(path))
            {
                using var file = vfs.Open(path, true, false);
                if (file.Length != 0)
                {
                    // ATTACH validates an existing destination before VACUUM
                    // rejects its contents or compiles the source schema.
                    using var existing = PagePager.Open(path, Options.Storage with
                    { ReadOnly = true, Create = false, CheckpointOnClose = false }, vfs);
                    throw new EngineException(ResultCode.Error, "output file already exists");
                }
            }
            var schemaSql = ValidateVacuumSchemaSql(schema);
            var storage=schema.Pager.Options with
            {
                PageSize=schema.RequestedPageSize??schema.Pager.PageSize,
                // vacuum.c opens the output independently of the source's
                // read-only flag. A read-only source can create a writable copy.
                // Use the schema's current synchronous/fullfsync settings too.
                ReadOnly=false, Create=true
            };
            using PagePager destination = path==":memory:"?PagePager.CreateMemory(storage):path.Length==0?PagePager.CreateTemporary(storage,vfs):PagePager.Open(path,storage,vfs);
            // vacuum.c builds the new image once and commits it once. A raw
            // backup followed by a rebuild publishes/writes the same payload
            // twice and retains an unnecessary whole-table intermediate image.
            var destinationTree=new BtreeDatabase(destination);
            schema.Tree.CopyTo(destinationTree,schema.RequestedAutoVacuum is int requested?requested!=0:null,schema.RequestedAutoVacuum==2,schemaSql,HasProgress?Tick:null,VacuumCollationKeys(schema),VacuumObsoleteSequenceRoot(schema),schema.RequestedReservedBytes);
            destinationTree.SchemaCookie=unchecked(schema.Tree.SchemaCookie+1);
            destination.Commit(); destination.Checkpoint(CheckpointMode.Truncate, batchPages: true);
        }
        else
        {
            try
            {
                // vacuum.c starts BEGIN IMMEDIATE before reading the source
                // schema. Preparation may have opened an unused older read;
                // discard it, reserve the writer and reload the current cookie.
                // A peer commit while the busy handler waits must be included.
                EndIdleReads();
                if (schema.Pager.AutoCommit) schema.Pager.Begin(TransactionMode.Immediate);
                else schema.Pager.BeginWrite();
                schema.Refresh();
                schemaInsertRowid=schema.Catalog.Entries.Any(e=>e.Type is "view" or "trigger" || e.Type=="table" && e.RootPage==0)
                    ?schema.Catalog.Entries.Count:null;
                var schemaSql = ValidateVacuumSchemaSql(schema);
                schema.Tree.Rebuild(schema.RequestedAutoVacuum is int requested ? requested != 0 : null, schema.RequestedAutoVacuum == 2,schemaSql,HasProgress?Tick:null,VacuumCollationKeys(schema),VacuumObsoleteSequenceRoot(schema),schema.RequestedReservedBytes);
                // Rebuild already advances the schema cookie once.
                SchemaChanged(schema, incrementCookie: false); schema.Pager.Commit(); schema.RequestedAutoVacuum = null;
            }
            catch { schema.Pager.Rollback(); schema.Invalidate(); throw; }
        }
        if(schemaInsertRowid is { } rowid)LastInsertRowId=rowid;
    }

    private static uint VacuumObsoleteSequenceRoot(DatabaseSchema schema)
        =>schema.Catalog.Tables.TryGetValue("sqlite_sequence",out var sequence) &&
            !schema.Catalog.Tables.Values.Any(table=>table.AutoIncrement)?sequence.RootPage:0;

    private Dictionary<uint,KeyField[]>? VacuumCollationKeys(DatabaseSchema schema)
    {
        if(!HasApplicationCollations && !HasUnresolvedCollations)return null;
        Dictionary<uint,KeyField[]>? result=null;
        foreach(var table in schema.Catalog.Tables.Values)
        {
            if(table.WithoutRowid)Add(table.RootPage,TableFields(table));
        }
        foreach(var index in schema.Catalog.Indexes.Values)
            if(schema.Catalog.Tables.TryGetValue(index.TableName,out var table))Add(index.RootPage,IndexFields(index,table));
        return result;
        void Add(uint root,KeyField[] fields)
        {
            if(!fields.Any(field=>(int)field.Collation>=3))return;
            foreach(var field in fields)RequireCollation(field.Collation);
            (result??=new()).Add(root,fields);
        }
    }

    private Dictionary<long,string>? ValidateVacuumSchemaSql(DatabaseSchema schema)
    {
        // vacuum.c compiles stored table definitions before indexes. Read the
        // actual schema records: writable_schema can leave the catalog cached.
        var indexes = new List<(long RowId,string Sql)>();
        Dictionary<long,string>? rewritten = null;
        foreach (var row in schema.Tree.ReadTable(1))
        {
            var fields = RecordCodec.Decode(row.Record, schema.Tree.Encoding);
            if (fields.Length < 5 || fields[4].Type == StorageClass.Null) continue;
            string type = fields[0].GetText();
            if (type != "table" && type != "index") continue;
            if (type == "table" && (fields[1].GetText() == "sqlite_sequence" ||
                fields[3].Type != StorageClass.Null && fields[3].ToInteger() <= 0)) continue;
            string sql = fields[4].GetText();
            // Preserve execSql's guard against arbitrary injected statements.
            if (!sql.StartsWith("CRE", StringComparison.Ordinal) && !sql.StartsWith("INS", StringComparison.Ordinal)) continue;
            // vacuum.c recreates physical tables/indexes through CREATE, which
            // omits statement terminators. Views, triggers and virtual-table
            // definitions are copied verbatim. Keep ordinary canonical SQL
            // allocation-free and pass rare writable_schema repairs to the
            // existing image rebuild instead of writing the catalog twice.
            if (type == "index") indexes.Add((row.RowId,sql));
            else Validate(row.RowId,sql,false);
        }
        foreach (var index in indexes) Validate(index.RowId,index.Sql,true);
        return rewritten;

        void Validate(long rowid,string sql,bool index)
        {
            var parsed=SqlParser.ParseForExecution(sql,Limits);var tokens=parsed.Tokens;
            int last=tokens.Count-1;
            bool semicolon=tokens[last].Is(";");
            int end=semicolon?tokens[last--].Start:parsed.TailOffset;
            // Match build.c's CREATE boundary. Indexes and table options
            // retain their final whitespace; ordinary tables end at ')'.
            if(!index && !tokens[last].Is("STRICT") && !tokens[last].Is("ROWID"))end=tokens[last].End;
            string normalized=SqlText.SliceUtf8(sql,0,end);
            if(normalized.Length!=sql.Length)(rewritten??=[])[rowid]=normalized;
        }
    }

    private static KeyField[] TableKeyFields(TableDefinition table) => table.PrimaryKey?.Columns.Select(t => new KeyField(t.ResolvedCollation, t.Descending)).ToArray() ?? [];
    private IEnumerable<DatabaseSchema> SchemaSearch() => Schemas.Values.OrderBy(s => s.Name == "temp" ? 0 : s.Name == "main" ? 1 : 2);
    private void InsertSchemaEntry(DatabaseSchema schema, string type, string name, string table, uint root, string? sql)
    {
        long id = checked((schema.Tree.LastRowId(1) ?? 0) + 1);
        StoreSchemaEntry(schema, new(id, type, name, table, root, sql));
    }
    private void StoreSchemaEntry(DatabaseSchema schema, SchemaEntry entry)
    {
        EnlistWrite(schema);
        byte[] record=SchemaCatalog.EncodeEntry(entry,schema.Tree.Encoding,Limits.ValueLength);
        schema.Tree.UpsertTable(1,entry.RowId,record);
    }
    private void SchemaChanged(DatabaseSchema schema, bool incrementCookie = true, bool reparseForDropColumn = false)
    {
        if (incrementCookie) schema.Tree.SchemaCookie++;
        MaintenanceMutationVersion++;
        if(!AutoCommit)_transactionSchemaChanged=true;
        schema.Invalidate(); schema.Refresh(reparseForDropColumn);
        // OP_ParseSchema aborts this statement if the newly built catalog
        // exceeds SQLITE_LIMIT_SCHEMA. Its roots and schema row roll back.
        if(schema.Catalog.ObjectCount>Limits[LimitCategory.Schema])
            throw new EngineException(ResultCode.Abort,"too many schema objects");
    }

    private static string SliceSql(string sql, IReadOnlyList<SqlToken> tokens, int start, int end) => start >= end ? "" : SqlText.SliceUtf8(sql, tokens[start].Start, tokens[end - 1].End - tokens[start].Start);
    private static void ValidateViewSchema(ViewDefinition view, string schema)
    {
        ValidateSchemaReferences(view.SelectSql, schema, "view", view.Name);
    }
    internal static void ValidateStoredSchemaReferences(SchemaCatalog catalog,string schema)
    {
        // trigger.c/sqlite3FixTriggerStep also validates persisted trigger
        // bodies after ATTACH. Their FROM qualifiers cannot follow a rename
        // of the database, unlike the historical ON-target qualifier.
        foreach(var trigger in catalog.Triggers.Values)
        {
            try
            {
                foreach(string body in trigger.Statements)
                    if(body.Contains('.'))
                    {SchemaParser.ValidateTriggerTarget(body,allowQualified:false);ValidateSchemaReferences(body,schema,"trigger",trigger.Name);}
            }
            catch(EngineException error) when(error.Code==ResultCode.Error)
            {throw new EngineException(ResultCode.Corrupt,$"malformed database schema ({trigger.Name}) - {error.Message}",error);}
        }
        foreach(var view in catalog.Views.Values)
        {
            try { if(view.SelectSql.Contains('.'))ValidateSchemaReferences(view.SelectSql,schema,"view",view.Name); }
            catch(EngineException error) when(error.Code==ResultCode.Error)
            {throw new EngineException(ResultCode.Corrupt,$"malformed database schema ({view.Name}) - {error.Message}",error);}
        }
    }
    private static void ValidateSchemaReferences(string sql, string schema, string kind, string name)
    {
        IReadOnlyList<SqlToken> tokens = SqlParser.ParseForExecution(sql).Tokens;
        var from = new List<bool> { false };
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Text == "(") { from.Add(from[^1] && i > 0 && (tokens[i - 1].Is("FROM") || tokens[i - 1].Is("JOIN") || tokens[i - 1].Text == ",")); continue; }
            if (tokens[i].Text == ")") { if (from.Count > 1) from.RemoveAt(from.Count - 1); continue; }
            if (tokens[i].Is("FROM")) from[^1] = true;
            else if (tokens[i].Is("SELECT") || tokens[i].Is("WHERE") || tokens[i].Is("GROUP") || tokens[i].Is("HAVING") || tokens[i].Is("ORDER") || tokens[i].Is("LIMIT") || tokens[i].Is("WINDOW") || tokens[i].Is("UNION") || tokens[i].Is("EXCEPT") || tokens[i].Is("INTERSECT")) from[^1] = false;
            if (!tokens[i].Is("FROM") && !tokens[i].Is("JOIN") && !(from[^1] && tokens[i].Text == ",")) continue;
            int next = i + 1;
            while (next < tokens.Count && tokens[next].Text == "(") next++;
            if (next + 2 < tokens.Count && tokens[next + 1].Text == "." && !SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[next].Text), schema))
                throw new EngineException(ResultCode.Error, $"{kind} {name} cannot reference objects in database {SqlText.UnquoteIdentifier(tokens[next].Text)}");
        }
    }
    private static bool ContainsIdentifier(string sql, string name)
    {
        IReadOnlyList<SqlToken> tokens = SqlParser.ParseForExecution(sql).Tokens;
        for (int i = 0; i < tokens.Count; i++)
            if (tokens[i].Kind != SqlTokenKind.STRING && SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[i].Text), name)) return true;
        return false;
    }
    private static readonly string[] TableConstraintKeywords = ["CONSTRAINT", "PRIMARY", "UNIQUE", "CHECK", "FOREIGN"];
    private static readonly string[] ColumnConstraintKeywords = ["CONSTRAINT", "PRIMARY", "UNIQUE", "CHECK", "REFERENCES", "NOT", "NULL", "DEFAULT", "COLLATE", "GENERATED", "AS"];
    private static readonly string[] ColumnReferenceExcludedKeywords = ["TABLE", "INDEX", "TRIGGER", "CONSTRAINT", "COLLATE", "REFERENCES", "FROM", "JOIN", "INTO", "UPDATE", "ON", "AS", "DEFAULT"];
    private static readonly string[] TableReferenceKeywords = ["REFERENCES", "FROM", "JOIN", "INTO", "UPDATE", "ON"];
    private static readonly string[] DroppableConstraintKeywords = ["NOT", "CHECK", "REFERENCES", "FOREIGN", "CONSTRAINT", "DEFAULT", "COLLATE", "GENERATED", "AS"];
    private static bool IsAny(SqlToken token, string[] keywords)
    {
        foreach (string keyword in keywords) if (token.Is(keyword)) return true;
        return false;
    }
    private static string RewriteColumnReferences(string sql, string type, string tableName, string oldName, string newName,bool quoted,
        Dictionary<int,bool>? resolved=null,bool owner=true)
    {
        IReadOnlyList<SqlToken> tokens = SqlParser.ParseForExecution(sql).Tokens; var skip = new HashSet<int>();
        var declarations=new HashSet<int>();
        var qualifiers = new HashSet<string>(SchemaNames.Comparer) { tableName };
        if (type == "trigger" && owner) { qualifiers.Add("old"); qualifiers.Add("new"); }
        for (int i = 0; i + 1 < tokens.Count; i++)
        {
            if (!tokens[i].Is("FROM") && !tokens[i].Is("JOIN") && !tokens[i].Is("UPDATE") && !tokens[i].Is("INTO")) continue;
            int target = i + 1;
            if (target + 2 < tokens.Count && tokens[target + 1].Text == ".") target += 2;
            if (!SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[target].Text), tableName)) continue;
            int alias = target + 1;
            if (alias < tokens.Count && tokens[alias].Is("AS")) alias++;
            if (alias < tokens.Count && tokens[alias].Kind == SqlTokenKind.ID) qualifiers.Add(SqlText.UnquoteIdentifier(tokens[alias].Text));
        }
        int header = 2; if (tokens.Count > 1 && tokens[1].Is("UNIQUE")) header++;
        for (int i = 0; i <= header && i < tokens.Count; i++) skip.Add(i);
        if (type == "table")
        {
            foreach ((int start, int end) in TableItems(tokens))
            {
                if (IsAny(tokens[start], TableConstraintKeywords)) continue;
                declarations.Add(start);
                for (int i = start + 1; i < end; i++)
                {
                    if (IsAny(tokens[i], ColumnConstraintKeywords)) break;
                    skip.Add(i);
                }
            }
        }
        else if(type=="index")
        {
            foreach(var (start,end) in TableItems(tokens))
            {
                int expressionEnd=end;
                if(tokens[expressionEnd-1].Is("ASC") || tokens[expressionEnd-1].Is("DESC"))expressionEnd--;
                if(expressionEnd-start>=3 && tokens[expressionEnd-2].Is("COLLATE"))expressionEnd-=2;
                if(expressionEnd==start+1)declarations.Add(start);
            }
        }
        for (int i = 0; i + 2 < tokens.Count; i++)
        {
            if (!tokens[i].Is("REFERENCES") || SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[i + 1].Text), tableName) || tokens[i + 2].Text != "(") continue;
            int depth = 0;
            for (int j = i + 2; j < tokens.Count; j++)
            { skip.Add(j); if (tokens[j].Text == "(") depth++; if (tokens[j].Text == ")" && --depth == 0) break; }
        }
        if (type == "trigger")
        {
            int start = -1;
            for (int i = 0; i < tokens.Count; i++)
            {
                if (tokens[i].Is("BEGIN")) { start = i + 1; continue; }
                // UPDATE OF belongs to the trigger's subject, not to a
                // table referenced later in its body (alter.c pColumns).
                if(start<0 && !owner)skip.Add(i);
                if (start < 0 || tokens[i].Text != ";") continue;
                string? target = null;
                for (int j = start; j + 1 < i; j++)
                    if (tokens[j].Is("INTO") || tokens[j].Is("UPDATE") || tokens[j].Is("FROM")) { target = SqlText.UnquoteIdentifier(tokens[j + 1].Text); break; }
                if (target == null || !SchemaNames.Equal(target, tableName))
                    for (int j = start; j < i; j++)
                    {
                        bool triggerColumn = owner && j > start + 1 && tokens[j - 1].Text == "." && (tokens[j - 2].Is("NEW") || tokens[j - 2].Is("OLD"));
                        if (!triggerColumn) skip.Add(j);
                    }
                start = i + 1;
            }
        }
        string quotedName = SchemaNames.Quote(newName);
        string Replacement(int i)
        {
            if(!quoted && tokens[i].Text[0] is not ('\'' or '"' or '`' or '['))return newName;
            // renameEditSql separates adjacent quoted identifiers so a
            // single-quoted column followed by a quoted type stays two tokens.
            return quotedName+(i+1<tokens.Count && tokens[i].End==tokens[i+1].Start && tokens[i+1].Text[0]=='"'?" ":"");
        }
        return ReplaceTokens(sql, tokens, (all, i) =>
        {
            if(resolved is not null && resolved.TryGetValue(all[i].Start,out bool bound))
                return bound && SchemaNames.Equal(SqlText.UnquoteIdentifier(all[i].Text),oldName)
                    ? Replacement(i) : null;
            if (skip.Contains(i) || all[i].Kind == SqlTokenKind.STRING && !declarations.Contains(i) || !SchemaNames.Equal(SqlText.UnquoteIdentifier(all[i].Text), oldName)) return null;
            if (i >= 2 && all[i - 1].Text == "." && !qualifiers.Contains(SqlText.UnquoteIdentifier(all[i - 2].Text))) return null;
            if (i > 0 && (IsAny(all[i - 1], ColumnReferenceExcludedKeywords) || all[i-1].Is("WITHOUT"))) return null;
            if (i + 1 < all.Count && (all[i + 1].Text == "(" || all[i + 1].Text == ".")) return null;
            // alter.c/renameEditSql preserves an unquoted token only when
            // both the old occurrence and the new identifier are unquoted.
            return Replacement(i);
        });
    }
    private static string RewriteTableReferences(string sql, string oldName, string newName, bool ownTable,Dictionary<int,bool>? sources=null)
    {
        IReadOnlyList<SqlToken> parsed = SqlParser.ParseForExecution(sql).Tokens;
        // Native FTS5 declares its shadow tables with single-quoted names.
        // SQLite accepts a STRING token in this identifier position. Rename
        // that declaration without rewriting equal string literals in defaults.
        int declaration = -1;
        if (ownTable) for (int i = 0; i < parsed.Count; i++) if (parsed[i].Is("TABLE"))
        {
            int name = i + 1;
            if (name < parsed.Count && parsed[name].Is("IF")) name += 3;
            if (name + 1 < parsed.Count && parsed[name + 1].Text == ".") name += 2;
            declaration = name; break;
        }
        int onTarget=-1;
        if(parsed.Count>0 && parsed[0].Is("CREATE"))
        {
            bool targetObject=false;
            for(int i=1;i<parsed.Count;i++)
            {
                if(parsed[i].Is("TRIGGER") || parsed[i].Is("INDEX"))targetObject=true;
                if(parsed[i].Is("AS") || parsed[i].Is("BEGIN"))break;
                if(!parsed[i].Is("ON"))continue;
                if(targetObject){onTarget=i+1;if(onTarget+1<parsed.Count && parsed[onTarget+1].Text==".")onTarget+=2;}
                break;
            }
        }
        bool alias = false;
        for (int i = 1; i < parsed.Count; i++)
            if (parsed[i - 1].Is("AS") && SchemaNames.Equal(SqlText.UnquoteIdentifier(parsed[i].Text), oldName)) { alias = true; break; }
        string quotedName = SchemaNames.Quote(newName);
        return ReplaceTokens(sql, parsed, (tokens, i) =>
        {
            if (i == declaration && SchemaNames.Equal(SqlText.UnquoteString(tokens[i].Text), oldName)) return quotedName;
            bool stringToken=tokens[i].Kind==SqlTokenKind.STRING;
            if(!SchemaNames.Equal(stringToken?SqlText.UnquoteString(tokens[i].Text):SqlText.UnquoteIdentifier(tokens[i].Text),oldName))return null;
            // Bind source tokens through the normal parser/resolver. This
            // includes comma joins while leaving discarded IN () subqueries
            // and same-named CTE references untouched, as alter.c does.
            if(sources?.TryGetValue(tokens[i].Start,out bool resolved)==true)return resolved?quotedName:null;
            if(stringToken && i!=onTarget && (i>0 && tokens[i-1].Is("ON") || i>2 && tokens[i-1].Text=="." && tokens[i-3].Is("ON")))return null;
            bool context = i > 0 && IsAny(tokens[i - 1], TableReferenceKeywords)
                || i > 2 && tokens[i - 1].Text == "." && IsAny(tokens[i - 3], TableReferenceKeywords)
                || ownTable && i > 0 && tokens[i - 1].Is("TABLE") || !stringToken && !alias && i + 1 < tokens.Count && tokens[i + 1].Text == ".";
            return context ? quotedName : null;
        });
    }
    private bool HasSchemaReader(DatabaseSchema schema)
    {
        for(var statement=_statementHead;statement is not null;statement=statement.Next)
            if(statement.ReadsSchema(schema))return true;
        return false;
    }
    private static string RewriteForeignKeyColumn(string sql, string parent, string oldName, string newName,bool quoted)
    {
        bool reference = false; string quotedName = SchemaNames.Quote(newName);
        return ReplaceTokens(sql, SqlParser.ParseForExecution(sql).Tokens, (tokens, i) =>
        {
            if (i > 0 && tokens[i - 1].Is("REFERENCES")) reference = SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[i].Text), parent);
            if (tokens[i].Text == ")") reference = false;
            return reference && tokens[i].Kind != SqlTokenKind.STRING && SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[i].Text), oldName) && i > 0 && !tokens[i - 1].Is("REFERENCES")
                ? !quoted && tokens[i].Text[0] is not ('\'' or '"' or '`' or '[')?newName:quotedName : null;
        });
    }
    private static string ReplaceTokens(string sql, IReadOnlyList<SqlToken> tokens, Func<IReadOnlyList<SqlToken>, int, string?> replace)
    {
        byte[]? utf8 = null; StringBuilder? result = null; int at = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            string? replacement = replace(tokens, i); if (replacement == null) continue;
            utf8 ??= SqlUtf8.GetBytes(sql); result ??= new StringBuilder(sql.Length);
            result.Append(SqlUtf8.GetString(utf8.AsSpan(at, tokens[i].Start - at))); result.Append(replacement); at = tokens[i].End;
        }
        if (result == null) return sql;
        result.Append(SqlUtf8.GetString(utf8.AsSpan(at))); return result.ToString();
    }
    private static string InsertTableColumn(string sql, string definition, bool tableConstraint = false)
    {
        IReadOnlyList<SqlToken> tokens = SqlTokenizer.TokenizeSource(sql); int depth = 0; bool itemStart = false;
        foreach (SqlToken token in tokens)
        {
            if (!tableConstraint && itemStart && IsAny(token, TableConstraintKeywords))
                return ReplaceSqlRange(sql, token.Start, token.Start, definition + ", ");
            itemStart = false;
            if (token.Text == "(") { depth++; if (depth == 1) itemStart = true; }
            if (depth == 1 && token.Text == ",") itemStart = true;
            if (token.Text == ")" && --depth == 0) return ReplaceSqlRange(sql, token.Start, token.Start, ", " + definition);
        }
        throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
    }

    private static List<(int Start, int End)> TableItems(IReadOnlyList<SqlToken> tokens)
    {
        var result = new List<(int, int)>(); int depth = 0, start = -1;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Text == "(") { depth++; if (depth == 1) start = i + 1; }
            else if (tokens[i].Text == ")") depth--;
            if (start >= 0 && (depth == 1 && tokens[i].Text == "," || depth == 0 && tokens[i].Text == ")")) { result.Add((start, i)); start = i + 1; }
        }
        return result;
    }
    private static string AppendColumnConstraint(string sql, string name, string constraint)
    {
        IReadOnlyList<SqlToken> tokens = SqlTokenizer.TokenizeSource(sql);
        foreach ((int start, int end) in TableItems(tokens))
            if (SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[start].Text), name)) return ReplaceSqlRange(sql, tokens[end].Start, tokens[end].Start, " " + constraint);
        throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
    }
    private static string ConstraintSql(string sql, IReadOnlyList<SqlToken> tokens, int start)
    {
        int end = tokens.Count;
        while (end > start && tokens[end - 1].Text == ";") end--;
        return SliceSql(sql, tokens, start, end);
    }
    private static string RemoveConstraint(string sql, string? constraintName, string? columnName)
    {
        // alter.c/dropConstraintFunc scans tokens, not a parsed CREATE tree:
        // writable_schema permits a deliberately incomplete persisted definition.
        var tokens = SqlTokenizer.TokenizeSource(sql);
        int position = 0;
        while (position < tokens.Count && tokens[position].Text != "(") position++;
        if (position == tokens.Count) throw new EngineException(ResultCode.Corrupt, "database disk image is malformed");
        int offset = tokens[position++].End;
        string? column = position < tokens.Count ? SqlText.UnquoteIdentifier(tokens[position].Text) : null;

        int ConsumeGroup(int at)
        {
            if (at >= tokens.Count) return at;
            if (tokens[at++].Text != "(") return at;
            int depth = 1;
            while (at < tokens.Count && depth != 0)
            {
                if (tokens[at].Text == "(") depth++;
                else if (tokens[at].Text == ")") depth--;
                at++;
            }
            return at;
        }
        bool Boundary(int at) => at == tokens.Count || tokens[at].Text is ")" or ","
            || IsAny(tokens[at], ColumnConstraintKeywords) && !tokens[at].Is("NULL") || tokens[at].Is("FOREIGN");
        int ConstraintEnd(int at, SqlToken first)
        {
            if (first.Is("FOREIGN"))
            {
                while (!Boundary(at)) at = ConsumeGroup(at);
                if (at < tokens.Count && tokens[at].Is("REFERENCES")) at++;
            }
            // A referenced table name is an identifier even if it spells a
            // fallback keyword such as GENERATED. Consume it before boundaries.
            if (first.Is("FOREIGN") || first.Is("REFERENCES")) at = ConsumeGroup(at);
            while (!Boundary(at)) at = ConsumeGroup(at);
            return at;
        }
        while (position < tokens.Count)
        {
            int from = offset;
            var token = tokens[position];
            position = ConsumeGroup(position);
            offset = tokens[position - 1].End;
            if (token.Text == ")") break;
            if (token.Text == ",")
            {
                column = position < tokens.Count ? SqlText.UnquoteIdentifier(tokens[position].Text) : null;
                continue;
            }
            bool matches = columnName != null && SchemaNames.Equal(column ?? "", columnName);
            int end;
            if (token.Is("CONSTRAINT") && position < tokens.Count)
            {
                string name = SqlText.UnquoteIdentifier(tokens[position++].Text);
                int kind = position;
                if (kind == tokens.Count || tokens[kind].Text is ")" or "," ||
                    tokens[kind].Is("CONSTRAINT") || tokens[kind].Is("DEFAULT") || tokens[kind].Is("COLLATE") ||
                    tokens[kind].Is("GENERATED") || tokens[kind].Is("AS"))
                {
                    end = kind;
                    matches = constraintName != null && SchemaNames.Equal(name, constraintName);
                }
                else
                {
                    end = ConstraintEnd(kind + 1, tokens[kind]);
                    matches = constraintName != null ? SchemaNames.Equal(name, constraintName) : matches && tokens[kind].Is("NOT");
                    if (matches && !IsAny(tokens[kind], DroppableConstraintKeywords))
                        throw new EngineException(ResultCode.Error, $"constraint may not be dropped: {constraintName}");
                }
            }
            else if (token.Is("NOT") && matches) end = ConstraintEnd(position, token);
            else continue;
            position = end;
            offset = end > 0 ? tokens[end - 1].End : offset;
            if (!matches) continue;
            int to = end < tokens.Count ? tokens[end].Start : SqlUtf8.GetByteCount(sql);
            string space = " ";
            if (end < tokens.Count && tokens[end].Text is ")" or ",")
            {
                space = "";
                byte[] bytes = SqlUtf8.GetBytes(sql);
                if (from > 0 && bytes[from - 1] == ',') from--;
            }
            return ReplaceSqlRange(sql, from, to, space);
        }
        if (columnName != null) return sql;
        throw new EngineException(ResultCode.Error, $"no such constraint: {constraintName}");
    }
    private static string ReplaceSqlRange(string sql, int start, int end, string replacement)
    {
        byte[] bytes = SqlUtf8.GetBytes(sql);
        return SqlUtf8.GetString(bytes.AsSpan(0, start)) + replacement + SqlUtf8.GetString(bytes.AsSpan(end));
    }
    private static string RemoveTableColumn(string sql, string name)
    {
        IReadOnlyList<SqlToken> tokens = SqlParser.ParseForExecution(sql).Tokens; int depth = 0, start = -1;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Text == "(") { if (depth++ == 0) start = i + 1; }
            else if (tokens[i].Text == ")") depth--;
            bool boundary = depth == 1 && tokens[i].Text == "," || depth == 0 && tokens[i].Text == ")";
            if (!boundary || start < 0) continue;
            if (SchemaNames.Equal(SqlText.UnquoteIdentifier(tokens[start].Text), name))
            {
                int begin = tokens[start].Start, end = tokens[i].Start;
                if (tokens[i].Text == ",") end = tokens[i+1].Start;
                else if (start > 0 && tokens[start - 1].Text == ",") begin = tokens[start - 1].Start;
                byte[] utf8 = SqlUtf8.GetBytes(sql); return SqlUtf8.GetString(utf8.AsSpan(0, begin)) + SqlUtf8.GetString(utf8.AsSpan(end));
            }
            start = i + 1;
        }
        throw new EngineException(ResultCode.Error, $"no such column: {name}");
    }
}
