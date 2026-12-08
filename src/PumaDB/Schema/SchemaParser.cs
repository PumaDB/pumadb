using PumaDB.Core;
using PumaDB.Sql;
using System.Text;

namespace PumaDB.Schema;

/// <summary>Schema semantic actions for the validated pinned CREATE grammar (build.c, fkey.c, trigger.c).</summary>
internal static class SchemaParser
{
    private static readonly string[] ColumnConstraints = ["CONSTRAINT", "PRIMARY", "NOT", "NULL", "UNIQUE", "CHECK", "DEFAULT", "COLLATE", "REFERENCES", "DEFERRABLE", "GENERATED", "AS"];
    private static readonly string[] StandardTypes = ["ANY", "BLOB", "INT", "INTEGER", "REAL", "TEXT"];

    private static string NormalizeDefaultBooleans(string sql)
    {
        if (!sql.Contains("true", StringComparison.OrdinalIgnoreCase) &&
            !sql.Contains("false", StringComparison.OrdinalIgnoreCase)) return sql;

        // expr.c's constant-default walker converts TRUE/FALSE to integer
        // values without resolve.c's IS TRUE/FALSE truth-test rewrite. Keep
        // the original schema text, but give every default execution path the
        // same numeric operands. Observe parsed names so function, collation,
        // CAST type names and quoted text retain their original spelling.
        List<SqlToken>? replacements = null;
        var previous = ExpressionParser.NameObserver;
        ExpressionParser.NameObserver = (name, token) =>
        {
            if (!name.IsQuoted && name.Parts.Count == 1 &&
                (token.Is("TRUE") || token.Is("FALSE"))) (replacements ??= []).Add(token);
        };
        try
        {
            var parsed = SqlParser.ParseForExecution("SELECT " + sql);
            int index = 1;
            _ = ExpressionParser.Parse(parsed.Tokens, ref index);
        }
        finally { ExpressionParser.NameObserver = previous; }
        if (replacements is null) return sql;

        byte[] utf8 = SqlUtf8.GetBytes(sql);
        var result = new StringBuilder(sql.Length);
        int start = 0;
        foreach (var token in replacements)
        {
            int offset = token.Start - 7; // The synthetic SELECT prefix.
            result.Append(SqlUtf8.GetString(utf8.AsSpan(start, offset - start)));
            result.Append(token.Is("TRUE") ? '1' : '0');
            start = offset + token.Length;
        }
        result.Append(SqlUtf8.GetString(utf8.AsSpan(start)));
        return result.ToString();
    }

