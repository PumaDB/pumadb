namespace PumaDB.Data.Sqlite;

internal sealed class SqliteConnectionFactory
{
    internal static readonly SqliteConnectionFactory Instance = new();
    internal const int MaximumPoolGroups = 32;
    private readonly Dictionary<string, SqliteConnectionPoolGroup> _groups = new(StringComparer.Ordinal);
    private readonly Queue<string> _insertionOrder = new();
    private readonly object _gate = new();
    // Also reclaim abandoned logical owners and bound idle handle lifetime.
    private readonly Timer _prune;

    private SqliteConnectionFactory()
    {
        _prune = new Timer(_ => Prune(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => ClearPools();
    }
    internal SqliteConnectionPoolGroup GetPoolGroup(string connectionString)
    {
        SqliteConnectionPoolGroup? retired = null;
        SqliteConnectionPoolGroup group;
        lock (_gate)
        {
            if (_groups.TryGetValue(connectionString, out var existing)) return existing;
            var options = new SqliteConnectionStringBuilder(connectionString);
            group = new SqliteConnectionPoolGroup(options, connectionString);
            if (_groups.Count == MaximumPoolGroups)
            {
                var oldestKey = _insertionOrder.Dequeue();
                _groups.Remove(oldestKey, out retired);
            }
            _groups.Add(connectionString, group);
            _insertionOrder.Enqueue(connectionString);
        }
        // Physical disposal may checkpoint. Keep I/O outside the global key map.
        retired?.Retire();
        return group;
    }
    internal SqliteConnectionInternal GetConnection(SqliteConnection owner)
    {
        var group = owner.PoolGroup;
        if (group.Retired) owner.PoolGroup = group = GetPoolGroup(owner.ConnectionString);
        return group.Rent(owner);
    }
    internal void ClearPools()
    {
        SqliteConnectionPoolGroup[] groups;
        lock (_gate) groups = _groups.Values.ToArray();
        foreach (var group in groups) group.Clear();
    }
    private void Prune()
    {
        SqliteConnectionPoolGroup[] groups;
        lock (_gate) groups = _groups.Values.ToArray();
        foreach (var group in groups)
        {
            try { group.Prune(); }
            catch (Exception error) { EngineInfo.Log(ResultCode.IoError, "Provider pool pruning: " + error.Message); }
        }
    }
}

internal sealed class SqliteConnectionPoolGroup(SqliteConnectionStringBuilder connectionOptions, string connectionString)
{
    internal const int MaximumIdleHandles = 4;
    private readonly object _gate = new();
    private readonly Stack<SqliteConnectionInternal> _idle = new();
    private readonly HashSet<SqliteConnectionInternal> _active = [];
    private long _generation;
    internal bool Retired { get; private set; }
    internal SqliteConnectionStringBuilder ConnectionOptions { get; } = connectionOptions;
    internal string ConnectionString { get; } = connectionString;
    internal bool IsNonPooled { get; } = !connectionOptions.Pooling || connectionOptions.DataSource.Length == 0
        || connectionOptions.DataSource == ":memory:" || connectionOptions.Mode == SqliteOpenMode.Memory;
    internal int IdleCount { get { lock (_gate) return _idle.Count; } }

    internal SqliteConnectionInternal Rent(SqliteConnection owner)
    {
        long generation;
        lock (_gate)
        {
            while (_idle.TryPop(out var handle))
            {
                if (handle.FileIdentityMatches) { handle.Activate(owner); _active.Add(handle); return handle; }
                handle.Dispose();
            }
            generation = _generation;
        }
        // Opening and executing happen outside the pool lock.
        var created = new SqliteConnectionInternal(ConnectionOptions, IsNonPooled ? null : this, generation, owner.DefaultTimeout);
        created.Activate(owner);
        if (!IsNonPooled) lock (_gate) _active.Add(created);
        return created;
    }
    internal bool Return(SqliteConnectionInternal handle, long generation, bool reusable)
    {
        lock (_gate)
        {
            _active.Remove(handle);
            if (!reusable || Retired || generation != _generation || _idle.Count >= MaximumIdleHandles) return false;
            _idle.Push(handle);
            return true;
        }
    }
    internal void Clear()
    {
        lock (_gate)
        {
            _generation++;
            while (_idle.TryPop(out var handle)) handle.Dispose();
            List<SqliteConnectionInternal>? leaked = null;
            foreach (var handle in _active)
            {
                handle.DoNotPool();
                if (handle.Leaked) (leaked ??= []).Add(handle);
            }
            // Reference Clear() reclaims abandoned owners immediately. Waiting
            // for the pruning timer leaves their file locks alive on Windows.
            if (leaked is not null)
                foreach (var handle in leaked)
                { _active.Remove(handle); handle.Dispose(); }
        }
    }
    internal void Retire() { lock (_gate) { Retired = true; Clear(); } }
    internal void Prune()
    {
        lock (_gate)
        {
            while (_idle.TryPop(out var idle)) idle.Dispose();
            foreach (var handle in _active.Where(h => h.Leaked).ToArray())
            { _active.Remove(handle); handle.Dispose(); }
        }
    }
}
