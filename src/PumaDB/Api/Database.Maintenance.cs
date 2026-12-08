using PumaDB.Core;
using PumaDB.Maintenance;
using PumaDB.Schema;
using PumaDB.Sql;
using PumaDB.Storage;
using PumaDB.Values;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    internal int MaintenanceChildren;
    internal int ActiveBackupSources;
    internal int ActiveBlobWriters;
    internal StatementScope? BlobWriteScope;
    internal bool BackupDestinationActive;
    internal long MaintenanceMutationVersion;
    private sealed class BlobEpoch { internal long Generation; internal int References; }
    private readonly Dictionary<(DatabaseSchema Schema, string Table, long Rowid), BlobEpoch> _rowGenerations = [];
    internal void MarkRowChanged(DatabaseSchema schema, string table, long rowid)
    {
        if(_replacementPin is not null)CheckReplacementPin(schema,table);
        MaintenanceMutationVersion++;
        if (_rowGenerations.Count == 0) return;
        if (_rowGenerations.TryGetValue((schema, table, rowid), out BlobEpoch? epoch)) epoch.Generation++;
    }
    private void MarkTableCleared(DatabaseSchema schema, string table)
    {
        if (_replacementPin is not null) CheckReplacementPin(schema, table);
        MaintenanceMutationVersion++;
        foreach (var (key, epoch) in _rowGenerations)
            if (ReferenceEquals(key.Schema, schema) && SchemaNames.Equal(key.Table, table)) epoch.Generation++;
    }
    internal long RowGeneration(DatabaseSchema schema, string table, long rowid)
        => _rowGenerations.TryGetValue((schema, table, rowid), out BlobEpoch? epoch) ? epoch.Generation : 0;
    internal long RetainBlobRow(DatabaseSchema schema, string table, long rowid)
    {
        var key = (schema, table, rowid);
        if (!_rowGenerations.TryGetValue(key, out BlobEpoch? epoch)) _rowGenerations.Add(key, epoch = new());
        epoch.References++; return epoch.Generation;
    }
    internal void ReleaseBlobRow(DatabaseSchema schema, string table, long rowid)
    {
        var key = (schema, table, rowid);
        if (_rowGenerations.TryGetValue(key, out BlobEpoch? epoch) && --epoch.References == 0) _rowGenerations.Remove(key);
    }
    internal void RetainMaintenance()
    {
        CheckOpen();
        MaintenanceChildren++;
    }
    internal void ReleaseMaintenance()
    {
        MaintenanceChildren--;
        if (_closing && MaintenanceChildren == 0 && _statementHead is null) CloseCore();
    }

    /// <summary>Returns an owned copy of the selected database snapshot, including its WAL pages.</summary>
    public byte[] Serialize(string schema = "main", int maximumBytes = DatabaseConstants.MaximumAllocationSize)
    { lock (Gate) { CheckOpen(); return DatabaseImage.Serialize(Schema(schema).Pager, maximumBytes); } }

    /// <summary>Creates a private in-memory connection owning a copy of a complete database image.</summary>
    public static Database Deserialize(ReadOnlySpan<byte> image, DatabaseOptions? options = null, bool readOnly = false,
        int maximumBytes = 64 * 1024 * 1024)
    {
        var configured = EngineInfo.OpenOptions(options);
        PagePager? pager = null;
        Database? result = null;
        try
        {
            // Transfer the requested storage policy into the image's actual
            // pager. The serialized header owns page size; the connection owns
            // callbacks and the supplied cache/undo/durability limits.
            pager = DatabaseImage.Deserialize(image, configured.Storage with { BusyHandler = null }, readOnly, maximumBytes);
            result = new Database(":memory:", configured, pager);
            result.Main.Refresh(); pager.Rollback(); return result;
        }
        catch
        {
            if (result is not null) result.Dispose();
            else { pager?.Dispose(); EngineInfo.Closed(); }
            throw;
        }
    }

    public BackupSession BeginBackup(Database destination, string sourceSchema = "main", string destinationSchema = "main")
        => new(this, destination, sourceSchema, destinationSchema);

    internal DatabaseSchema BackupSchema(string name)
        => SchemaNames.Equal(name, "temp") ? SchemaForCreate("temp", true, pragma: true) : Schema(name);

    public void BackupTo(Database destination, string sourceSchema = "main", string destinationSchema = "main")
    {
        using BackupSession backup = BeginBackup(destination, sourceSchema, destinationSchema);
        ResultCode code = backup.Step(); if (code != ResultCode.Done) throw new EngineException(code, "Backup could not complete.");
    }

    /// <summary>Opens a fixed-size BLOB/TEXT value. Writes never resize the value and indexed columns cannot be written.</summary>
    public BlobHandle OpenBlob(string table, string column, long rowid, bool writable = false, string schema = "main")
    {
        lock (Gate)
        {
            RefreshSchemas(); var resolved = ResolveTable(new(schema, table));
            if (resolved.View != null) throw new EngineException(ResultCode.Error, "cannot open view: " + table);
            if (resolved.Virtual != null) throw new EngineException(ResultCode.Error, "cannot open virtual table: " + table);
            if (resolved.Table.WithoutRowid) throw new EngineException(ResultCode.Error, "cannot open table without rowid: " + table);
            int i = resolved.Table.FindColumn(column);
            if (i < 0) throw new EngineException(ResultCode.Error, "no such column: \"" + column + "\"");
            if (resolved.Table.Columns[i].GeneratedSql != null) throw new EngineException(ResultCode.Error, "cannot open generated column for incremental BLOB I/O");
            if (writable)
            {
                if (resolved.Table.Columns[i].PrimaryKeyPosition != 0 || resolved.Schema.Catalog.Indexes.Values.Any(index => SchemaNames.Equal(index.TableName, table) &&
                    (index.Terms.Any(t => t.ColumnName != null && SchemaNames.Equal(t.ColumnName, column) || ExpressionMentions(t.ExpressionSql, column)) || index.WhereSql != null && ExpressionMentions(index.WhereSql, column))))
                    throw new EngineException(ResultCode.Error, "cannot open indexed column for writing");
                if (ForeignKeys && resolved.Table.ForeignKeys.Any(f => f.Columns.Any(c => SchemaNames.Equal(c, column)))) throw new EngineException(ResultCode.Error, "cannot open foreign key column for writing");
                if (resolved.Table.Columns.Any(c => c.GeneratedSql != null && ExpressionMentions(c.GeneratedSql, column))) throw new EngineException(ResultCode.Error, "cannot open column used by a generated column for writing");
            }
            return new(this, resolved, i, rowid, writable);
        }
    }
    internal static bool ExpressionMentions(string expression, string column) => SqlParser.ParseForExecution("SELECT " + expression).Tokens
        .Any(t => t.Kind != SqlTokenKind.STRING && SchemaNames.Equal(SqlText.UnquoteIdentifier(t.Text), column));
}