    public static TableDefinition ParseTable(string sql, string? schemaObject = null, int columnLimit = int.MaxValue)
    {
        var p = new Tokens(sql); p.Expect("CREATE"); p.Take("TEMP"); p.Take("TEMPORARY"); p.ExpectObjectType("TABLE", schemaObject); p.IfNotExists();
        (string? schema, string name) = p.QualifiedName(); p.Expect("(");
        var columns = new List<ColumnDefinition>(); var uniques = new List<UniqueConstraint>(); var orderedKeys = new List<UniqueConstraint>();
        var checks = new List<CheckConstraint>(); var foreignKeys = new List<ForeignKeyDefinition>();
        UniqueConstraint? primary = null; bool auto = false, descendingColumnPrimary = false;
        while (!p.Is(")"))
        {
            Tokens item = p.CommaItem(); string? constraintName = null;
            bool tableConstraint=item.Is("CONSTRAINT") || item.Is("PRIMARY") || item.Is("UNIQUE") || item.Is("CHECK") || item.Is("FOREIGN");
            if(tableConstraint)
            {
                // parse.y permits adjacent table constraints without commas,
                // including repeated and trailing CONSTRAINT names.
                while(!item.End)
                {
                    constraintName=null;
                    while(item.Take("CONSTRAINT"))constraintName=item.Identifier();
                    if(item.End)break;
                    if(item.Is("PRIMARY") || item.Is("UNIQUE"))
                    {
                        bool pk=item.Take("PRIMARY");if(pk)item.Expect("KEY");else item.Expect("UNIQUE");
                        var terms=ParseTerms(item,pk,out bool increment);
                        if(terms.Count>columnLimit)throw Error("too many columns in index");
                        bool explicitConflict=item.Is("ON");
                        var key=new UniqueConstraint(terms,item.Conflict(),constraintName) {ExplicitConflict=explicitConflict};orderedKeys.Add(key);
                        if(pk)auto=increment;
                        if(pk){if(primary!=null)throw Error($"table \"{name}\" has more than one primary key");primary=key;}else uniques.Add(key);
                    }
                    else if(item.Take("CHECK"))
                    {
                        checks.Add(new(item.Parenthesized(),constraintName));
                        // parse.y accepts onconf on a table CHECK but does
                        // not attach that action to the check constraint.
                        // Column CHECK syntax deliberately has no such clause.
                        _=item.Conflict();
                    }
                    else if(item.Take("FOREIGN")){item.Expect("KEY");var names=item.IdentifierList();item.Expect("REFERENCES");foreignKeys.Add(ParseForeignKey(item,names,constraintName));}
                    else throw Error("near CONSTRAINT: syntax error");
                }
            }
            else
            {
                if (constraintName != null) throw Error("near CONSTRAINT: syntax error");
                string columnName = item.Identifier();
                if (columns.Any(c => SchemaNames.Equal(c.Name, columnName))) throw Error($"duplicate column name: {columnName}");
                int typeStart = item.Position, depth = 0;
                while (!item.End)
                {
                    if (depth == 0 && ColumnConstraints.Any(item.Is)) break;
                    if (item.Is("(")) depth++; if (item.Is(")")) depth--;
                    item.Position++;
                }
                string type = item.Slice(typeStart, item.Position).Trim();
                // sqlite3AddColumn trims the parser's trailing ALWAYS token
                // for long type spans, then interns the six standard names.
                if(type.Length>=16 && type.EndsWith("always",StringComparison.OrdinalIgnoreCase))
                {
                    type=type[..^6].TrimEnd();
                    if(type.EndsWith("generated",StringComparison.OrdinalIgnoreCase))type=type[..^9].TrimEnd();
                }
                if (type.StartsWith('"') || type.StartsWith('\'') || type.StartsWith('`') || type.StartsWith('[')) type = SqlText.UnquoteIdentifier(type);
                foreach(string standard in StandardTypes)if(SchemaNames.Equal(type,standard)){type=standard;break;}
                var column = new ColumnDefinition { Name = columnName, DeclaredType = type };
                columns.Add(column); string? columnConstraintName = null;
                if(columns.Count>columnLimit)throw Error("too many columns on "+name);
                while (!item.End)
                {
                    if (item.Take("CONSTRAINT")) { columnConstraintName = item.Identifier(); continue; }
                    if (item.Take("PRIMARY"))
                    {
                        item.Expect("KEY"); bool desc = item.Take("DESC"); if (!desc) item.Take("ASC");
                        bool explicitConflict=item.Is("ON");
                        ConflictAction conflict = item.Conflict(); bool increment = item.Take("AUTOINCREMENT");
                        if (primary != null) throw Error($"table \"{name}\" has more than one primary key");
                        primary = new([new(SchemaNames.Quote(columnName), columnName, desc, column.Collation)], conflict, columnConstraintName) {ExplicitConflict=explicitConflict};
                        orderedKeys.Add(primary);
                        descendingColumnPrimary = desc; auto = increment;
                    }
                    else if (TakeDeferral(item, out bool deferred))
                    {
                        // parse.y treats deferral as a separate column constraint;
                        // build.c applies it to the table's most recent FK.
                        if (foreignKeys.Count != 0) foreignKeys[^1] = foreignKeys[^1] with { Deferred = deferred };
                    }
                    else if (item.Take("NOT")) { item.Expect("NULL"); column.NotNull = true; column.NotNullConflict = item.Conflict(); }
                    else if (item.Take("NULL")) item.Conflict();
                    else if (item.Take("UNIQUE"))
                    {
                        bool explicitConflict=item.Is("ON");
                        var unique = new UniqueConstraint([new(SchemaNames.Quote(columnName), columnName, false, column.Collation)], item.Conflict(), columnConstraintName) {ExplicitConflict=explicitConflict};
                        uniques.Add(unique); orderedKeys.Add(unique);
                    }
                    else if (item.Take("CHECK")) checks.Add(new(item.Parenthesized(), columnConstraintName));
                    else if (item.Take("DEFAULT"))
                    {
                        if (item.Is("(")) { column.DefaultSql = item.Parenthesized(); column.DefaultIsParenthesized = true; column.DefaultExpressionSql = "(" + column.DefaultSql + ")"; }
                        else
                        {
                            int start = item.Position; if (item.Is("+") || item.Is("-")) item.Position++; item.Require(); item.Position++;
                            column.DefaultSql = item.Slice(start, item.Position); column.DefaultExpressionSql = column.DefaultSql;
                            if (item.Position == start + 1 && item.KindAt(start) == SqlTokenKind.ID && !SchemaNames.Equal(column.DefaultSql, "TRUE") && !SchemaNames.Equal(column.DefaultSql, "FALSE"))
                                column.DefaultExpressionSql = "'" + SqlText.UnquoteIdentifier(column.DefaultSql).Replace("'", "''", StringComparison.Ordinal) + "'";
                        }
                        column.DefaultExpressionSql = NormalizeDefaultBooleans(column.DefaultExpressionSql);
                    }
                    else if (item.Take("COLLATE")) column.Collation = item.Identifier();
                    else if (item.Take("REFERENCES")) foreignKeys.Add(ParseForeignKey(item, [columnName], columnConstraintName, columnReference: true));
                    else if (item.Is("GENERATED") || item.Is("AS"))
                    {
                        if (item.Take("GENERATED")) item.Take("ALWAYS"); item.Expect("AS");
                        column.GeneratedSql = item.Parenthesized(); column.Stored = item.Take("STORED"); if (!column.Stored) item.Take("VIRTUAL");
                    }
                    else throw Error($"near \"{item.Current}\": syntax error");
                    columnConstraintName = null;
                }
            }
            if (!p.Take(",")) break;
        }
        p.Expect(")"); bool strict = false, without = false;
        while (!p.End && !p.Is(";"))
        {
            if (p.Take("STRICT")) strict = true;
            else if (p.Take("WITHOUT"))
            {
                string option = p.Identifier();
                if (!SchemaNames.Equal(option, "ROWID")) throw Error($"unknown table option: {option}");
                without = true;
            }
            else if (!p.Take(",")) throw Error($"unknown table option: {p.Current}");
        }
        foreach(var key in foreignKeys)foreach(var column in key.Columns)if(!columns.Any(c=>SchemaNames.Equal(c.Name,column)))throw Error("unknown column \""+column+"\" in foreign key definition");
        if (columns.Count == 0) throw Error("table must have at least one column");
        if (without && primary == null) throw Error($"PRIMARY KEY missing on table {name}");
        if (columns.All(c => c.GeneratedSql != null)) throw Error("must have at least one non-generated column");
        int alias = -1;
        if (primary != null)
        {
            if(primary.Columns.Any(term=>term.ColumnName is null))
                throw Error("expressions prohibited in PRIMARY KEY and UNIQUE constraints");
            if(without)
            {
                // build.c/convertToWithoutRowid removes repeated primary-key
                // columns before assigning record offsets and statistics keys.
                foreach(var term in primary.Columns)
                    if(term.ColumnName is null || !columns.Any(c=>SchemaNames.Equal(c.Name,term.ColumnName)))throw Error("no such column: "+term.ExpressionSql);
                var old=primary;var uniqueTerms=new List<IndexTerm>();
                foreach(var term in ResolveCollations(primary,columns).Columns)
                    if(!uniqueTerms.Any(t=>SchemaNames.Equal(t.ColumnName!,term.ColumnName!) && SchemaNames.Equal(t.Collation,term.Collation)))uniqueTerms.Add(term);
                primary=primary with {Columns=uniqueTerms};
                orderedKeys[orderedKeys.IndexOf(old)]=primary;
            }
            for (int i = 0; i < primary.Columns.Count; i++)
            {
                string? keyName = primary.Columns[i].ColumnName;
                ColumnDefinition? column = columns.FirstOrDefault(c => keyName != null && SchemaNames.Equal(c.Name, keyName));
                if (column == null) throw Error($"no such column: {keyName ?? primary.Columns[i].ExpressionSql}");
                if (column.GeneratedSql != null) throw Error("generated columns cannot be part of the PRIMARY KEY");
                if(column.PrimaryKeyPosition==0)column.PrimaryKeyPosition = i + 1;
                if (without || strict && !(primary.Columns.Count == 1 && !descendingColumnPrimary && SchemaNames.Equal(column.DeclaredType,"INTEGER"))) column.NotNull = true;
            }
            if (!without && primary.Columns.Count == 1 && !descendingColumnPrimary)
            {
                int i = columns.FindIndex(c => c.PrimaryKeyPosition == 1);
                if (SchemaNames.Equal(columns[i].DeclaredType, "INTEGER")) alias = i;
            }
            var originalPrimary=primary;
            primary = ResolveCollations(primary, columns);
            orderedKeys[orderedKeys.IndexOf(originalPrimary)]=primary;
        }
        for (int i = 0; i < uniques.Count; i++)
        {
            if(uniques[i].Columns.Any(term=>term.ColumnName is null))
                throw Error("expressions prohibited in PRIMARY KEY and UNIQUE constraints");
            foreach (IndexTerm term in uniques[i].Columns)
                if (term.ColumnName == null || !columns.Any(c => SchemaNames.Equal(c.Name, term.ColumnName))) throw Error($"no such column: {term.ExpressionSql}");
            var original=uniques[i];
            uniques[i] = ResolveCollations(original, columns);
            orderedKeys[orderedKeys.IndexOf(original)]=uniques[i];
        }
        if(orderedKeys.Count>1)MergeEquivalentConflictPolicies(orderedKeys,uniques,ref primary,alias,without);
        if (auto && without) throw Error("AUTOINCREMENT not allowed on WITHOUT ROWID tables");
        if (auto && alias < 0) throw Error("AUTOINCREMENT is only allowed on an INTEGER PRIMARY KEY");
        if (strict) foreach (ColumnDefinition column in columns)
            if (!new[] { "INT", "INTEGER", "REAL", "TEXT", "BLOB", "ANY" }.Any(t => SchemaNames.Equal(column.DeclaredType, t)))
                throw Error(column.DeclaredType.Length==0?$"missing datatype for {name}.{column.Name}":$"unknown datatype for {name}.{column.Name}: \"{column.DeclaredType}\"");
        foreach (ColumnDefinition column in columns)
            if (column.GeneratedSql != null && column.DefaultSql != null) throw Error("cannot use DEFAULT on a generated column");
        p.ValidateSchemaTail(schemaObject);
        return new() { Name = name, SchemaName = schema, Sql = sql, Columns = columns, PrimaryKey = primary, UniqueConstraints = uniques, IndexConstraints = orderedKeys.ToArray(),
            Checks = checks, ForeignKeys = foreignKeys, Strict = strict, WithoutRowid = without, RowidAlias = alias, AutoIncrement = auto };
    }

