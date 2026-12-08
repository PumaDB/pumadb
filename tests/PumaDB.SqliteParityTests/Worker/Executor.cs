extern alias Native;

using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using SqliteConnection = PumaDB.SqliteParity.ManagedConnection;
using SqliteException = PumaDB.SqliteParity.ManagedException;
using SqliteBlob = PumaDB.SqliteParity.ManagedBlob;
using ReferenceConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
namespace PumaDB.SqliteParity;
public static partial class Executor
{
    public static void Validate(Scenario scenario)
    {
        if (scenario.LogicalSynchronization && !SynchronousPolicy.Applicable(scenario))
            throw new InvalidDataException("Storage-sensitive scenarios cannot opt into reduced synchronization");
        if (scenario.Steps.Length is < 1 or > 500 || scenario.MaxRows is < 0 or > 10000 || scenario.MaxResultBytes is < 0 or > 8*1024*1024 ||
            scenario.MaxMemoryBytes is < 4096 or > 64*1024*1024 || scenario.MaxFileBytes is < 4096 or > 64*1024*1024 ||
            scenario.TimeoutMilliseconds is < 1 or > 30000 || scenario.Encoding is not ("UTF-8" or "UTF-16le" or "UTF-16be") ||
            scenario.Culture is not ("invariant" or "en-US" or "tr-TR") ||
            scenario.ComparisonProfile is not ("exact" or "module-logical" or "stat1-logical") || scenario.Backend is not ("bcl" or "macos") || (scenario.File && scenario.Temporary)) throw new InvalidDataException("Invalid scenario limits/culture/profile");
        if (scenario.ComparisonProfile == "stat1-logical" && !scenario.Steps.Any(s=>System.Text.RegularExpressions.Regex.IsMatch(s.Sql,@"(?i)\bANALYZE\b"))) throw new InvalidDataException("Stat1 profile requires ANALYZE");
        foreach (var step in scenario.Steps)
        {
            ValidateApi(step);
            ValidateStatement(step);
            if(step.CommandTimeoutSeconds is <1 or >5) throw new InvalidDataException("Invalid command timeout");
            if (step.IgnoreAnalyzeRowId && !System.Text.RegularExpressions.Regex.IsMatch(step.Sql,@"(?i)\bANALYZE\b")) throw new InvalidDataException("STAT4 rowid exception requires an explicit ANALYZE step");
            if (step.TieColumns is { } ties && (step.Order != "ordered" || ties.Length == 0 || ties.Any(i => i < 0))) throw new InvalidDataException("Invalid ordering tie columns");
            if (step.Kind is "reopen" or "exchange" && (!scenario.File || step.Sql.Length != 0 || step.Connection != "main")) throw new InvalidDataException("File lifecycle requires the owned main file and empty SQL");
            if (step.Sql.Length > 1_000_000 || step.Kind is not ("query" or "columns" or "nonquery" or "register" or "unregister" or "reopen" or "exchange" or "api" or "statement") ||
                step.Order is not ("ordered" or "multiset") || step.Callback is not (null or "identity" or "throw" or "reverse" or "sum" or "backwards" or "window" or "alternating" or "percent-error" or "join-keywords" or "fixture-randomblob" or "int2str" or "external" or "mysort" or "mysort2" or "c1-reverse" or "c1-forward" or "c2-reverse-nocase" or "eval" or "int2hex")) throw new InvalidDataException("Unknown/oversized scenario operation");
            if (step.Parameters is not null) foreach (var p in step.Parameters) _ = p.Value.ToValue();
        }
    }
    public static RunResult Run(Scenario scenario, bool native, string folder)
    {
        Validate(scenario); Directory.CreateDirectory(folder);
        var clock = Stopwatch.StartNew(); Observation[] observations;
        var stepTimes = scenario.MeasureResources ? new double[scenario.Steps.Length] : null;
        double startup = 0;
        var culture = CultureInfo.CurrentCulture; var uiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = scenario.Culture == "invariant" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(scenario.Culture);
            observations = RunConnection(scenario,native,folder,stepTimes,out startup);
        }
        finally { CultureInfo.CurrentCulture = culture; CultureInfo.CurrentUICulture = uiCulture; Directory.Delete(folder,true); }
        double elapsed = clock.Elapsed.TotalMilliseconds;
        return new(observations,elapsed,!Directory.Exists(folder),stepTimes is null ? null : new(startup,stepTimes,Math.Max(0,elapsed-startup-stepTimes.Sum())));
    }
    private static Observation[] RunConnection(Scenario scenario, bool native, string folder, double[]? stepTimes, out double startup)
    {
        long opened = Stopwatch.GetTimestamp(); startup = 0;
        string source = scenario.File ? Path.Combine(folder,"main.db") : scenario.Temporary ? "" : ":memory:";
        DbConnection Open(bool useNative, string? file = null, bool readOnly = false)
        {
            string path=file??source;
            // Native-created images must cross the explicitly supported WAL
            // handoff before PumaDB opens them for writing. This is fixture
            // preparation, not execution of PumaDB SQL through the oracle.
            if(!useNative && !readOnly && File.Exists(path))
            {
                // The source may already be open for writing by another WAL
                // connection. Windows requires compatible sharing on this
                // fixture-only header inspection as well as on the engine.
                using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);Span<byte> header=stackalloc byte[20];
                if(input.Read(header)==header.Length && header[18]==1)
                {input.Dispose();using var conversion=new ReferenceConnection($"Data Source={path};Pooling=False");conversion.Open();using var mode=conversion.CreateCommand();mode.CommandText="PRAGMA journal_mode=WAL";mode.ExecuteNonQuery();}
            }
            DbConnection result = useNative ? new ReferenceConnection($"Data Source={file ?? source};Pooling=False;Mode={(readOnly ? "ReadOnly" : "ReadWriteCreate")}") :
            new SqliteConnection($"Data Source={file ?? source};Pooling=False;Mode={(readOnly ? "ReadOnly" : "ReadWriteCreate")}");
            try { result.Open();
                return result; } catch { result.Dispose(); throw; }
        }
        DbConnection connection = Open(native);
        var connections = new Dictionary<string,DbConnection>(StringComparer.Ordinal) { ["main"] = connection };
        var blobs = new Dictionary<string,(string Owner, Stream Stream)>(StringComparer.Ordinal);
        var statements = new StatementHandles();
        try
        {
        using (var config = connection.CreateCommand()) { config.CommandText = $"PRAGMA encoding='{scenario.Encoding}';PRAGMA foreign_keys=OFF;PRAGMA recursive_triggers=OFF";config.ExecuteNonQuery(); }
        PumaDB.Testing.TestSynchronous.Apply(connection, scenario.LogicalSynchronization);
        startup = Stopwatch.GetElapsedTime(opened).TotalMilliseconds;
        var output = new List<Observation>(); long bytes = 0; int rowCount = 0;
        for (int stepIndex = 0; stepIndex < scenario.Steps.Length; stepIndex++)
        {
            var step = scenario.Steps[stepIndex];
            long started = stepTimes is null ? 0 : Stopwatch.GetTimestamp();
            try
            {
            if (step.Kind == "statement")
            {
                if (step.ProbeTransaction && blobs.Values.Any(b => b.Owner == step.Connection)) throw new InvalidDataException("Transaction probe with an open BLOB");
                var observed = statements.Execute(step, connections, folder, scenario.MaxRows - rowCount, scenario.MaxResultBytes - bytes);
                output.Add(observed);
                foreach (var set in observed.Results) foreach (var row in set.Rows) { rowCount++; bytes += row.Sum(c => c.Bytes); }
                if (rowCount > scenario.MaxRows || bytes > scenario.MaxResultBytes) throw new InvalidDataException("Result budget exceeded");
                CheckFiles(folder, scenario);
                continue;
            }
            if (step.Kind == "api")
            {
                var observed = ExecuteApi(step, connections, blobs, folder, (file, ro) => Open(native,file,ro));
                output.Add(observed);
                foreach (var set in observed.Results) foreach (var row in set.Rows) { rowCount++; bytes += row.Sum(c=>c.Bytes); }
                if (rowCount > scenario.MaxRows || bytes > scenario.MaxResultBytes) throw new InvalidDataException("Result budget exceeded");
                CheckFiles(folder,scenario);
                continue;
            }
            connection = connections[step.Connection];
            if (step.ProbeTransaction && blobs.Values.Any(b=>b.Owner==step.Connection)) throw new InvalidDataException("Transaction probes cannot alter an open BLOB transaction");
            if (step.Kind is "reopen" or "exchange")
            {
                if (step.Kind == "exchange" && connections.Any(c=>c.Key!="main" && c.Value.State==System.Data.ConnectionState.Open)) throw new InvalidDataException("Exchange requires all secondary connections closed");
                CloseBlobs(step.Connection,blobs);
                statements.CloseOwner(connection);
                connection.Dispose();
                if (step.Kind == "exchange") native = !native;
                connection = Open(native); connections[step.Connection] = connection;
                output.Add(new([],0,null,Counters(connection),InTransaction(connection),connection.State.ToString()));
                continue;
            }
            if (step.Kind is "register" or "unregister")
            {
                Register(connection,step.Callback ?? throw new InvalidDataException("Callback required"),step.Kind=="unregister");
                output.Add(new([],0,null,Counters(connection),null,connection.State.ToString())); continue;
            }
            var results = new List<RowSet>(); SqlError? error = null; string phase = "prepare"; int affected = -1;
            using var command = connection.CreateCommand();command.CommandTimeout=step.CommandTimeoutSeconds;command.CommandText=OwnedSql(step.Sql,folder);
            if (step.Parameters is not null) foreach (var binding in step.Parameters)
            { var p=command.CreateParameter();p.ParameterName=binding.Name;p.Value=binding.Value.ToValue();command.Parameters.Add(p); }
            DbDataReader? reader=null;
            try
            {
                if (step.Prepare) command.Prepare();
                phase="execute";
                if (step.Kind=="nonquery") affected=command.ExecuteNonQuery();
                else if (step.Kind=="columns")
                {
                    reader=command.ExecuteReader();long count=reader.FieldCount;
                    while(reader.Read()) { }
                    affected=reader.RecordsAffected;reader.Dispose();reader=null;
                    results.Add(new(["column_count"],[[Cell.From(count)]]));rowCount++;bytes+=Cell.From(count).Bytes;
                    if(rowCount>scenario.MaxRows || bytes>scenario.MaxResultBytes) throw new InvalidDataException("Result budget exceeded");
                }
                else
                {
                    reader=command.ExecuteReader();
                    do
                    {
                        var columns=Enumerable.Range(0,reader.FieldCount).Select(reader.GetName).ToArray();var rows=new List<Cell[]>();
                        phase="read";
                        while(reader.Read())
                        {
                            var row=Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray();
                            bytes+=row.Sum(c=>c.Bytes);rowCount++;
                            if(rowCount>scenario.MaxRows || bytes>scenario.MaxResultBytes) throw new InvalidDataException("Result budget exceeded");
                            rows.Add(row);
                        }
                        if(columns.Length>0) results.Add(new(columns,rows.ToArray()));
                        phase="next-result";
                    }while(reader.NextResult());
                    affected=reader.RecordsAffected;phase="dispose";reader.Dispose();reader=null;
                }
            }
            catch(DbException e) { error=Error(e,phase); }
            finally { reader?.Dispose(); }
            bool? transaction=step.ProbeTransaction ? InTransaction(connection) : null;
            output.Add(new(results.ToArray(),affected,error,Counters(connection),transaction,connection.State.ToString()));
            CheckFiles(folder,scenario);
            }
            finally { if (stepTimes is not null) stepTimes[stepIndex] = Stopwatch.GetElapsedTime(started).TotalMilliseconds; }
        }
        return output.ToArray();
        }
        finally { DisposeOwned(new IDisposable[] { statements }.Concat(blobs.Values.Select(b=>b.Stream)).Concat(connections.Values)); }
    }
    public static SqlError Error(DbException error,string phase) => error switch
    {
        SqliteException e=>new(phase,e.SqliteErrorCode,e.SqliteExtendedErrorCode,e.Message),
        Native::Microsoft.Data.Sqlite.SqliteException e=>new(phase,e.SqliteErrorCode,e.SqliteExtendedErrorCode,e.Message),
        _=>throw new InvalidDataException("Unknown provider error",error)
    };
    private static Cell[] Counters(DbConnection connection)
    {
        // Read-only test adapters: observation must not execute a competing
        // statement or acquire/release a snapshot underneath a suspended reader.
        if (connection is SqliteConnection p) return [Cell.From(p.Session.Changes), Cell.From(p.Session.TotalChanges), Cell.From(p.Session.LastInsertRowId)];
        var handle = ((ReferenceConnection)connection).Handle;
        return [Cell.From((long)SQLitePCL.raw.sqlite3_changes(handle)), Cell.From((long)SQLitePCL.raw.sqlite3_total_changes(handle)), Cell.From(SQLitePCL.raw.sqlite3_last_insert_rowid(handle))];
    }
    private static bool InTransaction(DbConnection connection)
    {
        return connection is SqliteConnection p ? !p.Session.AutoCommit : SQLitePCL.raw.sqlite3_get_autocommit(((ReferenceConnection)connection).Handle) == 0;
    }
    public static void Register(DbConnection connection,string name,bool remove)
    {
        if (name == "int2hex")
        {
            Func<long, string>? format = remove ? null : n => n.ToString("X2", CultureInfo.InvariantCulture);
            if (connection is SqliteConnection hex) hex.CreateFunction(name, format); else ((ReferenceConnection)connection).CreateFunction(name, format);
            return;
        }
        if (name == "eval")
        {
            string? Eval(string sql, string separator)
            {
                using var command = connection.CreateCommand(); command.CommandText = sql;
                using var reader = command.ExecuteReader(); var values = new List<string>(); long bytes = 0;
                do { while (reader.Read()) for (int i = 0; i < reader.FieldCount; i++)
                {
                    string value = reader.IsDBNull(i) ? "" : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!;
                    bytes += Encoding.UTF8.GetByteCount(value) + separator.Length;
                    if (values.Count >= 10000 || bytes > 1024 * 1024) throw new InvalidDataException("Nested eval result budget exceeded");
                    values.Add(value);
                } } while (reader.NextResult());
                return values.Count == 0 ? null : string.Join(separator, values);
            }
            Func<string,string?>? one = remove ? null : sql => Eval(sql, " ");
            Func<string,string,string?>? two = remove ? null : Eval;
            if (connection is SqliteConnection eval) { eval.CreateFunction("eval", one); eval.CreateFunction("eval", two); }
            else { ((ReferenceConnection)connection).CreateFunction("eval", one); ((ReferenceConnection)connection).CreateFunction("eval", two); }
            return;
        }
        if (name == "fixture-randomblob")
        {
            var random=new Random(1234);
            Func<long,byte[]>? generate=remove?null:n=> { if(n<1 || n>1024*1024)throw new InvalidDataException("Fixture blob size");var data=new byte[n];random.NextBytes(data);return data; };
            if(connection is SqliteConnection randomConnection)randomConnection.CreateFunction("randomblob",generate);else ((ReferenceConnection)connection).CreateFunction("randomblob",generate);
            return;
        }
        if (name is "int2str" or "external")
        {
            Func<long,string>? callback=remove?null:n=> name=="external" ? n.ToString(CultureInfo.InvariantCulture) : string.Concat(Enumerable.Repeat(n.ToString(CultureInfo.InvariantCulture)+".",450))[..900];
            if(connection is SqliteConnection fixtureConnection)fixtureConnection.CreateFunction(name,callback);else ((ReferenceConnection)connection).CreateFunction(name,callback);
            return;
        }
        if (name is "mysort" or "mysort2" or "c1-reverse" or "c1-forward" or "c2-reverse-nocase")
        {
            string collationName=name is "mysort" or "mysort2" ? name : name.StartsWith("c1-",StringComparison.Ordinal)?"c1":"c2";
            Comparison<string>? compare=remove?null:(a,b)=>name switch { "c1-forward" or "mysort" or "mysort2"=>string.CompareOrdinal(a,b), "c1-reverse"=>string.CompareOrdinal(b,a), _=>string.CompareOrdinal(b.ToLowerInvariant(),a.ToLowerInvariant()) };
            if(connection is SqliteConnection storageConnection)storageConnection.CreateCollation(collationName,compare);else ((ReferenceConnection)connection).CreateCollation(collationName,compare);
            return;
        }
        if (name == "join-keywords")
        {
            foreach (string keyword in new[] { "cross", "full", "inner", "left", "natural", "outer", "right" })
            {
                Func<long,long,long,long,long,long,long,string>? join = remove ? null : (a,b,c,d,e,f,g) => keyword + "-" + string.Join("-",new[]{a,b,c,d,e,f,g}.Select(v=>v.ToString(CultureInfo.InvariantCulture)));
                if (connection is SqliteConnection keywordConnection) keywordConnection.CreateFunction(keyword,join);
                else ((ReferenceConnection)connection).CreateFunction(keyword,join);
            }
            return;
        }
        if (name == "percent-error")
        {
            Func<object?,object?,object?,object?>? fail = remove ? null : (_,_,_) => throw new InvalidOperationException("Error %d with %s percents %p");
            if (connection is SqliteConnection errorConnection) errorConnection.CreateFunction("testfunc1",fail);
            else ((ReferenceConnection)connection).CreateFunction("testfunc1",fail);
            return;
        }
        long calls = 0;
        Func<object?,object?>? scalar=remove?null:name switch
        {
            "identity"=>v=>v,
            "throw"=>_=>throw new InvalidOperationException("parity callback error"),
            "alternating"=>_=>++calls % 2,
            "window"=>v=>"window: {"+v+"}",
            _=>null
        };
        Comparison<string>? collation=remove?null:name == "backwards" ?
            (a,b)=>string.CompareOrdinal(string.Concat(a.EnumerateRunes().Reverse()),string.Concat(b.EnumerateRunes().Reverse())) : (a,b)=>string.CompareOrdinal(b,a);
        string functionName = name == "alternating" ? "nondeter" : name == "window" ? "window" : "parity_"+name;
        if(connection is SqliteConnection p)
        {
            if(name is "backwards" or "window") { p.CreateCollation(name,collation); if(name=="window")p.CreateFunction(functionName,scalar); }
            else if(name=="reverse")p.CreateCollation("parity_reverse",collation);
            else if(name=="sum")p.CreateAggregate<long,long>("parity_sum",0,remove?null:(s,v)=>s+v);
            else p.CreateFunction(functionName,scalar);
        }
        else if(connection is ReferenceConnection n)
        {
            if(name is "backwards" or "window") { n.CreateCollation(name,collation); if(name=="window")n.CreateFunction(functionName,scalar); }
            else if(name=="reverse")n.CreateCollation("parity_reverse",collation);
            else if(name=="sum")n.CreateAggregate<long,long>("parity_sum",0,remove?null:(s,v)=>s+v);
            else n.CreateFunction(functionName,scalar);
        }
    }
}
