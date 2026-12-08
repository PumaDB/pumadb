using System.Collections.Concurrent;
using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Values;

namespace PumaDB.Api;

public delegate int CollationComparison(ReadOnlySpan<byte> leftUtf8, ReadOnlySpan<byte> rightUtf8);

// Small numeric identities keep the built-in comparison/key hot paths unchanged.
// Custom entries alone use a registry; identities are never reused and the owning
// connection removes their roots on replacement/close. Names remain connection-local.
internal static class CollationCallbacks
{
    private static int _next = 2;
    internal sealed class Entry(string name,Database database,CollationComparison? comparison)
    {
        internal readonly string Name=name;
        internal bool Active=true;
        internal CollationComparison? Comparison = comparison;
        internal int Compare(ReadOnlySpan<byte> left,ReadOnlySpan<byte> right)
        {
            WorkDiagnostics.Count(WorkCounter.CustomCollationComparisons);
            if(!Volatile.Read(ref Active))throw new EngineException(ResultCode.ErrorMissingCollation,"collation registration has expired");
            var compare = Comparison ?? throw new EngineException(ResultCode.ErrorMissingCollation,"no such collation sequence: "+Name);
            try{database.CallbackDepth++;return Math.Sign(compare(left,right));}
            catch(Exception e)when(!Database.IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"Collation callback failed: "+e.Message,e);}
            finally{database.CallbackDepth--;}
        }
    }
    private static readonly ConcurrentDictionary<int, Entry> Entries = new();
    internal static BuiltinCollation Add(string name, Database database, CollationComparison? compare)
    { int id = Interlocked.Increment(ref _next); if(id<3)throw new EngineException(ResultCode.Full,"collation identity space exhausted");Entries[id] = new(name,database,compare); return (BuiltinCollation)id; }
    internal static void Remove(BuiltinCollation id){if(Entries.TryRemove((int)id,out var entry))Volatile.Write(ref entry.Active,false);}
    internal static string Name(BuiltinCollation id) => (int)id < 3 ? id switch { BuiltinCollation.NoCase => "NOCASE", BuiltinCollation.RTrim => "RTRIM", _ => "BINARY" } : Entries.TryGetValue((int)id, out var e) ? e.Name : "expired collation";
    internal static Entry Bind(BuiltinCollation id)=>Entries.TryGetValue((int)id,out var entry)?entry:throw new EngineException(ResultCode.ErrorMissingCollation,"collation registration has expired");
    internal static int Compare(BuiltinCollation id, ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)=>Bind(id).Compare(left,right);
}