    private static void MergeEquivalentConflictPolicies(List<UniqueConstraint> keys,List<UniqueConstraint> uniques,
        ref UniqueConstraint? primary,int rowidAlias,bool withoutRowid)
    {
        // build.c/sqlite3CreateIndex merges equal automatic keys even when
        // their directions differ. A declared policy overrides the default;
        // two different explicit policies are an error. INTEGER PRIMARY KEY
        // does not create an index and does not participate in this merge.
        for(int i=1;i<keys.Count;i++)
        {
            var key=keys[i];
            if(rowidAlias>=0 && ReferenceEquals(key,primary))continue;
            for(int j=0;j<i;j++)
            {
                var prior=keys[j];
                if(rowidAlias>=0 && ReferenceEquals(prior,primary) || !SchemaCatalog.SameTerms(prior.Columns,key.Columns))continue;
                if(prior.ExplicitConflict && key.ExplicitConflict && prior.Conflict!=key.Conflict)
                    throw Error("conflicting ON CONFLICT clauses specified");
                var conflict=prior.ExplicitConflict?prior.Conflict:key.Conflict;
                bool declared=prior.ExplicitConflict || key.ExplicitConflict;
                var first=prior with {Conflict=conflict,ExplicitConflict=declared};
                var next=key with {Conflict=conflict,ExplicitConflict=declared,
                    Columns=withoutRowid && ReferenceEquals(key,primary)?prior.Columns:key.Columns};
                keys[j]=first;keys[i]=next;
                if(ReferenceEquals(primary,prior))primary=first;
                else if(ReferenceEquals(primary,key))primary=next;
                for(int k=0;k<uniques.Count;k++)
                    if(ReferenceEquals(uniques[k],prior))uniques[k]=first;
                    else if(ReferenceEquals(uniques[k],key))uniques[k]=next;
                break;
            }
        }
    }

