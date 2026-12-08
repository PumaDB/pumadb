using PumaDB.Configuration;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal List<SqlValue[]> ExecutePragma(PragmaCommand pragma, SqlValue[] bindings)
    {
        DatabaseSchema schema = SchemaNames.Equal(pragma.Name.Schema??"main","temp")?SchemaForCreate("temp",true,pragma:true):Schema(pragma.Name.Schema ?? "main"); string name = pragma.Name.Name.ToLowerInvariant();
        SqlValue value = pragma.Value is NameExpression identifier ? SqlValue.FromText(identifier.Parts[^1]) : pragma.Value is null ? SqlValue.Null : ExpressionRuntime.Evaluate(this, pragma.Value, null, bindings);
        bool hasValue = pragma.Value is not null;
        bool boolean = value.Type == StorageClass.Text ? value.GetText().ToLowerInvariant() is "on" or "yes" or "true" or "1" : value.ToInteger() != 0;
        List<SqlValue[]> result;
        switch (name)
        {
            case "automatic_index": if(hasValue) { _automaticIndexes=boolean; SchemaVersion++; } result=hasValue?[]:[[SqlValue.FromInteger(_automaticIndexes?1:0)]];break;
            case "analysis_limit": if(hasValue && value.ToInteger()>=0) _analysisLimit=(int)(value.ToInteger()&0x7fffffff); result=[[SqlValue.FromInteger(_analysisLimit)]];break;
            case "optimize": result=pragma.Name.Schema is not null?Optimize(schema,value,hasValue):Schemas.Values.Where(s=>s.Name!="temp").SelectMany(s=>Optimize(s,value,hasValue)).ToList();break;
            case "threads": if(hasValue) Limits.Set(LimitCategory.WorkerThreads,(int)value.ToInteger());result=[[SqlValue.FromInteger(Limits[LimitCategory.WorkerThreads])]];break;
            case "journal_mode":
                if (hasValue && !SchemaNames.Equal(value.GetText(), "wal")) throw new EngineException(ResultCode.Error, "Persistent storage supports WAL journal mode only.");
                result = [[SqlValue.FromText("wal")]]; break;
            case "synchronous":
                if (hasValue)
                {
                    if (!AutoCommit) throw new EngineException(ResultCode.Error, "Safety level may not be changed inside a transaction");
                    string mode = value.GetText().ToLowerInvariant();
                    // pragma.c:getSafetyLevel retains the boolean spellings of
                    // NORMAL. They select the same supported durability policy.
                    Durability durability = mode is "1" or "normal" or "on" or "yes" or "true" ? Durability.Normal : mode is "2" or "full" ? Durability.Full : throw new EngineException(ResultCode.Error, "Supported synchronous modes are NORMAL and FULL.");
                    schema.Pager.ConfigureDurability(durability);
                }
                result = hasValue?[]:[[SqlValue.FromInteger((int)schema.Pager.Durability)]]; break;
            case "foreign_keys": if (hasValue && AutoCommit) {ForeignKeys = boolean;SchemaVersion++;} result = hasValue ? [] : [[SqlValue.FromInteger(ForeignKeys ? 1 : 0)]]; break;
            case "recursive_triggers": if (hasValue) {RecursiveTriggers = boolean;SchemaVersion++;} result = hasValue ? [] : [[SqlValue.FromInteger(RecursiveTriggers ? 1 : 0)]]; break;
            case "user_version": result = Header(6); break;
            case "application_id": result = Header(8); break;
            case "schema_version": result = hasValue && _defensive?[]:Header(1); break;
            case "default_cache_size":
                if(hasValue){int pages=(int)Math.Min(int.MaxValue,Math.Abs(value.ToInteger()==long.MinValue?long.MaxValue:value.ToInteger()));Mutate(()=>schema.Tree.SetMeta(3,(uint)pages));schema.CacheSize=pages;SetCacheSize(schema);result=[];}
                else{long pages=Math.Abs((long)unchecked((int)schema.Tree.GetMeta(3)));result=[[SqlValue.FromInteger(pages==0?-2000:pages)]];}break;
            case "encoding":
                if (hasValue && Schemas.Values.All(s => s.Catalog.Entries.Count == 0))
                {
                    TextEncoding encoding = value.GetText().ToLowerInvariant().Replace("-", "") switch
                    { "utf8" => TextEncoding.Utf8, "utf16" or "utf16le" => TextEncoding.Utf16LittleEndian, "utf16be" => TextEncoding.Utf16BigEndian, _ => throw new EngineException(ResultCode.Error, "unsupported encoding") };
                    // A no-op encoding request must not commit the eager empty
                    // header and fix its page size before the first real write.
                    if (schema.Tree.Encoding != encoding) Mutate(() => schema.Tree.Encoding = encoding);
                    schema.EncodingCache=encoding;
                }
                result = hasValue ? [] : [[SqlValue.FromText(schema.Tree.Encoding switch { TextEncoding.Utf16LittleEndian => "UTF-16le", TextEncoding.Utf16BigEndian => "UTF-16be", _ => "UTF-8" })]]; break;
            case "page_size":
                if(hasValue && DatabaseConstants.IsPageSize((int)value.ToInteger()))schema.RequestedPageSize=(int)value.ToInteger();
                if(hasValue && AutoCommit && !HasSchemaOwners(schema) && schema.Catalog.Entries.Count==0 && DatabaseConstants.IsPageSize((int)value.ToInteger()))
                {schema.Pager.ConfigureEmptyPageSize((int)value.ToInteger());SetCacheSize(schema);schema.Invalidate();SchemaVersion++;}
                result = hasValue ? [] : [[SqlValue.FromInteger(schema.Pager.PageSize)]]; break;
            case "page_count": result = [[SqlValue.FromInteger(schema.Pager.PageCount)]]; break;
            case "freelist_count": result = [[SqlValue.FromInteger(schema.Tree.FreePageCount)]]; break;
            case "auto_vacuum":
                if (hasValue)
                {
                    int mode = value.Type == StorageClass.Text ? value.GetText().ToLowerInvariant() switch { "full" => 1, "incremental" => 2, _ => (int)value.ToInteger() } : (int)value.ToInteger();
                    if ((uint)mode > 2) mode = 0;
                    // btreeSetAutoVacuum cannot remove an established pointer
                    // map format until VACUUM, even before the first table.
                    if ((mode != 0) != schema.Tree.AutoVacuum && (schema.Tree.AutoVacuum || schema.Catalog.Entries.Count != 0 || !schema.Pager.CanConfigureNewAutoVacuum))
                        schema.RequestedAutoVacuum = mode;
                    else
                    {
                        Mutate(() => schema.Tree.ConfigureAutoVacuum(mode != 0, mode == 2));
                        schema.RequestedAutoVacuum = null;
                    }
                }
                result = hasValue ? [] : [[SqlValue.FromInteger(schema.Tree.AutoVacuum ? schema.Tree.IncrementalVacuum ? 2 : 1 : 0)]]; break;
            case "incremental_vacuum":
            {
                // Unlike integrity_check, pragma.c parses the dequoted signed
                // argument. Out-of-range and nonpositive limits mean all pages.
                string argument = value.Type == StorageClass.Text ? value.GetText()
                    : (pragma.Value is UnaryExpression { Operator: "-" } ? "-" : "") + (pragma.ValueToken ?? value.GetText());
                int maximum = hasValue && TryPragmaInt32(argument, out int limit) && limit > 0 ? limit : int.MaxValue;
                Mutate(() => schema.Tree.Vacuum(true, maximum)); result = []; break;
            }
            case "table_info": case "table_xinfo":
            {
                var resolved=PragmaTable(pragma.Name.Schema,value.GetText());if(resolved is null){result=[];break;}var table=resolved.Table;
                result = []; int ordinal = 0;
                for (int i = 0; i < table.Columns.Count; i++)
                {
                    ColumnDefinition column = table.Columns[i]; if (name == "table_info" && column.Hidden) continue;
                    var row = new SqlValue[name == "table_xinfo" ? 7 : 6];
                    row[0] = SqlValue.FromInteger(name == "table_info" ? ordinal++ : i);
                    row[1] = SqlValue.FromText(column.Name); row[2] = SqlValue.FromText(column.DeclaredType);
                    row[3] = SqlValue.FromInteger(column.NotNull ? 1 : 0);
                    row[4] = column.DefaultSql is null ? SqlValue.Null : SqlValue.FromText(column.DefaultSql);
                    row[5] = SqlValue.FromInteger(column.PrimaryKeyPosition);
                    if (row.Length == 7) row[6] = SqlValue.FromInteger(column.VirtualHidden?1:column.GeneratedSql is null ? 0 : column.Stored ? 3 : 2);
                    result.Add(row);
                }
                break;
            }
            case "index_list":
                string indexedTable = value.GetText();
                schema=PragmaTable(pragma.Name.Schema,indexedTable)?.Schema??schema;
                result = PragmaIndexes(schema).Where(i => SchemaNames.Equal(i.TableName, indexedTable)).Reverse().Select((i, n) => new[] { SqlValue.FromInteger(n), SqlValue.FromText(i.Name), SqlValue.FromInteger(i.Unique ? 1 : 0), SqlValue.FromText(i.Sql is null ? i.PrimaryKey ? "pk" : "u" : "c"), SqlValue.FromInteger(i.WhereSql is null ? 0 : 1) }).ToList(); break;
            case "database_list":
                // aDb reserves slot 1 for temp even before it is opened. A
                // late temp open must not renumber attached databases.
                int attached=2;
                result=Schemas.Values.OrderBy(s=>s.Name=="main"?0:s.Name=="temp"?1:2)
                    .Select(s=>new[]{SqlValue.FromInteger(s.Name=="main"?0:s.Name=="temp"?1:attached++),SqlValue.FromText(s.Name),SqlValue.FromText(s.Pager.Ephemeral || s.Pager.Temporary || s.Name=="temp"?"":s.Pager.Path)}).ToList();break;
            case "integrity_check": case "quick_check":
            {
                int remaining = 100;
                string? onlyTable = null;
                if (hasValue)
                {
                    // pragma.c parses the unsigned pValue token here; a sign
                    // outside quotes is not part of the limit token.
                    string argument = pragma.ValueToken ?? value.GetText();
                    if (TryPragmaInt32(argument, out int limit)) remaining = limit > 0 ? limit : 100;
                    else onlyTable = value.GetText();
                }
                IEnumerable<DatabaseSchema> checkedSchemas;
                if (onlyTable is not null)
                {
                    var target = PragmaTable(pragma.Name.Schema, onlyTable)
                        ?? throw new EngineException(ResultCode.Error, $"no such table: {onlyTable}");
                    checkedSchemas = [target.Schema];
                }
                else checkedSchemas = pragma.Name.Schema is not null ? [schema]
                    : Schemas.Values.OrderBy(s => s.Name == "main" ? 0 : s.Name == "temp" ? 1 : 2);
                result = [];
                foreach (var checkedSchema in checkedSchemas)
                {
                    var errors = CheckDatabaseIntegrity(checkedSchema, name == "quick_check", remaining, onlyTable, out int groupedErrors);
                    result.AddRange(errors.Select(s => new[] { SqlValue.FromText(s) }));
                    remaining -= errors.Count + groupedErrors;
                    if (remaining <= 0) break;
                }
                if (result.Count == 0) result.Add([SqlValue.FromText("ok")]);
                break;
            }
            case "foreign_key_check":
                result = [];
                if(hasValue)
                {
                    var checkedTable=PragmaTable(pragma.Name.Schema,value.GetText());
                    if(checkedTable is null)throw new EngineException(ResultCode.Error,"no such table: "+
                        (pragma.Name.Schema is null?"":pragma.Name.Schema+".")+value.GetText());
                    schema=checkedTable.Schema;
                }
                foreach (var table in schema.Catalog.Tables.Values.Where(t=>!hasValue || SchemaNames.Equal(t.Name,value.GetText())))
                for (int i = 0; i < table.ForeignKeys.Count; i++)
                {
                    ForeignKeyDefinition key = table.ForeignKeys[i]; ResolvedTable? parent = PragmaTable(schema.Name,key.ParentTable);
                    // pragma.c checks the parent key definition even when
                    // the child has no rows; FK schema errors are observable.
                    if(parent is not null)ValidateForeignKeyTarget(schema,table,key,parent.Table);
                    var parents = parent is null?[]:ReadRows(parent);
                    foreach (SqlRow row in ReadRows(new(schema, table)))
                        if (!RowConstraints.ForeignKeyIsNull(table, row.Values, key) && !parents.Any(p => RowConstraints.ForeignKeyMatches(table, row.Values, key, parent!.Table, p.Values)))
                            result.Add([SqlValue.FromText(table.Name), table.WithoutRowid ? SqlValue.Null : SqlValue.FromInteger(row.RowId), SqlValue.FromText(key.ParentTable), SqlValue.FromInteger(table.ForeignKeys.Count-1-i)]);
                }
                break;
            case "wal_checkpoint":
                if (!AutoCommit) throw new EngineException(ResultCode.Locked, "database table is locked");
                EndIdleReads();
                var checkpointMode = !hasValue ? CheckpointMode.Passive : value.GetText().ToLowerInvariant() switch { "full" => CheckpointMode.Full, "restart" => CheckpointMode.Restart, "truncate" => CheckpointMode.Truncate, "noop" => CheckpointMode.Noop, _ => CheckpointMode.Passive };
                var checkpoint = Checkpoint(checkpointMode, pragma.Name.Schema);
                result = [[SqlValue.FromInteger(checkpoint.Code == ResultCode.Busy ? 1 : 0),
                    SqlValue.FromInteger(checkpoint.HasFrameCounts ? checkpoint.LogFrames : -1L),
                    SqlValue.FromInteger(checkpoint.HasFrameCounts ? checkpoint.CheckpointedFrames : -1L)]]; break;
            default: result=RuntimePragma(pragma,schema,value,hasValue,boolean);break;
        }
        if (AutoCommit && ActiveReaders == 0) EndIdleReads();
        return result;

        List<SqlValue[]> Header(int index)
        { if (hasValue) {long number=value.ToInteger();Mutate(() => schema.Tree.SetMeta(index,number is >=int.MinValue and <=int.MaxValue?unchecked((uint)number):0)); return []; } return [[SqlValue.FromInteger(unchecked((int)schema.Tree.GetMeta(index)))]]; }
        void Mutate(Action action)
        {
            var scope = EnterStatement(true);
            try { EnlistWrite(schema); action(); scope.Complete(); }
            catch { scope.Abort(); throw; }
        }
    }

    // util.c:sqlite3GetInt32 accepts a numeric prefix, including unsigned hex,
    // and treats an out-of-range argument as a table name instead of throwing.
    private static bool TryPragmaInt32(string text, out int limit)
    {
        limit = 0;
        ReadOnlySpan<char> digits = text;
        bool negative = false;
        if (digits.Length != 0 && digits[0] is '+' or '-')
        { negative = digits[0] == '-'; digits = digits[1..]; }
        else if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
            int count = 0;
            while (count < digits.Length && char.IsAsciiHexDigit(digits[count])) count++;
            return count != 0 && uint.TryParse(digits[..count], System.Globalization.NumberStyles.AllowHexSpecifier,
                System.Globalization.CultureInfo.InvariantCulture, out uint hex) && hex <= int.MaxValue && (limit = (int)hex) >= 0;
        }
        int end = 0;
        while (end < digits.Length && char.IsAsciiDigit(digits[end])) end++;
        if (end == 0 || !ulong.TryParse(digits[..end], out ulong number) || number > (negative ? 2147483648UL : int.MaxValue)) return false;
        limit = negative ? unchecked(-(int)number) : (int)number;
        return true;
    }

    private IReadOnlyList<string> CheckDatabaseIntegrity(DatabaseSchema schema, bool quick, int maximumErrors, string? onlyTable, out int groupedErrors)
    {
        groupedErrors = 0;
        var errors = new List<string>();
        IEnumerable<TableDefinition> tables = schema.Catalog.Tables.Values;
        bool schemaTable = onlyTable is not null && (SchemaNames.Equal(onlyTable, "sqlite_schema") || SchemaNames.Equal(onlyTable, "sqlite_master") ||
            schema.Name == "temp" && (SchemaNames.Equal(onlyTable, "sqlite_temp_schema") || SchemaNames.Equal(onlyTable, "sqlite_temp_master")));
        if (onlyTable != null)
        {
            if (!schema.Catalog.Tables.TryGetValue(onlyTable, out TableDefinition? one) && !schemaTable && !schema.Catalog.VirtualTables.ContainsKey(onlyTable)) throw new EngineException(ResultCode.Error, $"no such table: {onlyTable}");
            tables = one is null?[]:[one];
        }
        // pragma.c limits table-qualified checks to that table and its indexes.
        // In particular, unrelated schema aliases may deliberately share a root
        // in corruption tests; only a full check diagnoses global ownership.
        var roots = schemaTable ? [1u] : schema.Catalog.Entries.Where(e=>e.RootPage>0 && (onlyTable is null || SchemaNames.Equal(e.TableName,onlyTable))).Select(e=>e.RootPage);
        var structural = schema.Tree.IntegrityCheck(roots, partial:onlyTable is not null);
        if (structural.Count != 0)
        {
            // OP_IntegrityCk groups unreachable pages into one result row, but
            // each page consumes the shared budget. The readable trees still
            // need constraint/index checks after this ownership diagnostic.
            if (structural.All(error => error.StartsWith("Page ", StringComparison.Ordinal) && error.EndsWith(" is never used.", StringComparison.Ordinal)))
            {
                int count = Math.Min(structural.Count, maximumErrors);
                errors.Add($"*** in database {schema.Name} ***\n" + string.Join('\n', structural.Take(count).Select(error => error.Replace(" is never used.", ": never used"))));
                groupedErrors = count - 1;
                maximumErrors -= groupedErrors;
                if (errors.Count >= maximumErrors) return errors;
            }
            else return structural.Take(maximumErrors).ToArray();
        }
        TextEncoding encoding = schema.Tree.Encoding;
        var work = new List<(ResolvedTable Table, List<IntegrityIndex> Indexes)>();
        foreach (TableDefinition table in tables)
        {
            Tick(); var resolved = new ResolvedTable(schema, table); long rowCount;
            try { rowCount = schema.Tree.CountEntries(table.RootPage, Tick); }
            catch (EngineException e) when (e.PrimaryCode is ResultCode.Corrupt or ResultCode.NotADatabase)
            {
                errors.Add($"{table.Name}: {e.Message}");
                if (errors.Count >= maximumErrors) return errors;
                continue;
            }
            var indexes = new List<IntegrityIndex>();
            foreach (IndexDefinition index in schema.Catalog.Indexes.Values.Where(i => SchemaNames.Equal(i.TableName, table.Name)))
            {
                Tick();
                var fields = IndexFields(index, table);
                try
                {
                    // Like OP_Count/OP_Found, retain a cursor and one key per
                    // index instead of decoding the entire database into RAM.
                    var cursor = schema.Tree.CreateIndexReadCursor(index.RootPage, fields);
                    long count = 0; byte[]? previous = null;
                    if (cursor.Seek([])) do
                    {
                        Tick(); var record = cursor.CurrentRecord();
                        if (previous is not null && BtreeRecordComparer.Compare(previous, record, fields, encoding) >= 0)
                            throw new EngineException(ResultCode.Corrupt, "Index keys are not strictly ordered.");
                        previous = record.ToArray(); count++;
                    } while (cursor.Next());
                    if (index.WhereSql is null && count != rowCount) errors.Add($"wrong # of entries in index {index.Name}");
                    if (!quick) indexes.Add(new(index, fields, cursor, encoding));
                }
                catch (EngineException e) when (e.PrimaryCode is ResultCode.Corrupt or ResultCode.NotADatabase)
                { errors.Add($"{index.Name}: {e.Message}"); }
                if (errors.Count >= maximumErrors) return errors;
            }
            work.Add((resolved, indexes));
        }
        foreach (var item in work)
        {
            var resolved = item.Table;
            var table = resolved.Table;
            long ordinal = 0;
            using var rows = SourceIterator(new(new(schema.Name, table.Name), table.Name, "", null) { Resolved = resolved }, [], null).GetEnumerator();
            while (true)
            {
                SqlRow row;
                try { if (!rows.MoveNext()) break; row = rows.Current; }
                catch (EngineException e) when (e.PrimaryCode is ResultCode.Corrupt or ResultCode.NotADatabase)
                { errors.Add($"{table.Name}: {e.Message}"); if (errors.Count >= maximumErrors) return errors; break; }
                try { RowConstraints.Validate(table, row.Values, (expression, values) => EvalSql(expression, SqlRow.Single(table, row.RowId, values), [],pure:true,generated:true), ignoreChecks:IgnoreCheckConstraints, overrideConflict: ConflictAction.Abort, evaluateCheck: (expression, values) => EvalSql(expression, SqlRow.Single(table, row.RowId, values), [],pure:true,predicate:true)); }
                catch (EngineException e) when (e.PrimaryCode == ResultCode.Constraint)
                {
                    if(e.Code==ResultCode.ConstraintDatatype)
                    {
                        int column=Enumerable.Range(0,table.Columns.Count).First(i=>row.Values[i].Type!=StorageClass.Null &&
                            (table.Columns[i].StrictStorageMask & (1<<(int)row.Values[i].Type))==0);
                        errors.Add("non-"+table.Columns[column].DeclaredType+" value in "+table.Name+"."+table.Columns[column].Name);
                    }
                    else errors.Add(e.Code == ResultCode.ConstraintCheck ? "CHECK constraint failed in " + table.Name : e.Code == ResultCode.ConstraintNotNull ? "NULL value in " + table.Name + "." + table.Columns.First(c => c.NotNull && row.Values[table.RequireColumn(c.Name)].Type == StorageClass.Null).Name : "non-" + e.Message);
                }
                if (errors.Count >= maximumErrors) return errors;
                foreach (var check in item.Indexes)
                {
                    var index = check.Definition;
                    if (index.WhereSql is not null && ExpressionRuntime.Truth(EvalSql(index.WhereSql, row, [], pure:true)) != true) continue;
                    var key = IndexValues(index, table, row);
                    var actual = check.Find(key);
                    if (actual is null)
                    {
                        errors.Add(ComputedIndexMask(index, table) != 0 && FindStaleIndexKey(resolved,index,key,check.Fields,integrity:true) is not null
                            ? $"index {index.Name} stores an imprecise floating-point value for row {ordinal + 1}"
                            : $"row {ordinal + 1} missing from index {index.Name}");
                    }
                    else
                    {
                        for (int term = 0; term < index.Terms.Count; term++)
                        {
                            if (check.Fields[term].Collation != BuiltinCollation.Binary && SqlValue.Compare(key[term], actual[term], BuiltinCollation.Binary, encoding) != 0)
                            { errors.Add($"row {ordinal + 1} values differ from index {index.Name}"); break; }
                        }
                        if (errors.Count >= maximumErrors) return errors;
                        if (index.Unique && check.Cursor.Next())
                        {
                            bool duplicate = true;
                            var next = RecordCodec.Decode(check.Cursor.CurrentRecord(), encoding);
                            for (int term = 0; term < index.Terms.Count; term++)
                            {
                                var column = index.Terms[term].ColumnName;
                                bool allowsNull = column is null || !table.Columns[table.RequireColumn(column)].NotNull;
                                if (allowsNull && key[term].Type == StorageClass.Null || term >= next.Length ||
                                    SqlValue.Compare(key[term], next[term], check.Fields[term].Collation, encoding) != 0)
                                { duplicate = false; break; }
                            }
                            if (duplicate) errors.Add($"non-unique entry in index {index.Name}");
                        }
                    }
                    if (errors.Count >= maximumErrors) return errors;
                }
                ordinal++;
            }
        }
        foreach (var definition in schema.Catalog.VirtualTables.Values)
        {
            if (onlyTable is not null && !SchemaNames.Equal(onlyTable, definition.Name)) continue;
            var table = ConnectVirtual(schema, definition).Virtual!.Table;
            errors.AddRange(VirtualCall(() => table.IntegrityCheck(quick).Take(maximumErrors - errors.Count).ToArray()));
            if (errors.Count >= maximumErrors) return errors;
        }
        return errors;
    }

    private sealed class IntegrityIndex(IndexDefinition definition, KeyField[] fields, BtreeDatabase.IndexReadCursor cursor, TextEncoding encoding) : IComparer<SqlValue[]>
    {
        internal IndexDefinition Definition => definition;
        internal KeyField[] Fields => fields;
        internal BtreeDatabase.IndexReadCursor Cursor => cursor;
        internal SqlValue[]? Find(SqlValue[] key)
        {
            if (!cursor.Seek(key)) return null;
            var actual = RecordCodec.Decode(cursor.CurrentRecord(), encoding);
            return Compare(key, actual) == 0 ? actual : null;
        }

        public int Compare(SqlValue[]? left, SqlValue[]? right)
        {
            int count = Math.Min(left!.Length, right!.Length);
            for (int i = 0; i < count; i++)
            {
                KeyField field = i < fields.Length ? fields[i] : default;
                int value = SqlValue.Compare(left[i], right[i], field.Collation, encoding);
                if (value != 0) return field.Descending ? -value : value;
            }
            return left.Length.CompareTo(right.Length);
        }
    }
}