/// <summary>An incremental online backup with a pinned source snapshot and atomic destination publication.</summary>
public sealed partial class BackupSession : IDisposable
{
    private static readonly object BackupGate = new();
    private readonly Database source, destination;
    private readonly DatabaseSchema origin, target;
    private OnlineBackup backup;
    private long sourceVersion;
    private uint sourceCookie;
    private bool disposed;
    public uint PageCount => backup.PageCount;
    public uint RemainingPages => backup.RemainingPages;
    public bool Complete => backup.Complete;
    internal BackupSession(Database source, Database destination, string sourceSchema, string destinationSchema)
    {
        if (ReferenceEquals(source, destination)) throw new EngineException(ResultCode.Error, "Backup source and destination connections must differ.");
        this.source = source; this.destination = destination;
        lock (BackupGate) lock (source.Gate) lock (destination.Gate)
        {
            source.RetainMaintenance();
            try { destination.RetainMaintenance(); }
            catch { source.ReleaseMaintenance(); throw; }
            try
            {
                if (!destination.AutoCommit || destination.ActiveReaders != 0 || destination.BackupDestinationActive)
                    throw new EngineException(ResultCode.Busy, "Destination database is in use.");
                target = destination.BackupSchema(destinationSchema); origin = source.BackupSchema(sourceSchema);
                // Creating TEMP refreshes its catalog and opens a read. Release
                // that idle read before the backup acquires its write lease.
                destination.EndIdleReads();
                backup = new(origin.Pager, target.Pager);
                sourceVersion = source.MaintenanceMutationVersion; sourceCookie = origin.Tree.SchemaCookie;
                source.RetainSchema(origin); destination.RetainSchema(target);
                source.ActiveReaders++; source.ActiveBackupSources++; destination.BackupDestinationActive = true;
            }
            catch { source.ReleaseMaintenance(); destination.ReleaseMaintenance(); throw; }
        }
    }
    public ResultCode Step(int pages = -1)
    {
        lock (BackupGate) lock (source.Gate) lock (destination.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            try
            {
                source.Tick(); destination.Tick();
                // backup.c returns BUSY while the source connection owns a
                // write transaction. The caller can retry after COMMIT/ROLLBACK.
                if (origin.Pager.TransactionState == PagerTransactionState.Write) return ResultCode.Busy;
                if (!backup.Complete && (sourceVersion != source.MaintenanceMutationVersion || sourceCookie != origin.Tree.SchemaCookie))
                {
                    backup.Dispose(); backup = new(origin.Pager, target.Pager);
                    sourceVersion = source.MaintenanceMutationVersion; sourceCookie = origin.Tree.SchemaCookie;
                }
                ResultCode result = backup.Step(pages); if (result == ResultCode.Done) target.Invalidate(); return result;
            }
            catch { DisposeCore(); throw; }
        }
    }
    public void Dispose()
    {
        lock (BackupGate) lock (source.Gate) lock (destination.Gate)
        {
            _resultClosed = true;
            DisposeCore();
        }
    }
    private void DisposeCore()
    {
        if (disposed) return; disposed = true;
        try { backup.Dispose(); target.Invalidate(); }
        finally
        {
            source.ActiveReaders--; source.ActiveBackupSources--; destination.BackupDestinationActive = false;
            source.ReleaseSchema(origin); destination.ReleaseSchema(target);
            try { if (source.AutoCommit && source.ActiveReaders == 0) source.EndIdleReads(); }
            finally { source.ReleaseMaintenance(); destination.ReleaseMaintenance(); }
        }
    }
}