    private static UniqueConstraint ResolveCollations(UniqueConstraint key, List<ColumnDefinition> columns) => key with
    {
        Columns = key.Columns.Select(t => !t.ExplicitCollation && t.ColumnName != null
            ? t with { Collation = columns.First(c => SchemaNames.Equal(c.Name, t.ColumnName)).Collation } : t).ToArray()
    };

    public static IndexDefinition ParseIndex(string sql, string? schemaObject = null)
    {
        var p = new Tokens(sql); p.Expect("CREATE"); bool unique = p.Take("UNIQUE"); p.ExpectObjectType("INDEX", schemaObject); p.IfNotExists();
        (string? schema, string name) = p.QualifiedName(); p.Expect("ON"); string table = p.Identifier();
        IReadOnlyList<IndexTerm> terms = ParseTerms(p); string? where = p.Take("WHERE") ? p.RemainingSql() : null;
        p.ValidateSchemaTail(schemaObject);
        return new() { Name = name, SchemaName = schema, TableName = table, Sql = sql, Unique = unique, Terms = terms, WhereSql = where };
    }

    public static ViewDefinition ParseView(string sql, string? schemaObject = null)
    {
        var p = new Tokens(sql); p.Expect("CREATE"); p.Take("TEMP"); p.Take("TEMPORARY"); p.ExpectObjectType("VIEW", schemaObject); p.IfNotExists();
        (_, string name) = p.QualifiedName(); var columns = new List<string>();
        if(p.Take("("))
        {
            do
            {
                string column=p.Identifier();
                if(!p.Is(",") && !p.Is(")"))throw Error("syntax error after column name \""+column+"\"");
                columns.Add(column);
            }while(p.Take(","));
            p.Expect(")");
        }
        p.Expect("AS"); string query = p.RemainingSql(); p.ValidateSchemaTail(schemaObject);
        return new(name, sql, query, columns);
    }