public sealed partial class Database
{
    private Dictionary<string, (BuiltinCollation Id, Action? Destroy)>? _collations;
    private Dictionary<string, BuiltinCollation>? _unresolvedCollations;
    private Action<Database,string>? _collationNeeded;
    private bool _requestingCollation;
    internal bool HasApplicationCollations=>_collations is {Count:>0};
    internal bool HasUnresolvedCollations => !SchemaNameValidation && _unresolvedCollations is { Count: > 0 };
    public CallbackRegistration RegisterCollation(string name, CollationComparison comparison, Action? destroy = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); ArgumentNullException.ThrowIfNull(comparison);
        lock(Gate)
        {
            CheckOpen(); CheckRegistrationChange("unable to delete/modify collation sequence due to active statements");
            _collations ??= new(SchemaNames.Comparer);
            if(_collations.Remove(name,out var old)){CollationCallbacks.Remove(old.Id);if(old.Destroy is not null)ReleaseCallback(old.Destroy);}
            // A collation-needed callback fills the schema's existing identity.
            // Expressions already bound during this prepare retain that identity.
            BuiltinCollation id;
            if (_unresolvedCollations?.Remove(name, out id) == true) CollationCallbacks.Bind(id).Comparison = comparison;
            else id=CollationCallbacks.Add(name,this,comparison);
            _collations.Add(name,(id,destroy));InvalidateCollations();
            return new(()=>{lock(Gate){if(_collations?.GetValueOrDefault(name).Id!=id)return;CheckRegistrationChange("unable to delete/modify collation sequence due to active statements");_collations.Remove(name);CollationCallbacks.Remove(id);if(destroy is not null)ReleaseCallback(destroy);InvalidateCollations();}});
        }
    }
    public void SetCollationNeeded(Action<Database,string>? callback) { lock(Gate){CheckOpen();_collationNeeded=callback;} }
    internal BuiltinCollation ResolveCollation(string name)
    {
        if(_collations?.TryGetValue(name,out var entry)==true)return entry.Id;
        if(SchemaNames.Equal(name,"BINARY"))return BuiltinCollation.Binary;
        if(SchemaNames.Equal(name,"NOCASE"))return BuiltinCollation.NoCase;
        if(SchemaNames.Equal(name,"RTRIM"))return BuiltinCollation.RTrim;
        if(_collationNeeded is not null && !_requestingCollation)
        {
            _requestingCollation=true;
            try{_collationNeeded(this,name);}catch(Exception e)when(!IsEngineFailure(e)){throw new EngineException(ResultCode.Error,"Collation-needed callback failed: "+e.Message,e);}finally{_requestingCollation=false;}
            if(_collations?.TryGetValue(name,out entry)==true)return entry.Id;
        }
        throw new EngineException(ResultCode.ErrorMissingCollation,"no such collation sequence: "+name);
    }
    private void InvalidateCollations()
    { InvalidateRegistrations();foreach(var schema in Schemas.Values)schema.Invalidate(); }
    internal void BindCollations(TableDefinition table)
    {
        foreach(var column in table.Columns)column.BoundCollation=ResolveCollation(column.Collation);
        foreach(var constraint in table.IndexConstraints.Concat(table.PrimaryKey is { } pk?[pk]:[]))
            foreach(var term in constraint.Columns)term.BoundCollation=ResolveCollation(term.Collation);
        table.StorageKeyFields=null;table.PlannerPrimaryIndex=null;
    }
    internal void BindCollations(IndexDefinition index)
    { foreach(var term in index.Terms)term.BoundCollation=ResolveCollation(term.Collation);index.StorageLayout=null; }
    internal void BindSchemaCollations(DatabaseSchema schema)
    {
        // prepare.c retains a CollSeq with no comparator until an operation
        // actually needs it. Projection, metadata and UNION ALL remain valid.
        foreach(var table in schema.Catalog.Tables.Values)
        {
            foreach(var column in table.Columns)column.BoundCollation=SchemaCollation(column.Collation);
            foreach(var constraint in table.IndexConstraints.Concat(table.PrimaryKey is { } pk?[pk]:[]))
                foreach(var term in constraint.Columns)term.BoundCollation=SchemaCollation(term.Collation);
        }
        foreach(var index in schema.Catalog.Indexes.Values)foreach(var term in index.Terms)term.BoundCollation=SchemaCollation(term.Collation);
    }
    private BuiltinCollation SchemaCollation(string name)
    {
        if (_collations?.TryGetValue(name, out var registered) == true) return registered.Id;
        if (SchemaNames.Equal(name, "BINARY")) return BuiltinCollation.Binary;
        if (SchemaNames.Equal(name, "NOCASE")) return BuiltinCollation.NoCase;
        if (SchemaNames.Equal(name, "RTRIM")) return BuiltinCollation.RTrim;
        _unresolvedCollations ??= new(SchemaNames.Comparer);
        if (!_unresolvedCollations.TryGetValue(name, out var id))
            _unresolvedCollations.Add(name, id = CollationCallbacks.Add(name, this, null));
        return id;
    }
    internal void RequireCollation(BuiltinCollation id)
    {
        if ((int)id >= 3 && CollationCallbacks.Bind(id) is { Comparison: null } entry)
            _ = ResolveCollation(entry.Name);
    }
}