/// <summary>Incremental access to one row value. Updating/deleting the row through another operation expires this handle.</summary>
public sealed partial class BlobHandle : IDisposable
{
    private readonly Database database;
    private readonly ResolvedTable table;
    private readonly int column;
    private readonly bool writable;
    private readonly StatementScope scope;
    private uint cookie;
    private long rollbackVersion;
    private readonly long schemaRollbackVersion;
    private long rowid, generation;
    private BtreeDatabase.TablePayload payload;
    private int valueOffset, valueLength;
    private bool expired, disposed, scopeReleased;
    public int Length => scopeReleased ? 0 : valueLength;
    public bool Writable => writable;

    internal BlobHandle(Database database, ResolvedTable table, int column, long rowid, bool writable)
    {
        this.database = database; this.table = table; this.column = column; this.rowid = rowid; this.writable = writable;
        database.RetainMaintenance(); StatementScope? entered = null;
        if (writable) { database.ActiveBlobWriters++; database.ActiveReaders++; }
        try
        {
            entered = writable ? database.BlobWriteScope ??= database.EnterStatement(true) : database.EnterStatement(false);
            scope = entered; scope.UseSchema(table.Schema); if (writable) database.EnlistWrite(table.Schema); cookie = table.Schema.Tree.SchemaCookie; rollbackVersion = database.RollbackVersion;
            schemaRollbackVersion=database.SchemaRollbackVersion;
            (payload, valueOffset, valueLength) = ReadRow(rowid);
            generation = database.RetainBlobRow(table.Schema, table.Table.Name, rowid);
        }
        catch
        {
            if (writable) { database.ActiveBlobWriters--; database.ActiveReaders--; }
            try
            {
                if (!writable || database.ActiveBlobWriters == 0) { entered?.Abort(); if (writable) database.BlobWriteScope = null; }
            }
            finally { database.ReleaseMaintenance(); }
            throw;
        }
    }
    public void Read(int offset, Span<byte> destination)
    { lock (database.Gate) { Check(); Range(offset, destination.Length); payload.Read(valueOffset + offset, destination); } }
    public byte[] ReadAll()
    {
        lock (database.Gate)
        {
            Check(); byte[] result = new byte[valueLength]; payload.Read(valueOffset, result); return result;
        }
    }
    public void Write(int offset, ReadOnlySpan<byte> source)
    {
        lock (database.Gate)
        {
            Check(); if (!writable) throw new EngineException(ResultCode.ReadOnly, "BLOB handle is read-only."); Range(offset, source.Length);
            // Indexed/foreign-key/generated dependencies were rejected at open. BLOB writes do
            // not invoke UPDATE triggers or re-evaluate CHECK constraints, matching sqlite3_blob_write.
            database.EnlistWrite(table.Schema);
            payload.Write(valueOffset + offset, source);
            // sqlite3_blob_write changes bytes in place; it does not expire
            // other incremental handles on this row (SQL UPDATE/DELETE does).
        }
    }
    public void Reopen(long newRowid)
    {
        lock (database.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            try
            {
                RefreshAfterRollback();
                if (!expired && cookie != table.Schema.Tree.SchemaCookie) RefreshUnchangedSchema();
                if (expired) throw new EngineException(ResultCode.Abort, "BLOB handle has expired.");
                var next = ReadRow(newRowid);
                database.ReleaseBlobRow(table.Schema, table.Table.Name, rowid);
                (payload, valueOffset, valueLength) = next;
                rowid = newRowid; generation = database.RetainBlobRow(table.Schema, table.Table.Name, rowid); expired = false;
            }
            catch { Expire(); throw; }
        }
    }
    private (BtreeDatabase.TablePayload Payload, int Offset, int Length) ReadRow(long id)
    {
        var cursor = table.Schema.Tree.OpenTablePayload(table.Table.RootPage, id);
        Span<byte> prefix = stackalloc byte[Math.Min(9, cursor.Length)]; cursor.Read(0, prefix);
        ulong size = SqliteVarint.Read(prefix, out int used);
        if (size < (ulong)used || size > (ulong)cursor.Length)
            throw EngineException.CorruptStorage("Invalid record header length.");
        Span<byte> header = size <= 256 ? stackalloc byte[(int)size] : new byte[(int)size];
        cursor.Read(0, header);
        var field = RecordCodec.FieldLocation(header, cursor.Length, Array.IndexOf(table.Table.StorageOrder, column));
        if (field.Type < 12) throw new EngineException(ResultCode.Error, "cannot open value of type " +
            (field.Type == 0 ? "null" : field.Type == 7 ? "real" : "integer"));
        return (cursor, field.Offset, field.Length);
    }
    private void Check()
    {
        ObjectDisposedException.ThrowIf(disposed, this); database.Tick();
        RefreshAfterRollback();
        if (!expired && cookie != table.Schema.Tree.SchemaCookie) RefreshUnchangedSchema();
        if (expired || generation != database.RowGeneration(table.Schema, table.Table.Name, rowid))
        { Expire(); throw new EngineException(ResultCode.Abort, "BLOB handle has expired."); }
    }
    private void RefreshUnchangedSchema()
    {
        uint current = table.Schema.Tree.SchemaCookie;
        table.Schema.Refresh();
        // Creating an unrelated object may relocate overflow pages without
        // changing this table. TablePayload refreshes its map on ImageVersion;
        // a schema-cookie increment alone must not expire the BLOB cursor.
        if (table.Schema.Catalog.Tables.TryGetValue(table.Table.Name, out var definition) &&
            definition.RootPage == table.Table.RootPage && definition.Sql == table.Table.Sql &&
            (!writable || !table.Schema.Catalog.Indexes.Values.Any(index =>
                SchemaNames.Equal(index.TableName, table.Table.Name) &&
                (index.Terms.Any(term => term.ColumnName is { } name && SchemaNames.Equal(name, definition.Columns[column].Name) ||
                    Database.ExpressionMentions(term.ExpressionSql, definition.Columns[column].Name)) ||
                index.WhereSql is { } predicate && Database.ExpressionMentions(predicate, definition.Columns[column].Name)))))
            cookie = current;
        else expired = true;
    }
    private void RefreshAfterRollback()
    {
        if(rollbackVersion==database.RollbackVersion)return;
        // btree.c saves read-only cursor positions while tripping writers.
        // Restore the payload location: rolled-back splits can move the cell.
        // btree.c trips these cursors with SQLITE_ABORT_ROLLBACK. Unlike plain
        // SQLITE_ABORT, vdbeblob.c retains their statement and byte length;
        // repeat I/O keeps that extended code until a failed reopen or close.
        if(!expired && (writable || schemaRollbackVersion!=database.SchemaRollbackVersion))
            throw new EngineException(ResultCode.AbortRollback,"abort due to ROLLBACK");
        if(!expired)
        {
            try{(payload,valueOffset,valueLength)=ReadRow(rowid);rollbackVersion=database.RollbackVersion;}
            catch(EngineException){expired=true;}
        }
        if(expired){Expire();throw new EngineException(ResultCode.Abort,"BLOB handle has expired.");}
    }
    private void Range(int offset, int length)
    { if (offset < 0 || length < 0 || offset > valueLength - length) throw new EngineException(ResultCode.Error, "BLOB read/write exceeds the value size."); }
    private void Expire()
    {
        expired = true;
        // vdbeblob.c finalizes the internal statement on SQLITE_ABORT or a
        // failed reopen. Retain the owned handle, but release its pager lease
        // now so an expired writer cannot block another connection.
        ReleaseScope();
    }
    private void ReleaseScope()
    {
        if (scopeReleased) return;
        scopeReleased = true;
        bool currentWriter = writable && rollbackVersion == database.RollbackVersion;
        if (writable) database.ActiveReaders--;
        if (currentWriter) database.ActiveBlobWriters--;
        try { if (!currentWriter || database.ActiveBlobWriters == 0) { if (currentWriter) database.BlobWriteScope = null; scope.Complete(); if(database.HasPendingWal)database.AfterOperation(); } }
        catch { scope.Abort(); throw; }
        finally { database.ReleaseBlobRow(table.Schema, table.Table.Name, rowid); }
    }
    public void Dispose()
    {
        lock (database.Gate)
        {
            if (disposed) return; disposed = true;
            try { ReleaseScope(); }
            finally { database.ReleaseMaintenance(); }
        }
    }
}