    public static TriggerDefinition ParseTrigger(string sql, string? schemaObject = null)
    {
        var p = new Tokens(sql); p.Expect("CREATE"); bool temporary=p.Take("TEMP") || p.Take("TEMPORARY"); p.ExpectObjectType("TRIGGER", schemaObject); p.IfNotExists();
        (string? schema, string name) = p.QualifiedName();
        if(temporary && schema is not null)throw Error("temporary trigger may not have qualified name");
        TriggerTiming timing = TriggerTiming.Before;
        if (p.Take("BEFORE")) timing = TriggerTiming.Before; else if (p.Take("AFTER")) timing = TriggerTiming.After;
        else if (p.Take("INSTEAD")) { p.Expect("OF"); timing = TriggerTiming.InsteadOf; }
        TriggerEvent ev; var update = new List<string>();
        if (p.Take("INSERT")) ev = TriggerEvent.Insert;
        else if (p.Take("DELETE")) ev = TriggerEvent.Delete;
        else { p.Expect("UPDATE"); ev = TriggerEvent.Update; if (p.Take("OF")) { do { update.Add(p.Identifier()); } while (p.Take(",")); } }
        p.Expect("ON"); (string? tableSchema, string table) = p.QualifiedName();
        if (p.Take("FOR")) { p.Expect("EACH"); p.Expect("ROW"); }
        string? when = null;
        if (p.Take("WHEN")) { int start = p.Position; while (!p.End && !p.Is("BEGIN")) p.Position++; when = p.Slice(start, p.Position); }
        p.Expect("BEGIN"); var statements = new List<string>();
        while (!p.Is("END"))
        {
            int start = p.Position;
            while (!p.End && !p.Is(";")) p.Position++;
            if (start == p.Position || p.End) throw Error("incomplete trigger definition");
            string statement=p.Slice(start,p.Position);
            ValidateTriggerTarget(statement,allowQualified:true);
            statements.Add(statement); p.Expect(";");
        }
        p.Expect("END"); p.ValidateSchemaTail(schemaObject);
        return new(name, table, sql, timing, ev, update, when, statements) { TableSchema = tableSchema };
    }

    internal static void ValidateTriggerTarget(string sql,bool allowQualified)
    {
        // parse.y tridxby rejects index hints. trigger.c permits qualified
        // mutation targets in TEMP triggers, whose schema is resolved by the DB.
        var p=new Tokens(sql);
        if(p.Take("INSERT") || p.Take("REPLACE"))
        {if(p.Take("OR"))p.Identifier();p.Take("INTO");}
        else if(p.Take("UPDATE")){if(p.Take("OR"))p.Identifier();}
        else if(p.Take("DELETE"))p.Expect("FROM");
        else return;
        if(p.QualifiedName().Schema is not null && !allowQualified)
            throw Error("qualified table names are not allowed on INSERT, UPDATE, and DELETE statements within triggers");
        if(p.Take("AS"))p.Identifier();
        if(p.Is("INDEXED") || p.Is("NOT"))
            throw Error("the "+(p.Is("NOT")?"NOT INDEXED":"INDEXED BY")+" clause is not allowed on UPDATE or DELETE statements within triggers");
    }

    private static IReadOnlyList<IndexTerm> ParseTerms(Tokens p)=>ParseTerms(p,false,out _);
    private static IReadOnlyList<IndexTerm> ParseTerms(Tokens p,bool primary,out bool autoIncrement)
    {
        autoIncrement=false;
        p.Expect("("); var terms = new List<IndexTerm>();
        while (!p.Is(")"))
        {
            Tokens term = p.CommaItem(); int end = term.Count;
            // parse.y places the table PRIMARY KEY's optional AUTOINCREMENT
            // after its final sort term, inside the closing parenthesis.
            if(primary && end>0 && term.IsAt(end-1,"AUTOINCREMENT")){autoIncrement=true;end--;}
            // build.c/sqlite3HasExplicitNulls rejects explicit NULL placement
            // on index/UNIQUE/PRIMARY KEY terms, even for a rowid alias.
            if(end>=3 && term.KindAt(end-2)==SqlTokenKind.NULLS &&
                (term.IsAt(end-1,"FIRST") || term.IsAt(end-1,"LAST")))
                throw Error("unsupported use of NULLS "+(term.IsAt(end-1,"FIRST")?"FIRST":"LAST"));
            bool desc = end > 0 && term.IsAt(end - 1, "DESC");
            if (end > 0 && (desc || term.IsAt(end - 1, "ASC"))) end--;
            string collation = "BINARY"; bool explicitCollation = false;
            if (end >= 2 && term.IsAt(end - 2, "COLLATE")) { collation = term.IdentifierAt(end - 1); end -= 2; explicitCollation = true; }
            string expression = term.Slice(0, end);
            // build.c resolves identifiers as columns; numeric/NULL/blob
            // literals remain expressions even when they contain one token.
            string? column = end == 1 && term.KindAt(0) is not
                (SqlTokenKind.INTEGER or SqlTokenKind.FLOAT or SqlTokenKind.NULL or SqlTokenKind.BLOB)
                ? term.IdentifierAt(0) : null;
            terms.Add(new(expression, column, desc, collation, explicitCollation));
            if (!p.Take(",")) break;
        }
        p.Expect(")"); return terms;
    }

    private static ForeignKeyDefinition ParseForeignKey(Tokens p, IReadOnlyList<string> columns, string? name, bool columnReference = false)
    {
        string parent = p.Identifier(); IReadOnlyList<string> parentColumns = p.Is("(") ? p.IdentifierList() : [];
        if (parentColumns.Count != 0 && parentColumns.Count != columns.Count)
            throw Error(columnReference ? $"foreign key on {columns[0]} should reference only one column of table {parent}" :
                "number of columns in foreign key does not match the number of columns in the referenced table");
        ForeignKeyAction delete = ForeignKeyAction.NoAction, update = ForeignKeyAction.NoAction; bool deferred = false;
        while (!p.End)
        {
            if (p.Take("ON"))
            {
                bool deleting = p.Take("DELETE"); if (!deleting) p.Expect("UPDATE");
                ForeignKeyAction action;
                if (p.Take("CASCADE")) action = ForeignKeyAction.Cascade;
                else if (p.Take("RESTRICT")) action = ForeignKeyAction.Restrict;
                else if (p.Take("SET")) { action = p.Take("NULL") ? ForeignKeyAction.SetNull : ForeignKeyAction.SetDefault; if (action == ForeignKeyAction.SetDefault) p.Expect("DEFAULT"); }
                else { p.Expect("NO"); p.Expect("ACTION"); action = ForeignKeyAction.NoAction; }
                if (deleting) delete = action; else update = action;
            }
            else if (p.Take("MATCH")) p.Identifier();
            else if (TakeDeferral(p, out bool nextDeferred)) deferred = nextDeferred;
            else break;
        }
        return new(columns, parent, parentColumns, delete, update, deferred, name);
    }

    private static bool TakeDeferral(Tokens p, out bool deferred)
    {
        deferred = false;
        bool prohibited = p.Is("NOT") && p.IsAt(p.Position + 1, "DEFERRABLE");
        if (prohibited) p.Position += 2;
        else if (!p.Take("DEFERRABLE")) return false;
        if (p.Take("INITIALLY"))
        {
            bool initiallyDeferred = p.Take("DEFERRED");
            if (!initiallyDeferred) p.Expect("IMMEDIATE");
            deferred = initiallyDeferred && !prohibited;
        }
        return true;
    }

    private static EngineException Error(string message) => new(ResultCode.Error, message);

    private sealed class Tokens
    {
        private readonly byte[] sqlUtf8;
        private readonly IReadOnlyList<SqlToken> tokens;
        private readonly int first;
        private readonly int tail;
        public int Position { get; set; }
        public int Count { get; }
        public bool End => Position >= Count;
        public string Current => End ? "end of input" : tokens[first + Position].Text;
        public Tokens(string sql)
        {
            var parsed = SqlParser.ParseForExecution(sql);
            tokens = parsed.Tokens; tail = parsed.TailOffset; Count = tokens.Count;
            sqlUtf8 = SqlUtf8.GetBytes(sql);
        }
        private Tokens(Tokens source, int start, int count)
        { sqlUtf8 = source.sqlUtf8; tokens = source.tokens; tail = source.tail; first = source.first + start; Count = count; }
        public void ValidateSchemaTail(string? name)
        {
            // prepare.c sqlite3InitCallback checks zEnd[0], including spaces
            // after a final semicolon. Public first-statement parsing keeps
            // its ordinary tail contract; only persisted schema calls this.
            if (name is not null && tail < sqlUtf8.Length && sqlUtf8[tail] != 0)
                throw new EngineException(ResultCode.Corrupt, "malformed database schema (" + name + ")");
        }
        public bool Is(string text) => IsAt(Position, text);
        public bool IsAt(int i, string text) => i >= 0 && i < Count && SchemaNames.Equal(tokens[first + i].Text, text);
        public bool Take(string text) { if (!Is(text)) return false; Position++; return true; }
        public void Require() { if (End) throw Error("incomplete input"); }
        public void Expect(string text) { if (!Take(text)) throw Error($"near \"{Current}\": expected {text}"); }
        public void ExpectObjectType(string type, string? schemaObject)
        {
            if (Take(type)) return;
            if (schemaObject is not null)
            {
                int at = Position;
                while (IsAt(at, "UNIQUE") || IsAt(at, "VIRTUAL") || IsAt(at, "TEMP") || IsAt(at, "TEMPORARY")) at++;
                if (IsAt(at, "TABLE") || IsAt(at, "INDEX") || IsAt(at, "VIEW") || IsAt(at, "TRIGGER"))
                    throw new EngineException(ResultCode.Corrupt, "malformed database schema (" + schemaObject + ")");
            }
            Expect(type);
        }
        public string Identifier() { Require(); return IdentifierAt(Position++); }
        public string IdentifierAt(int index) => SqlText.UnquoteIdentifier(tokens[first + index].Text);
        public SqlTokenKind KindAt(int index) => tokens[first + index].Kind;
        public (string? Schema, string Name) QualifiedName() { string first = Identifier(); return Take(".") ? (first, Identifier()) : (null, first); }
        public void IfNotExists() { if (Take("IF")) { Expect("NOT"); Expect("EXISTS"); } }
        public string Slice(int start, int end)
        {
            if (start == end) return "";
            int at = tokens[first + start].Start;
            return SqlUtf8.GetString(sqlUtf8.AsSpan(at, tokens[first + end - 1].End - at));
        }
        public string RemainingSql()
        {
            int end = Count; while (end > Position && IsAt(end - 1, ";")) end--;
            string result = Slice(Position, end); Position = end; return result;
        }
        public Tokens CommaItem()
        {
            int start = Position, depth = 0;
            while (!End)
            {
                if (depth == 0 && (Is(",") || Is(")"))) break;
                if (Is("(")) depth++; if (Is(")")) depth--; Position++;
            }
            if (start == Position) throw Error("empty schema definition");
            return new(this, start, Position - start);
        }
        public string Parenthesized()
        {
            Expect("("); int start = Position, depth = 1;
            while (!End)
            {
                if (Is("(")) depth++;
                if (Is(")") && --depth == 0) { string value = Slice(start, Position); Position++; return value; }
                Position++;
            }
            throw Error("incomplete parenthesized expression");
        }
        public IReadOnlyList<string> IdentifierList()
        {
            Expect("("); var names = new List<string>();
            do
            {
                string name = Identifier();
                if (!Is(",") && !Is(")")) throw Error("syntax error after column name \"" + name + "\"");
                names.Add(name);
            } while (Take(","));
            Expect(")"); return names;
        }
        public ConflictAction Conflict()
        {
            if (!Take("ON")) return ConflictAction.Abort;
            Expect("CONFLICT"); string action = Identifier();
            return Enum.TryParse(action, true, out ConflictAction result) ? result : throw Error("invalid ON CONFLICT action");
        }
    }
}
