using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Sql;
using PumaDB.Values;

namespace PumaDB.SqliteParity;

// Test-only transport for the original Tcl assertions. SQL is prepared and
// stepped exclusively by PumaDB; Tcl remains responsible for its own control
// flow, generated parameters and original expected values.
internal sealed partial class TclWorker : IDisposable
{
    private static SqlValue TclValue(Cell cell) => cell.Type switch
    {
        "text-utf8" => SqlValue.FromText(Convert.FromHexString(cell.Value)),
        "fts-bigpl-text-file" => LargePostingText(cell.Value),
        _ => ManagedConnection.Value(cell.ToValue())
    };
    private static SqlValue LargePostingText(string receipt)
    {
        string[] parts = receipt.Split(':');
        if (parts.Length != 3 || parts[0] != "m19-fts-bigpl-input.dat" || parts[1] != "300000000" ||
            new FileInfo(parts[0]).Length != 300_000_000)
            throw new InvalidDataException("Unreviewed large FTS binding");
        byte[] bytes = File.ReadAllBytes(parts[0]);
        if (!Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(bytes)).Equals(parts[2], StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Large FTS binding hash mismatch");
        return SqlValue.FromText(bytes);
    }
    private static Cell TclCell(Statement statement,int column)
        =>statement.GetColumnType(column)==ColumnType.Text
            ?new("text-utf8",Convert.ToHexString(statement.GetTextUtf8(column)))
            :Cell.From(ManagedConnection.Object(statement.CopyValue(column)));
    private sealed record TclRowSet(string[] Columns, Cell[][] Rows, bool Explain, bool Observed = true);
    private readonly Dictionary<string, Database> _databases = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, string, int), CallbackRegistration> _callbacks = [];
    private readonly Dictionary<(string, string), CallbackRegistration> _collations = [];
    private readonly Dictionary<Database, long[]> _statementStatus = [];
    private readonly string _root;
    private readonly JsonSerializerOptions _json = new() { PropertyNameCaseInsensitive = true };
    private readonly double _seconds = double.Parse(Environment.GetEnvironmentVariable("M19_SQL_SECONDS") ?? "10", CultureInfo.InvariantCulture);
    private readonly long _resultBytes = long.Parse(Environment.GetEnvironmentVariable("M19_RESULT_MB") ?? "64", CultureInfo.InvariantCulture) * 1024 * 1024;
    private readonly long _resultRows = long.Parse(Environment.GetEnvironmentVariable("M19_RESULT_ROWS") ?? "1000000", CultureInfo.InvariantCulture);
    private readonly Dictionary<Database, long> _deadlines = [];
    private readonly Dictionary<Database, (int Interval, string Script)> _progressHooks = [];
    private long _sortCount;
    private long _currentTime;
    private int _localTimeFault;
    private bool _coveringScanDefault = true, _fixtureShutdown;
    private long _sortFixtureBudget = new DatabaseOptions().QueryMemoryBytes;
    private TclRowidEntropy? _rowidEntropy;
    private TclIoReadTracker? _ioReadTracker;
    private readonly bool _campaign = Environment.GetEnvironmentVariable("M19_CAMPAIGN_CHILD") is "soak" or "mallocAll";
    private readonly Dictionary<IVfs, TclIoReadTracker> _campaignTrackers = new(ReferenceEqualityComparer.Instance);
    private IVfs? CampaignVfs(IVfs? inner = null)
    {
        if (!_campaign) return inner;
        inner ??= PlatformVfs.Default;
        if (!_campaignTrackers.TryGetValue(inner, out var tracker))
            _campaignTrackers.Add(inner, tracker = new TclIoReadTracker(inner));
        return tracker;
    }
    private string? _checkpointScript;
    private PumaDB.Platform.MemoryVfs? _sharedMemoryFixture;
    private SharedScheduleVfs? _sharedScheduleVfs;
    private readonly Dictionary<Database,uint> _imposterRoots = [];

    private TclWorker(string root)
    {
        _root = Path.GetFullPath(root);
        Directory.CreateDirectory(_root);
        Directory.SetCurrentDirectory(_root);
    }

    internal static void Run(string root)
    {
        // runner.tcl sends UTF-8 JSON through a redirected pipe. Windows'
        // console code page must not reinterpret unescaped Unicode options.
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        using var worker = new TclWorker(root);
        Console.WriteLine("ready");
        while (Console.ReadLine() is { } line) worker.Dispatch(line);
    }

    private void Send(object result)
    {
        Console.WriteLine(JsonSerializer.Serialize(result));
        Console.Out.Flush();
    }

    private void Dispatch(string line)
    {
        try
        {
            if (line.Length > 16 * 1024 * 1024) throw new InvalidDataException("Tcl request exceeds its budget");
            using var request = JsonDocument.Parse(line);
            var r = request.RootElement;
            string operation = r.GetProperty("op").GetString()!;
            string name = r.GetProperty("db").GetString()!;
            switch (operation)
            {
                case "array-fixture": ArrayFixture(r, name); break;
                case "backup-fixture": BackupFixture(r); break;
                case "prefix-fixture": RegisterPrefixFixture(name); break;
                case "rtree-fixture": RegisterRtreeFixture(name, r); break;
                case "rtree-log":
                    string logScript=r.GetProperty("script").GetString()!;
                    var logCode=EngineInfo.Configure(new EngineConfiguration{Log=logScript.Length==0?null:(code,message)=>
                        Callback(new{kind="function",callback=logScript,args=new[]{Cell.From((long)code),Cell.From(message)}})});
                    Send(new{kind="result",code=(int)logCode});
                    break;
                case "conversion-fixture": RegisterConversionFixture(name); break;
                case "fts4-language-fixture": RegisterFts4TestTokenizer(name); break;
                case "fts4-tokenizer-test-fixture": RegisterFts4TokenizerTest(name); break;
                case "fts4-tokenizer-alias": RegisterFts4TokenizerAlias(name,r); break;
                case "fts-origintext-fixture": RegisterFtsOriginText(name); break;
                case "fts-debug-fixture": RegisterFtsDebug(name); break;
                case "fts4-expression-fixture": RegisterFts4Expression(name); break;
                case "fts-fault-control": FtsFaultControl(r); break;
                case "storage-vfs": StorageVfsControl(r); break;
                case "storage-nomem-function":
                    _callbacks[(name, "m19_storage_nomem", 1)] = _databases[name].RegisterScalar(
                        "m19_storage_nomem", 1, (_, _) => throw new EngineException(ResultCode.NoMemory, "out of memory"));
                    Send(new { kind = "result", code = 0 });
                    break;
                case "storage-mmap-observation": MmapObservation(r); break;
                case "storage-shm-lock": StorageShmLock(r); break;
                case "storage-sync-count": StorageSyncCount(r); break;
                case "storage-thread": StorageThreadCommand(r); break;
                case "storage-chunksize": ConfigureChunkFixture(r); break;
                case "storage-sizehint": ApplyChunkSizeHint(r); break;
                case "storage-native-syscall": NativeSyscallControl(r); break;
                case "storage-system-fault": SystemFaultControl(r); break;
                case "storage-system-boundary": SystemBoundaryProbe(r); break;
                case "storage-open-file-count":
                    if (_ioReadTracker is null) throw new InvalidOperationException("File-count fixture was not installed before open");
                    Send(new { kind = "result", code = 0, value = _ioReadTracker.OpenFileCount });
                    break;
                case "campaign-status":
                    if (!_campaign) throw new InvalidOperationException("Campaign observation was not enabled before open");
                    Send(new { kind = "result", code = 0, files = _campaignTrackers.Values.Sum(v => v.OpenFileCount),
                        openedFiles = _campaignTrackers.Values.Sum(v => v.TotalOpenCount),
                        connections = _databases.Count, statements = _statements.Count, blobs = _blobs.Count,
                        backups = _backups.Count, btrees = _btrees.Count });
                    break;
                case "power-loss": PowerLossControl(r); break;
                case "storage-device": StorageDeviceControl(r); break;
                case "fts-corruption-prng":
                    ResetFtsCorruptionPrng(name);
                    break;
                case "fts-extra-schema-checks":
                    _skipExtraSchemaChecks=!r.GetProperty("enabled").GetBoolean();
                    foreach(var database in _databases.Values)database.TestSkipExtraSchemaChecks=_skipExtraSchemaChecks;
                    Send(new{kind="result",code=0});
                    break;
                case "fts-image-pending-byte":
                    uint pendingByte=r.GetProperty("value").GetUInt32();
                    if(pendingByte is not (0x1000000 or DatabaseConstants.PendingByte))throw new InvalidDataException("Unreviewed FTS reserved-page location");
                    uint oldPendingByte=_ftsPendingByte;_ftsPendingByte=pendingByte;
                    Send(new {kind="result",code=0,value=oldPendingByte});
                    break;
                case "fts-tokenize-table":
                    _databases[name].RegisterModule("fts5tokenize", new FtsTokenizeModule(_databases[name]));
                    Send(new { kind = "result", code = 0 });
                    break;
                case "fts-drop-corrupt": DropCorruptFtsTable(name,r); break;
                case "fts-matchinfo-fixture": RegisterFtsMatchinfo(name); break;
                case "fts-rank-fixture": RegisterFtsRank(name); break;
                case "fts-string-fixture": RegisterFtsCountedString(name); break;
                case "fts-test-config":
                    _databases[name].TestFtsConfiguration=true;
                    _databases[name].RegisterModule("fts4term",new Fts4TermModule());
                    RegisterTestMd5Sum(name);
                    break;
                case "drop-modules":
                    _databases[name].DropModules(r.GetProperty("keep").EnumerateArray().Select(value=>value.GetString()!));
                    Send(new { kind="result",code=0 });
                    break;
                case "fts-tokenize": FtsTokenizeFixture(name,r); break;
                case "fts-function": RegisterTclFtsFunction(name,r); break;
                case "fts-api": TclFtsApi(r); break;
                case "fts-tokenizer": RegisterTclFtsTokenizer(name,r); break;
                case "fts-token": TclFtsEmit(r); break;
                case "fts-locale": TclFtsLocale(); break;
                case "fts-varint": FtsVarintFixture(r); break;
                case "storage-varint": StorageVarintFixture(r); break;
                case "storage-randstr": RegisterStorageRandomString(r); break;
                case "storage-error-aggregate": RegisterStorageErrorAggregate(r); break;
                case "storage-pending-byte": StoragePendingByte(r); break;
                case "temp-storage-observation":
                    if (_ioReadTracker is null || !_databases[name].GetDatabases().Any(d => d.Schema == "temp"))
                        throw new InvalidDataException("TEMP storage observation requires an open, VFS-tracked TEMP schema");
                    Send(new {kind="result",code=0,value=_ioReadTracker.HasTemporaryFile?0:1});
                    break;
                case "file-data-version":
                    var dataVersion = _databases[name].ControlFile(FileControl.DataVersion, schema: r.GetProperty("schema").GetString()!);
                    Send(new { kind = "result", code = (int)dataVersion.Code, value = dataVersion.Value });
                    break;
                case "file-external-reader":
                    var externalReader = _databases[name].ControlFile(FileControl.ExternalReader, schema: r.GetProperty("schema").GetString()!);
                    Send(new { kind = "result", code = (int)externalReader.Code, value = externalReader.Value });
                    break;
                case "file-reserve-bytes":
                    var reserveResult = _databases[name].ControlFile(FileControl.ReservedBytes, r.GetProperty("value").GetInt64());
                    Send(new { kind = "result", code = (int)reserveResult.Code, value = reserveResult.Value });
                    break;
                case "cache-bytes":
                    Send(new { kind = "result", code = 0, value = _databases[name].GetStatus(DatabaseStatus.CacheBytes).Current,
                        pageSize = _databases[name].GetDatabases().Single(d => d.Schema == "main").PageSize });
                    break;
                case "blob-negative-span":
                    byte[] ownedBuffer = Convert.FromHexString(r.GetProperty("hex").GetString()!);
                    try
                    {
                        _ = ownedBuffer.AsSpan(0, r.GetProperty("count").GetInt32());
                        throw new InvalidDataException("Negative span extent was accepted");
                    }
                    catch (ArgumentOutOfRangeException error)
                    {
                        Send(new { kind = "result", code = 0, exception = error.GetType().Name });
                    }
                    break;
                case "io-read-count":
                    if(_ioReadTracker is null)throw new InvalidDataException("I/O observation fixture is not selected");
                    long readBytes=_ioReadTracker.ReadBytes;
                    if(r.GetProperty("reset").GetBoolean())_ioReadTracker.ReadBytes=0;
                    Send(new {kind="result",code=0,value=readBytes});
                    break;
                case "io-count":
                    if(_ioReadTracker is null)throw new InvalidDataException("I/O observation fixture is not selected");
                    long reads = _ioReadTracker.ReadBytes, writes = _ioReadTracker.WriteBytes;
                    if(r.GetProperty("reset").GetBoolean())_ioReadTracker.ReadBytes=_ioReadTracker.WriteBytes=0;
                    Send(new {kind="result",code=0,readBytes=reads,writeBytes=writes});
                    break;
                case "translate-fixture": TranslateFixture(r); break;
                case "utf-selftest": UtfSelfTest(); break;
                case "ieee-fixture": RegisterIeeeFixture(name); break;
                case "encoded-collation-fixture": RegisterEncodedCollation(name, r.GetProperty("encoding").GetString()!); break;
                case "alignment-collation-fixture": RegisterAlignmentCollations(name); break;
                case "function-v2-fixture": RegisterFunctionV2Fixture(name,r); break;
                case "hook": ConfigureHook(name, r); break;
                case "wal-checkpoint":
                    var checkpoint = _databases[name].TryCheckpoint(
                        (PumaDB.Storage.CheckpointMode)r.GetProperty("mode").GetInt32(),
                        r.GetProperty("schema").GetString());
                    Send(new { kind = "result", code = 0, result = (int)checkpoint.Code,
                        log = checkpoint.LogFrames, checkpointed = checkpoint.CheckpointedFrames,
                        error = _databases[name].LastError?.Message ?? "not an error" });
                    break;
                case "wal-autocheckpoint":
                    _databases[name].SetAutoCheckpoint(r.GetProperty("pages").GetInt32());
                    Send(new { kind = "result", code = 0 });
                    break;
                case "persist-wal":
                    int persistent = r.GetProperty("value").GetInt32();
                    var persistResult = _databases[name].ControlFile(FileControl.PersistentWal, persistent < 0 ? null : persistent);
                    var currentPersistence = _databases[name].ControlFile(FileControl.PersistentWal);
                    Send(new { kind = "result", code = 0, result = (int)persistResult.Code, value = currentPersistence.Value });
                    break;
                case "storage-autovacuum-hook":
                    var autoVacuumKey = (name, "autovacuum", 0);
                    if (_callbacks.Remove(autoVacuumKey, out var previousVacuum)) previousVacuum.Dispose();
                    string autoVacuumScript = r.GetProperty("script").GetString()!;
                    if (autoVacuumScript.Length != 0)
                        _callbacks[autoVacuumKey] = _databases[name].SetAutoVacuumHandler(request =>
                        {
                            var answer = Callback(new { kind = "function", callback = autoVacuumScript,
                                args = new[] { Cell.From(request.Schema), Cell.From((long)request.DatabasePages),
                                    Cell.From((long)request.FreePages), Cell.From((long)request.PageSize) } });
                            TclQueryModule.Check(answer);
                            return checked((uint)TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!).ToInteger());
                        });
                    Send(new { kind = "result", code = 0 });
                    break;
                case "storage-checkpoint-observer":
                    _checkpointScript = r.GetProperty("script").GetString();
                    Send(new { kind = "result", code = 0 });
                    break;
                case "storage-write-observer":
                    _ioReadTracker ??= new(PumaDB.Platform.PlatformVfs.Default);
                    string writeScript = r.GetProperty("script").GetString()!;
                    _ioReadTracker.Written = writeScript.Length == 0 ? null : (path, offset, amount) =>
                    {
                        var answer = Callback(new { kind = "function", callback = writeScript,
                            args = new[] { Cell.From("xWrite"), Cell.From(path), Cell.From("main"), Cell.From(offset), Cell.From((long)amount) } });
                        if (answer.TryGetProperty("error", out var error)) throw new InvalidDataException(error.GetString());
                    };
                    Send(new { kind = "result", code = 0 });
                    break;
                case "storage-map-quantum":
                    int quantum = r.GetProperty("bytes").GetInt32();
                    if (_databases.Count != 0 || quantum is not (0 or 65536))
                        throw new InvalidDataException("Mapping quantum must be configured before opening the storage fixture");
                    _ioReadTracker ??= new(PumaDB.Platform.PlatformVfs.Default);
                    _ioReadTracker.SharedMemoryQuantum = quantum;
                    Send(new { kind = "result", code = 0 });
                    break;
                case "timeout":
                    _databases[name].SetBusyTimeout(r.GetProperty("milliseconds").GetInt32());
                    Send(new { kind = "result", code = 0 });
                    break;
                case "randomjson-fixture":
                    RegisterRandomJson(name);
                    break;
                case "format-fixture":
                    FormatFixture(r);
                    break;
                case "sort4-compare":
                    Sort4Compare(name, r);
                    break;
                case "sort-fixture-budget":
                    if (_databases.Count != 0 || !_fixtureShutdown || r.GetProperty("bytes").GetInt64() != 10240)
                        throw new InvalidDataException("Sort fixture configuration requires a closed, shut-down fixture");
                    _sortFixtureBudget = 10240;
                    Send(new { kind = "result", code = 0 });
                    break;
                case "soft-buffer-limit":
                    long softBytes = r.GetProperty("bytes").GetInt64();
                    if (softBytes is < -1 or > 67108864) throw new InvalidDataException("Unreviewed soft buffer limit");
                    Send(new { kind = "result", code = 0, value = EngineInfo.SetSoftBufferLimit(softBytes) });
                    break;
                case "error-string":
                    Send(new { kind = "result", code = 0, value = EngineInfo.ErrorString((ResultCode)r.GetProperty("number").GetInt32()) });
                    break;
                case "sleep":
                    int milliseconds = r.GetProperty("milliseconds").GetInt32();
                    if (milliseconds is not (80 or 100 or -100)) throw new InvalidDataException("Unreviewed sleep duration");
                    Send(new { kind = "result", code = 0, value = SqliteUtilities.Sleep(milliseconds) });
                    break;
                case "imposter-root":
                    Database imposterDb=_databases[name];
                    uint imposterRoot=r.GetProperty("root").GetUInt32();
                    imposterDb.Main.EnsureLoaded();
                    if (r.TryGetProperty("reset", out var resetImposters) && resetImposters.GetBoolean())
                    {
                        if (imposterRoot != 0) throw new InvalidDataException("Invalid imposter reset");
                        imposterDb.Main.Invalidate();
                        imposterDb.Main.EnsureLoaded();
                    }
                    if(imposterRoot==0)_imposterRoots.Remove(imposterDb);
                    else
                    {
                        if(!imposterDb.Main.Catalog.Indexes.Values.Any(i=>i.RootPage==imposterRoot) &&
                            !imposterDb.Main.Catalog.Tables.Values.Any(t=>t.RootPage==imposterRoot))
                            throw new InvalidDataException("Imposter fixture must alias an existing B-tree root");
                        _imposterRoots[imposterDb]=imposterRoot;
                    }
                    Send(new {kind="result",code=0});
                    break;
                case "rowid-prng":
                    if (_rowidEntropy is null) throw new InvalidDataException("Rowid entropy fixture is not selected");
                    string entropyAction = r.GetProperty("action").GetString()!;
                    if (entropyAction == "save") _rowidEntropy.Save();
                    else if (entropyAction == "restore") _rowidEntropy.Restore();
                    else throw new InvalidDataException("Unmapped rowid entropy operation");
                    Send(new { kind = "result", code = 0 });
                    break;
                case "alter-file-fixture":
                    AlterFileFixture(r);
                    break;
                case "btree-open": case "btree-begin": case "btree-cursor":
                case "btree-first": case "btree-next": case "btree-payload":
                case "btree-close-cursor": case "btree-close":
                    BtreeFixture(r, operation);
                    break;
                case "engine-lifecycle":
                    string lifecycle = r.GetProperty("action").GetString()!;
                    ResultCode lifecycleCode;
                    if (lifecycle == "initialize") { EngineInfo.Initialize(); lifecycleCode = ResultCode.Ok; }
                    else if (lifecycle == "shutdown") lifecycleCode = EngineInfo.Shutdown();
                    else throw new InvalidDataException("Unmapped engine lifecycle operation");
                    _fixtureShutdown = lifecycle == "shutdown" && lifecycleCode == ResultCode.Ok;
                    Send(new {kind="result",code=0,value=(int)lifecycleCode});
                    break;
                case "covering-scan-default":
                    if (_databases.Count != 0 || !_fixtureShutdown)
                        throw new InvalidDataException("Covering-scan configuration requires a closed, shut-down fixture");
                    _coveringScanDefault = r.GetProperty("enabled").GetBoolean();
                    Send(new {kind="result",code=0,value=(int)ResultCode.Ok});
                    break;
                case "sort-count":
                    if(r.TryGetProperty("value",out var sortValue))_sortCount=sortValue.GetInt64();
                    Send(new {kind="result",code=0,value=_sortCount});
                    break;
                case "clock":
                    if(r.TryGetProperty("value",out var clockValue))_currentTime=clockValue.GetInt64();
                    Send(new{kind="result",code=0,value=_currentTime});
                    break;
                case "localtime-fixture":
                    _localTimeFault = r.GetProperty("mode").GetInt32();
                    if (_localTimeFault is < 0 or > 2) throw new InvalidDataException("Unmapped localtime fault mode");
                    foreach (var connection in _databases.Values) connection.TestLocalTime = _localTimeFault == 0 ? null : FixtureLocalTime;
                    Send(new { kind = "result", code = 0 });
                    break;
                case "shared-memory-reset":
                    _sharedScheduleVfs = new();
                    _ioReadTracker = new(_sharedScheduleVfs);
                    Send(new { kind = "result", code = 0 });
                    break;
                case "open":
                    Close(name);
                    string path = r.GetProperty("path").GetString()!;
                    bool uri = r.TryGetProperty("uri", out var uriOption) && uriOption.GetBoolean();
                    bool sharedMemory = r.TryGetProperty("sharedMemory", out var memoryFixture) && memoryFixture.GetBoolean();
                    if (sharedMemory && _sharedScheduleVfs is not null)
                    {
                        if (!uri || path is not ("file:m19-shared-anonymous?mode=memory&cache=shared" or
                            "file:test.db?mode=memory&cache=shared" or "file:test1.db?mode=memory&cache=shared" or
                            "file:test2.db?mode=memory&cache=shared"))
                            throw new InvalidDataException("Unreviewed owned memory-image name");
                        path = "m19-shared-image-" + path[5..path.IndexOf('?')];
                        uri = false;
                    }
                    else if (sharedMemory)
                    {
                        if (!uri || path is not ("file:/test.db?vfs=memdb" or "file:\\test.db?vfs=memdb" or "file:test.db?mode=memory&cache=shared" or "file:one?mode=memory&cache=shared"))
                            throw new InvalidDataException("Unreviewed shared-memory fixture filename");
                        // Native memdb VFS and managed MemoryVfs are different
                        // public mechanisms. Keep two live owners of the same
                        // memory image; no on-disk file or native URI registry.
                        if (name == "db" || path == "file:test.db?mode=memory&cache=shared" && name == "db1") _sharedMemoryFixture = new();
                        if (_sharedMemoryFixture is null) throw new InvalidDataException("Missing memory owner");
                        path = "shared-memory-fixture.db";
                        uri = false;
                    }
                    string decoded = uri ? new SqliteFilename(path).Database : path;
                    if (decoded is not ("" or ":memory:"))
                    {
                        string absolute = OpenFixturePath(decoded);
                        if (!absolute.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                            throw new InvalidDataException("Database path escapes the owned fixture");
                        // Preserve URI parameters/escaping for the real API.
                        // The worker's current directory is the owned root.
                        if (!uri) path = absolute;
                    }
                    bool rowidEntropy = r.TryGetProperty("rowidEntropy", out var entropyFixture) && entropyFixture.GetBoolean();
                    bool observeIo = r.TryGetProperty("observeIo",out var observeFixture) && observeFixture.GetBoolean();
                    bool ftsFault = r.TryGetProperty("ftsFault",out var ftsFaultFixture) && ftsFaultFixture.GetBoolean();
                    bool powerLoss = r.TryGetProperty("powerLoss", out var crashFixture) && crashFixture.GetBoolean();
                    StorageFixtureVfs? storageVfs = r.TryGetProperty("storageVfs", out var storageFixture) && storageFixture.GetString() is { Length: > 0 } storageName
                        ? storageName == "devsym" ? _deviceStorageVfs ?? throw new InvalidDataException("Missing simulated device") : _storageVfs[storageName] : _defaultStorageVfs;
                    bool readOnlyShm = r.TryGetProperty("readOnlyShm", out var shmFixture) && shmFixture.GetBoolean();
                    IVfs? fixtureVfs = sharedMemory && ftsFault ? new FtsFaultVfs(_sharedMemoryFixture!, _ftsFaultVfs ??= new(PlatformVfs.Default)) : storageVfs is not null ? storageVfs : ftsFault ? _ftsFaultVfs ??= new(rowidEntropy ? _rowidEntropy ??= new(PumaDB.Platform.PlatformVfs.Default) : PumaDB.Platform.PlatformVfs.Default) : sharedMemory ? _sharedMemoryFixture : rowidEntropy ? _rowidEntropy ??= new(PumaDB.Platform.PlatformVfs.Default) : observeIo ? _ioReadTracker ??= new(PumaDB.Platform.PlatformVfs.Default) : null;
                    if (_sharedScheduleVfs is not null) fixtureVfs = _ioReadTracker;
                    if (r.TryGetProperty("observeMmap", out var mmapFixture) && mmapFixture.GetBoolean())
                    {
                        if (fixtureVfs is not null) throw new InvalidDataException("Mmap fixture cannot replace another VFS");
                        fixtureVfs = MmapTracker(name);
                    }
                    if (r.TryGetProperty("chunkFixture", out var chunkFixture) && chunkFixture.GetBoolean())
                    {
                        if (fixtureVfs is not null) throw new InvalidDataException("Chunk fixture cannot replace another VFS");
                        fixtureVfs = ChunkTracker(name);
                    }
                    if (readOnlyShm) fixtureVfs = new TclReadOnlyShmVfs(fixtureVfs ?? PlatformVfs.Default);
                    if (powerLoss) fixtureVfs = _powerLossVfs ?? throw new InvalidDataException("Missing crash VFS");
                    fixtureVfs = CampaignVfs(fixtureVfs);
                    var opened = Database.TryOpen(path, new DatabaseOptions { ForeignKeys = false, RecursiveTriggers = false, Uri = uri,
                        QueryMemoryBytes = r.TryGetProperty("queryMemoryBytes", out var queryBudget) && queryBudget.GetInt64() > 0
                            ? queryBudget.GetInt64() : _sortFixtureBudget,
                        Vfs = fixtureVfs,
                        // main.mk builds testfixture with a 1 KiB default.
                        // Match its physical fixture profile; the production
                        // library and performance harness retain 4 KiB.
                        Storage=new DatabaseOptions().Storage with {ReadOnly=r.TryGetProperty("readonly",out var readonlyOption) && readonlyOption.GetBoolean(),
                            PowerSafeOverwrite=SchedulePowerSafeOverwrite,
                            NoFollowLinks=r.TryGetProperty("nofollow",out var nofollowOption) && nofollowOption.GetBoolean(),
                            Create=!r.TryGetProperty("create",out var createOption) || createOption.GetBoolean(),
                            Durability=Environment.GetEnvironmentVariable("M19_SCHEDULE_DURABILITY") is "Full"
                            ? PumaDB.Storage.Durability.Full : PumaDB.Storage.Durability.Normal,
                            PageSize=r.TryGetProperty("pageSize", out var initialPageSize) ? initialPageSize.GetInt32() : 1024,
                            UndoMemoryBytes=r.TryGetProperty("undoMemoryBytes", out var undoBudget) && undoBudget.GetInt64() >= 0
                                ? undoBudget.GetInt64() : new DatabaseOptions().Storage.UndoMemoryBytes,
                            TestPendingByte = _storagePendingByte,
                            Observer = _checkpointScript is null && storageVfs is null ? null : point =>
                            {
                                if (point == "wal-recovery-header-partial") storageVfs?.RecoveryHeaderPartial(Path.GetFullPath(decoded, _root));
                                if (point != "checkpoint-header-read" || string.IsNullOrEmpty(_checkpointScript)) return;
                                var answer = Callback(new { kind = "function", callback = _checkpointScript,
                                    args = new[] { Cell.From(660L) } });
                                TclQueryModule.Check(answer);
                            }},
                        Clock=()=>_currentTime==0?DateTimeOffset.UtcNow:DateTimeOffset.FromUnixTimeSeconds(_currentTime) });
                    if (opened.Database is null)
                    {
                        Send(new { kind = "result", code = (int)opened.Code, error = opened.Error!.Value.Message,
                            nativeError = opened.Error.Value.NativeError });
                        break;
                    }
                    _databases.Add(name, opened.Database);
                    opened.Database.TestSkipExtraSchemaChecks=_skipExtraSchemaChecks;
                    if (ftsFault && !(r.TryGetProperty("rtreeFault",out var rtreeFault) && rtreeFault.GetBoolean()))
                        InstallFtsFaultTokenizers(opened.Database, r.GetProperty("ftsFive").GetBoolean());
                    InstallProgress(opened.Database);
                    _fixtureShutdown = false;
                    _databases[name].TestLocalTime = _localTimeFault == 0 ? null : FixtureLocalTime;
                    if (!_coveringScanDefault)
                        _databases[name].DisableTestOptimizations(Database.TestOptimizations.CoveringIndexScan);
                    // Logical SQL lanes use NORMAL explicitly. Storage-specific
                    // scripts and the FULL lane set their requested policy.
                    // Configure the pager directly: preparing a PRAGMA here
                    // would eagerly load malformed schema during sqlite3_open.
                    Send(new { kind = "result", code = 0 });
                    break;
                case "raw-open": RawOpen(name,r); break;
                case "raw-close": RawClose(name); break;
                case "deferred-close": DeferredClose(name); break;
                case "table-column-metadata": TableColumnMetadata(name, r); break;
                case "close":
                    Close(name);
                    Send(new { kind = "result", code = 0 });
                    break;
                case "rename":
                    string renamed=r.GetProperty("name").GetString()!;
                    if(renamed.Length==0)Close(name);
                    else
                    {
                        if(_databases.ContainsKey(renamed))throw new InvalidDataException("Database command already exists: "+renamed);
                        var connection=_databases[name];_databases.Remove(name);_databases.Add(renamed,connection);
                    }
                    Send(new{kind="result",code=0});
                    break;
                case "sql":
                    Execute(name, r);
                    break;
                case "prepare":
                    PrepareStatement(name, r);
                    break;
                case "complete16":
                    string completeSql = SqlValue.FromText(Convert.FromHexString(r.GetProperty("hex").GetString()!), NativeUtf16).GetText();
                    Send(new { kind = "result", code = 0, value = SqliteUtilities.Complete(completeSql) ? 1 : 0 });
                    break;
                case "extended-result-codes":
                    if (r.GetProperty("enable").GetBoolean()) _extendedResultCodes.Add(_databases[name]);
                    else _extendedResultCodes.Remove(_databases[name]);
                    Send(new { kind = "result", code = 0 });
                    break;
                case "trace":
                    ConfigureTrace(name, r);
                    break;
                case "statement":
                    StatementOperation(name, r);
                    break;
                case "bind-from-select":
                    BindFromSelect(name, r);
                    break;
                case "backup-file":
                    BackupFile(name, r);
                    break;
                case "image":
                    ImageOperation(name, r);
                    break;
                case "next-statement":
                    string previousHandle = r.GetProperty("previous").GetString()!;
                    var next = _databases[name].NextStatement(previousHandle is "" or "0" ? null : _statements[previousHandle]);
                    Send(new { kind = "result", code = 0, value = next is null ? "" : _statements.Single(s => ReferenceEquals(s.Value, next)).Key });
                    break;
                case "get":
                    if(_failedOpens.ContainsKey(name))
                    {
                        Send(new {kind="result",code=0,value=FailedOpenProperty(name,r.GetProperty("property").GetString()!)});
                        break;
                    }
                    Database db = _databases[name];
                    object value = r.GetProperty("property").GetString() switch
                    {
                        "changes" => db.Changes,
                        "total_changes" => db.TotalChanges,
                        "last_insert_rowid" => db.LastInsertRowId,
                        "autocommit" => db.AutoCommit ? 1L : 0L,
                        "errorcode" => (long)(db.LastError?.Code ?? ResultCode.Ok) & 255,
                        "extended_errorcode" => (long)(db.LastError?.Code ?? ResultCode.Ok),
                        "errmsg" => db.LastError?.Message ?? "not an error",
                        "error-offset" => db.LastError?.SqlByteOffset ?? -1,
                        "system-errno" => db.LastError?.NativeError ?? 0,
                        "transaction-state" => ReadTransactionState(db, r),
                        "database-readonly" => db.DatabaseReadOnly(r.GetProperty("schema").GetString()!),
                        _ => throw new InvalidDataException("Unsupported Tcl property")
                    };
                    Send(new { kind = "result", code = 0, value });
                    break;
                case "filename-parameters":
                    var filename = new SqliteFilename(r.GetProperty("path").GetString()!);
                    Send(new {kind="result",code=0,database=Path.GetFullPath(filename.Database),values=filename.Parameters.SelectMany(pair=>new[]{pair.Key,pair.Value}).ToArray()});
                    break;
                case "version":
                    Send(new { kind = "result", code = 0, value = EngineInfo.SqliteVersion, number = EngineInfo.SqliteVersionNumber });
                    break;
                case "file-control":
                    var controlResult = _databases[name].ControlFile((FileControl)r.GetProperty("control").GetInt32(),
                        schema: r.GetProperty("schema").GetString()!);
                    Send(new {kind="result",code=0,value=(int)controlResult.Code});
                    break;
                case "flush-cache":
                    ResultCode flushResult = _databases[name].FlushCache();
                    Send(new { kind = "result", code = (int)flushResult, error = _databases[name].LastError?.Message });
                    break;
                case "release-memory":
                    _databases[name].ReleaseMemory();
                    Send(new { kind = "result", code = 0 });
                    break;
                case "db-status":
                    if(r.GetProperty("property").GetString()!="DBSTATUS_DEFERRED_FKS")
                        throw new InvalidDataException("Unmapped database status counter");
                    var deferred=_databases[name].GetStatus(DatabaseStatus.DeferredForeignKeys,r.GetProperty("reset").GetBoolean());
                    // status.c defines the native high-water output as unused
                    // (zero) for this boolean. Current comes from actual FKs.
                    Send(new {kind="result",code=0,current=deferred.Current,high=0});
                    break;
                case "typed-status":
                    var typedStatus = _databases[name].GetStatus(Enum.Parse<DatabaseStatus>(r.GetProperty("status").GetString()!));
                    Send(new {kind="result",code=0,current=typedStatus.Current,high=typedStatus.HighWater,unit=typedStatus.Unit});
                    break;
                case "db-filename":
                    string schemaName=r.GetProperty("schema").GetString()!;
                    Send(new {kind="result",code=0,value=_databases[name].GetDatabases().FirstOrDefault(d=>PumaDB.Schema.SchemaNames.Equal(d.Schema,schemaName)).Filename??""});
                    break;
                case "blob-open": case "blob-close": case "blob-read": case "blob-write": case "blob-seek": case "blob-api":
                    BlobChannel(r, operation, name);
                    break;
                case "blob-resource-bounds":
                    var memory = EngineInfo.GetMemoryStatus();
                    var cache = _databases[name].GetStatus(DatabaseStatus.CacheBytes);
                    Send(new {kind="result",code=0,tracked=memory.TrackedBufferPeakBytes,cache=cache.Current});
                    break;
                case "collation-needed":
                    string needed=r.GetProperty("callback").GetString()!;
                    _databases[name].SetCollationNeeded(needed.Length==0?null:(_,collation)=>
                    {
                        var answer=Callback(new {kind="function",callback=needed,args=new[]{Cell.From(collation)}});
                        if(answer.TryGetProperty("error",out var error))throw new InvalidDataException(error.GetString());
                    });
                    Send(new {kind="result",code=0});
                    break;
                case "config":
                    Configure(_databases[name], r);
                    break;
                case "optimizer-control":
                    _databases[name].DisableTestOptimizations((Database.TestOptimizations)r.GetProperty("mask").GetUInt32() |
                        (_coveringScanDefault ? Database.TestOptimizations.None : Database.TestOptimizations.CoveringIndexScan));
                    Send(new {kind="result",code=0});
                    break;
                case "optimizer-supported-off":
                    _databases[name].DisableTestOptimizations(Database.TestOptimizations.Supported);
                    Send(new {kind="result",code=0,value=(uint)Database.TestOptimizations.Supported});
                    break;
                case "test-column-affinity":
                    _databases[name].TestColumnAffinity = true;
                    Send(new {kind="result",code=0});
                    break;
                case "limit":
                    int category=r.GetProperty("category").GetInt32();
                    try
                    {
                        int previous=_databases[name].Limits.Set((LimitCategory)category,r.GetProperty("value").GetInt32());
                        Send(new {kind="result",code=0,value=previous});
                    }
                    catch(ArgumentOutOfRangeException error) when(r.TryGetProperty("rangeProbe",out var rangeProbe) && rangeProbe.GetBoolean())
                    {
                        Send(new {kind="result",code=0,exception=error.GetType().Name,parameter=error.ParamName});
                    }
                    break;
                case "window-function":
                    RegisterTclWindow(name, r);
                    break;
                case "test-sumint":
                    RegisterTestSumInt(name, r.GetProperty("window").GetBoolean());
                    break;
                case "function":
                    Register(name, r);
                    break;
                case "test-count-aggregate":
                    RegisterTestCountAggregate(name);
                    break;
                case "fuzz-cache-pages":
                    Send(new { kind = "result", code = 0, value = _databases.Values.Sum(db => db.Schemas.Values.Sum(schema => schema.Pager.CachedBytes / schema.Pager.PageSize)) });
                    break;
                case "test-md5sum":
                    RegisterTestMd5Sum(name);
                    break;
                case "test-error":
                    foreach (int arity in new[] {1,2})
                        _callbacks[(name,"test_error",arity)] = _databases[name].RegisterScalar("test_error",arity,
                            (context,args) => context.SetError(args.Length==2?(ResultCode)(int)args[1].ToInteger():ResultCode.Error,args[0].GetText()));
                    Send(new {kind="result",code=0});
                    break;
                case "set-error":
                    _databases[name].SetError((ResultCode)r.GetProperty("errorCode").GetInt32(), r.GetProperty("message").GetString());
                    Send(new { kind = "result", code = 0, value = (int)ResultCode.Ok });
                    break;
                case "test-short-record":
                    var target=_databases[name];
                    uint recordRoot=r.GetProperty("root").GetUInt32();
                    long recordRowid=r.GetProperty("rowid").GetInt64();
                    if(target.GetTransactionState("main")!=TransactionState.Write || recordRowid is not (5 or 6) ||
                        !target.Main.Catalog.Tables.Values.Any(t=>t.RootPage==recordRoot && t.Name==(recordRowid==5?"x1":"x2")))
                        throw new InvalidDataException("Unreviewed short-record fixture");
                    target.Main.Tree.UpsertTable(recordRoot,recordRowid,[0]);
                    Send(new {kind="result",code=0});
                    break;
                case "extension-eval":
                    RegisterExtensionEval(name);
                    break;
                case "test-eval":
                    RegisterTestEval(name);
                    break;
                case "test-value-conversions":
                    RegisterTestValueConversions(name);
                    break;
                case "decimal-fixture":
                    RegisterDecimalFixture(name);
                    break;
                case "zeroblob-fixture":
                    _callbacks[(name,"test_zeroblob",1)] = _databases[name].RegisterScalar("test_zeroblob",1,
                        (context,args) => context.SetZeroBlob(Math.Max(0,unchecked((int)args[0].ToInteger()))), FunctionFlags.Deterministic);
                    Send(new {kind="result",code=0});
                    break;
                case "numeric-random-fixture":
                    RegisterNumericRandom(name, r.GetProperty("seed").GetUInt64());
                    break;
                case "test-function-boundaries":
                    RegisterFunctionBoundaryFixture(name);
                    break;
                case "test-result-function":
                    RegisterTestFunction(name, r.GetProperty("function").GetString()!);
                    break;
                case "test-subtypes":
                    RegisterTestSubtypes(name);
                    break;
                case "test-string-hex":
                    RegisterTestStringHex(name);
                    break;
                case "delete-registration":
                    string registrationName=r.GetProperty("name").GetString()!;
                    ResultCode registrationCode=ResultCode.Ok;
                    try
                    {
                        if(r.GetProperty("type").GetString()=="function")
                        {
                            var key=(name,registrationName,-1);
                            if(_callbacks.TryGetValue(key,out var registration)){registration.Dispose();_callbacks.Remove(key);}
                        }
                        else
                        {
                            var key=(name,registrationName);
                            if(_collations.TryGetValue(key,out var registration)){registration.Dispose();_collations.Remove(key);}
                        }
                    }
                    catch(EngineException error){registrationCode=error.Code;}
                    Send(new {kind="result",code=0,value=(int)registrationCode});
                    break;
                case "echo-module":
                    _databases[name].RegisterModule("echo",new SchemaEchoModule());
                    Send(new {kind="result",code=0});
                    break;
                case "echo-query-module":
                    _databases[name].RegisterModule("echo",new SchemaEchoModule(indexed:true));
                    Send(new {kind="result",code=0});
                    break;
                case "echo-complete-module":
                    _databases[name].RegisterModule("echo",new EchoFixtureModule(this,"echo"));
                    _databases[name].RegisterModule("echo_v2",new EchoFixtureModule(this,"echo_v2"));
                    Send(new {kind="result",code=0});
                    break;
                case "fts-content-fs-module":
                    _databases[name].RegisterModule("fs",new FtsContentFileModule());
                    Send(new {kind="result",code=0});
                    break;
                case "tcl-variable-module":
                    _databases[name].RegisterModule("tclvar",new TclVariableModule(this));
                    Send(new {kind="result",code=0});
                    break;
                case "schema-fixture-module":
                    _databases[name].RegisterModule("schema",new SchemaFixtureModule());
                    Send(new {kind="result",code=0});
                    break;
                case "series-fixture":
                    _databases[name].RegisterModule("generate_series",new SeriesFixtureModule());
                    Send(new {kind="result",code=0});
                    break;
                case "query-plan-fixture":
                    _databases[name].RegisterModule("qpvtab",new QueryPlanFixtureModule());
                    Send(new {kind="result",code=0});
                    break;
                case "regexp-fixture":
                    RegisterRegexpFixture(name);
                    Send(new {kind="result",code=0});
                    break;
                case "regexp-lifetimes":
                    Send(new {kind="result",code=0,created=_regexCreated,destroyed=_regexDestroyed,reused=_regexReused});
                    break;
                case "wholenumber-fixture":
                    _databases[name].RegisterModule("wholenumber",new WholeNumberFixtureModule());
                    Send(new {kind="result",code=0});
                    break;
                case "tcl-schema-module":
                    _databases[name].RegisterModule("tcl",new TclSchemaModule(this));
                    Send(new {kind="result",code=0});
                    break;
                case "tcl-query-module":
                    _databases[name].RegisterModule("tcl",new TclQueryModule(this,r.TryGetProperty("defaultCallback",out var defaultCommand)?defaultCommand.GetString():null));
                    Send(new {kind="result",code=0});
                    break;
                case "strdup":
                    var copyKey = (name, "strdup", 1);
                    if (_callbacks.Remove(copyKey, out var oldCopy)) oldCopy.Dispose();
                    // ext/misc/strdup.c is a test allocator helper, not a
                    // built-in SQL function. Preserve its NULL/BLOB/text and
                    // NUL-termination contracts with an owned managed copy.
                    _callbacks[copyKey] = _databases[name].RegisterScalar("strdup", 1, (context, args) =>
                    {
                        if (args[0].Type == StorageClass.Null) context.SetNull();
                        else if (args[0].Type == StorageClass.Blob) context.SetBlob(args[0].Bytes);
                        else { string text = args[0].GetText(); int nul = text.IndexOf('\0'); context.SetText(nul < 0 ? text : text[..nul]); }
                    });
                    Send(new { kind = "result", code = 0 });
                    break;
                case "utf16bin-fixture":
                    // test1.c compares the bytes of native-endian UTF-16,
                    // including both surrogate code units, then their length.
                    _collations.TryGetValue((name, "utf16bin"), out var oldUtf16Binary);
                    _collations[(name, "utf16bin")] = _databases[name].RegisterCollation("utf16bin", (left, right) =>
                        MemoryMarshal.AsBytes(Encoding.UTF8.GetString(left).AsSpan()).SequenceCompareTo(
                            MemoryMarshal.AsBytes(Encoding.UTF8.GetString(right).AsSpan())));
                    oldUtf16Binary?.Dispose();
                    Send(new { kind = "result", code = 0 });
                    break;
                case "collation":
                    string collation = r.GetProperty("name").GetString()!;
                    string comparison = r.GetProperty("callback").GetString()!;
                    string? collationDestroy = r.TryGetProperty("destroy",out var destructor) ? destructor.GetString() : null;
                    _collations.TryGetValue((name, collation), out var oldCollation);
                    _collations[(name, collation)] = _databases[name].RegisterCollation(collation, (left, right) =>
                    {
                        var answer = Callback(new { kind = "function", callback = comparison,
                            args = new[] { Cell.From(Encoding.UTF8.GetString(left)), Cell.From(Encoding.UTF8.GetString(right)) } });
                        if (answer.TryGetProperty("error", out var error)) throw new InvalidDataException(error.GetString());
                        return int.Parse(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!).GetText(), CultureInfo.InvariantCulture);
                    }, string.IsNullOrEmpty(collationDestroy) ? null : () =>
                    {
                        var answer=Callback(new {kind="function",callback=collationDestroy,args=Array.Empty<Cell>()});
                        TclQueryModule.Check(answer);
                    });
                    oldCollation?.Dispose();
                    Send(new { kind = "result", code = 0 });
                    break;
                case "status":
                    int status = r.GetProperty("property").GetString() switch
                    { "step" => 0, "sort" => 1, "autoindex" => 2, "vmstep" => 3, "spill" => 7, _ => throw new InvalidDataException("Unsupported statement counter") };
                    Send(new { kind = "result", code = 0, value = _statementStatus.TryGetValue(_databases[name], out var counts) ? counts[status] : 0 });
                    break;
                case "progress":
                    var progressDb = _databases[name];
                    if (r.TryGetProperty("interval", out var interval))
                    {
                        string script = r.GetProperty("callback").GetString()!;
                        if (interval.GetInt32() > 0 && script.Length != 0)
                            _progressHooks[progressDb] = (interval.GetInt32(), script);
                        else _progressHooks.Remove(progressDb);
                        InstallProgress(progressDb);
                    }
                    Send(new { kind = "result", code = 0, value = _progressHooks.GetValueOrDefault(progressDb).Script ?? "" });
                    break;
                case "interrupt":
                    _databases[name].Interrupt();
                    Send(new { kind = "result", code = 0 });
                    break;
                case "is-interrupted":
                    Send(new { kind = "result", code = 0, value = _databases[name].IsInterrupted ? 1 : 0 });
                    break;
                case "complete":
                    Send(new { kind = "result", code = 0, value = SqliteUtilities.Complete(r.GetProperty("sql").GetString()!) ? 1 : 0 });
                    break;
                case "authorizer":
                    if(!r.TryGetProperty("callback",out var authorizationCallback))
                    {
                        Send(new {kind="result",code=0,value=_hookScripts.GetValueOrDefault((_databases[name],"authorizer"),"")});
                        break;
                    }
                    string callback = r.GetProperty("callback").GetString()!;
                    _hookScripts[(_databases[name],"authorizer")]=callback;
                    _databases[name].SetAuthorizer(callback.Length == 0 ? null : request =>
                    {
                        var reply = Callback(new { kind = "function", callback, args = new[] {
                            Cell.From("SQLITE_" + request.Action), Cell.From(request.Object ?? ""),
                            Cell.From(request.Column ?? ""), Cell.From(request.Schema), Cell.From(request.Context ?? "") } });
                        string answer = TclValue(JsonSerializer.Deserialize<Cell>(reply.GetProperty("value"), _json)!).GetText();
                        return answer switch { "SQLITE_OK" => AuthorizationResult.Allow,
                            "SQLITE_DENY" => AuthorizationResult.Deny, "SQLITE_IGNORE" => AuthorizationResult.Ignore,
                            _ => (AuthorizationResult)(-1) };
                    });
                    Send(new { kind = "result", code = 0 });
                    break;
                default:
                    throw new InvalidDataException("Unsupported Tcl operation: " + operation);
            }
        }
        catch (EngineException e) { Send(new { kind = "result", code = (int)e.Code, error = e.Message }); }
        catch (VfsException e)
        {
            // Direct cache operations can surface the injected VFS error without
            // passing through SQL execution's EngineException translation.
            Send(new { kind = "result", code = (int)e.ResultCode,
                error = EngineInfo.ErrorString((ResultCode)e.ResultCode) });
        }
        catch (Exception e) { Send(new { kind = "transport-error", error = e.ToString() }); }
    }

    private static long ReadTransactionState(Database db, JsonElement request)
    {
        string? schema = request.TryGetProperty("schema", out var value) ? value.GetString() : null;
        if (schema is not null && db.DatabaseReadOnly(schema) < 0)
            return schema.Equals("temp", StringComparison.OrdinalIgnoreCase) ? 0 : -1;
        return (long)db.GetTransactionState(schema);
    }

    private void Configure(Database db, JsonElement r)
    {
        string option = r.GetProperty("option").GetString()!;
        const string prefix = "SQLITE_DBCONFIG_";
        if (option.StartsWith(prefix, StringComparison.Ordinal)) option = option[prefix.Length..];
        int value = r.GetProperty("value").GetInt32();
        DatabaseSetting? setting = option switch
        {
            "DEFENSIVE" => DatabaseSetting.Defensive,
            "TRUSTED_SCHEMA" => DatabaseSetting.TrustedSchema,
            "ENABLE_FKEY" => DatabaseSetting.ForeignKeys,
            "ENABLE_TRIGGER" => DatabaseSetting.Triggers,
            "ENABLE_VIEW" => DatabaseSetting.Views,
            "QPSG" or "ENABLE_QPSG" => DatabaseSetting.QueryPlannerStability,
            "WRITABLE_SCHEMA" => DatabaseSetting.WritableSchema,
            "REVERSE_SCANORDER" => DatabaseSetting.ReverseScanOrder,
            "ENABLE_ATTACH_CREATE" or "ATTACH_CREATE" => DatabaseSetting.AttachCreate,
            "ENABLE_ATTACH_WRITE" or "ATTACH_WRITE" => DatabaseSetting.AttachWrite,
            "ENABLE_COMMENTS" => DatabaseSetting.Comments,
            "NO_CKPT_ON_CLOSE" => DatabaseSetting.CheckpointOnClose,
            _ => null
        };
        if (setting is { } supported)
        {
            bool inverse = option == "NO_CKPT_ON_CLOSE";
            bool current = db.Configure(supported, value < 0 ? null : inverse ? value == 0 : value != 0);
            value = (inverse ? !current : current) ? 1 : 0;
        }
        else if (option is "LEGACY_FILE_FORMAT" or "DQS_DML" or "DQS_DDL" && value <= 0)
            value = 0; // These excluded legacy modes are always disabled.
        else throw new InvalidDataException("Unsupported Tcl db_config: " + option);
        Send(new { kind = "result", code = 0, value });
    }

    private void Execute(string name, JsonElement request)
    {
        Database db = _databases[name];
        bool outer = !_deadlines.ContainsKey(db);
        if (outer)
        {
            long started = Stopwatch.GetTimestamp();
            _deadlines.Add(db, started);
            InstallProgress(db);
        }
        try { ExecuteSql(db, request); }
        finally
        {
            if (outer) { _deadlines.Remove(db); InstallProgress(db); }
        }
    }

    private void InstallProgress(Database db)
    {
        bool registered = _progressHooks.TryGetValue(db, out var hook);
        // Keep the deadline observer enabled for the connection lifetime so
        // starting a measured operation does not expire its prepared statements.
        int interval = _ftsFaultVfs is not null ? 1 : registered ? hook.Interval : 1000;
        if (registered)
        {
            int other = _ftsFaultVfs is not null ? 1 : 1000;
            while (other != 0) (interval, other) = (other, interval % other);
        }
        long accumulated = 0;
        db.SetProgressHandler(interval, () =>
        {
            if (_ftsFaultVfs?.Faults.ShouldInterrupt() == true) return true;
            if (_deadlines.TryGetValue(db, out long started) && Stopwatch.GetElapsedTime(started).TotalSeconds >= _seconds) return true;
            accumulated += interval;
            if (!registered || accumulated < hook.Interval) return false;
            accumulated -= hook.Interval;
            var answer = Callback(new { kind = "function", callback = hook.Script, args = Array.Empty<Cell>() });
            if (answer.TryGetProperty("error", out _)) return true;
            var cell = JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!;
            // tclsqlite.c/DbProgressHandler uses atoi, not Tcl boolean parsing.
            return TclValue(cell).ToInteger() != 0;
        });
    }

    private void ExecuteSql(Database db, JsonElement request)
    {
        byte[] sql = request.TryGetProperty("sqlHex",out var encodedSql)
            ? Convert.FromHexString(encodedSql.GetString()!)
            : Encoding.UTF8.GetBytes(request.GetProperty("sql").GetString()!);
        if(_imposterRoots.TryGetValue(db,out uint root))
        {
            // SQLITE_TESTCTRL_IMPOSTER is fixture construction, not a public
            // SQL feature. Alias the actual index page in connection metadata;
            // subsequent UPDATE/DELETE run through the ordinary engine.
            string definition=Encoding.UTF8.GetString(sql).Trim();
            if(SqlParser.ParseForExecution(definition).TailOffset!=Encoding.UTF8.GetByteCount(definition))
                throw new InvalidDataException("Imposter fixture requires one CREATE statement");
            var table=PumaDB.Schema.SchemaParser.ParseTable(definition);
            bool indexRoot=db.Main.Catalog.Indexes.Values.Any(i=>i.RootPage==root) ||
                db.Main.Catalog.Tables.Values.Any(t=>t.RootPage==root && t.WithoutRowid);
            if(table.Name is not ("x1" or "x1x1" or "x1x2" or "t2" or "xt1" or "xt1c") || table.WithoutRowid!=indexRoot || table.Columns.Any(c=>c.GeneratedSql is not null))
                throw new InvalidDataException("Unreviewed imposter schema");
            table.RootPage=root;
            // build.c convertToWithoutRowidTable deliberately omits the
            // implicit PK NOT NULL flags for an imposter's raw index view.
            if (table.Name == "xt1c")
                foreach (var column in table.Columns) column.NotNull = false;
            db.Main.Catalog.Tables.Add(table.Name,table);
            Send(new {kind="result",code=0,sets=Array.Empty<TclRowSet>()});
            return;
        }
        bool exec=request.TryGetProperty("exec",out var execFlag) && execFlag.GetBoolean();
        if(exec && Array.IndexOf(sql,(byte)0) is int nul && nul>=0)sql=sql[..nul];
        List<Cell>? execValues=exec?[]:null;
        int offset = 0;
        var parameters = request.TryGetProperty("parameters", out var p)
            ? JsonSerializer.Deserialize<Binding[]>(p.GetRawText(), _json)! : [];
        bool streaming = request.TryGetProperty("stream", out var stream) && stream.GetBoolean();
        bool first = request.TryGetProperty("first", out var single) && single.GetBoolean();
        var sets = new List<TclRowSet>();
        long bytes = 0;
        int rowCount = 0;
        while (offset < sql.Length)
        {
            PrepareResult prepared = db.Prepare(sql.AsSpan(offset));
            if (prepared.Code != ResultCode.Ok)
            {
                Send(new { kind = "result", code = (int)prepared.Code, error = db.LastError?.Message, phase = "prepare", sets });
                return;
            }
            using var statement = prepared.Statement;
            if (prepared.ConsumedUtf8Bytes <= 0) throw new InvalidDataException("Preparation did not advance the SQL tail");
            // The public byte-input API advances the original SQL bytes,
            // including malformed UTF-8 preserved in literals and tails.
            offset += prepared.ConsumedUtf8Bytes;
            if (statement is null) continue;
            // Preparation already tokenized this statement. Scanning Sql here
            // also scans the owned, unused batch tail on every iteration.
            bool explain = statement.Parsed.Tokens[0].Kind == SqlTokenKind.EXPLAIN;
            var status = new long[8];
            foreach (Binding binding in parameters)
            {
                int index = statement.FindParameter(Encoding.UTF8.GetBytes(binding.Name));
                if (index > 0) statement.BindValue(index, TclValue(binding.Value));
            }
            string[] columns = [];
            var rows = new List<Cell[]>();
            bool sawRow = false;
            void Columns()
            {
                // Step may reprepare after another connection changes the
                // schema. tclsqlite.c obtains labels after that first step,
                // including empty results and statements that fail while stepping.
                columns = Enumerable.Range(0, statement.ColumnCount).Select(statement.GetColumnName).ToArray();
                if (streaming && Callback(new { kind = "columns", columns }).GetProperty("action").GetString() != "continue")
                    throw new InvalidDataException("Invalid Tcl column metadata action");
            }
            ResultCode code;
            ResultCode Step()
            {
                long previousSorts=status[(int)StatementStatus.Sorts];
                var result = statement.Step();
                for (int i = 0; i < status.Length; i++) status[i] = statement.GetStatus((StatementStatus)i);
                _sortCount+=status[(int)StatementStatus.Sorts]-previousSorts;
                _statementStatus[db] = status;
                return result;
            }
            while ((code = Step()) == ResultCode.Row)
            {
                if (!sawRow) Columns();
                sawRow = true;
                var row = Enumerable.Range(0, statement.ColumnCount)
                    .Select(i => TclCell(statement,i)).ToArray();
                if(execValues is not null)
                {
                    // test1.c/exec_printf_cb emits labels once, then the
                    // sqlite3_column_text representation of every value.
                    // Keep typed rows separately for the independent oracle.
                    if(execValues.Count==0)execValues.AddRange(columns.Select(Cell.From));
                    for(int i=0;i<statement.ColumnCount;i++)
                        execValues.Add(statement.GetColumnType(i)==ColumnType.Null?Cell.From(null):
                            new("text-utf8",Convert.ToHexString(statement.GetTextUtf8(i))));
                }
                bytes += row.Sum(c => c.Bytes);
                if (++rowCount > _resultRows || bytes > _resultBytes)
                    throw new InvalidDataException("Tcl result budget exceeded");
                if (!streaming)
                {
                    rows.Add(row);
                    // Observe before the next Step can invoke nested SQL.
                    // The final buffered cells still supply Tcl's eval result.
                    Send(new { kind = "observed-row", columns, row, explain });
                }
                else
                {
                    JsonElement reply = Callback(new { kind = "row", columns, row, explain });
                    string action = reply.GetProperty("action").GetString()!;
                    if (action == "break")
                    {
                        Send(new { kind = "result", code = 0, sets });
                        return;
                    }
                    if (action != "continue") throw new InvalidDataException("Invalid Tcl row callback action");
                }
                if (first)
                {
                    sets.Add(new(columns, rows.ToArray(), explain));
                    Send(new { kind = "result", code = 0, sets });
                    return;
                }
            }
            // tclsqlite.c/dbEvalRowInfo sets array(*) even for empty results
            // and step errors, once per prepared statement. It does not
            // invent a result row or invoke the user's row callback.
            if (!sawRow) Columns();
            if (columns.Length != 0) sets.Add(new(columns, rows.ToArray(), explain));
            if (code != ResultCode.Done)
            {
                Send(new { kind = "result", code = (int)code, error = db.LastError?.Message, phase = "step", sets });
                return;
            }
        }
        Send(new { kind = "result", code = 0, sets, execValues, changes = db.Changes,
            totalChanges = db.TotalChanges, lastInsertRowId = db.LastInsertRowId, autocommit = db.AutoCommit });
    }

    private DateTimeOffset FixtureLocalTime(long seconds)
    {
        // test1.c/testLocaltime: alternating half-hour offsets and one explicit
        // OS failure. This is an input provider, never a SQL-result substitute.
        if (_localTimeFault == 1 || seconds == 959609760) throw new ArgumentException("local time unavailable");
        return DateTimeOffset.FromUnixTimeSeconds(seconds + ((seconds / 86400 & 1) != 0 ? 1800 : -1800));
    }

    private void Register(string database, JsonElement r)
    {
        string name = r.GetProperty("name").GetString()!;
        int arity = r.GetProperty("arity").GetInt32();
        string callback = r.GetProperty("callback").GetString()!;
        string returnType = r.TryGetProperty("returnType", out var resultType) ? resultType.GetString()! : "any";
        var key = (database, name, arity);
        _callbacks.TryGetValue(key, out var previous);
        _callbacks[key] = _databases[database].RegisterScalar(name, arity, (context, args) =>
        {
            Cell[] values = new Cell[args.Length];
            for (int i = 0; i < values.Length; i++) values[i] = FtsCell(args[i]);
            JsonElement answer = Callback(new { kind = "function", database, returnType, callback, args = values });
            if (answer.TryGetProperty("error", out var error)) context.SetError(ResultCode.Error, error.GetString()!);
            else context.SetResult(TclValue(JsonSerializer.Deserialize<Cell>(answer.GetProperty("value"), _json)!));
        }, ReadFlag("deterministic", FunctionFlags.Deterministic) |
           ReadFlag("innocuous", FunctionFlags.Innocuous) |
           ReadFlag("directonly", FunctionFlags.DirectOnly));
        previous?.Dispose();
        Send(new { kind = "result", code = 0 });

        FunctionFlags ReadFlag(string property, FunctionFlags flag)
            => r.TryGetProperty(property, out var value) && value.GetInt32() != 0 ? flag : FunctionFlags.None;
    }

    private JsonElement Callback(object request)
    {
        Send(request);
        while (Console.ReadLine() is { } line)
        {
            using var reply = JsonDocument.Parse(line);
            if (reply.RootElement.TryGetProperty("op", out var op) && op.GetString() == "callback-result")
                return reply.RootElement.Clone();
            // A Tcl function or row callback can execute a nested statement.
            Dispatch(line);
        }
        throw new EndOfStreamException("Tcl callback owner exited");
    }

    private void Close(string name)
    {
        if (_storageShmLocks.Remove(name, out var lockOwner)) lockOwner.Dispose();
        foreach (int id in _blobs.Where(pair => pair.Value.Database == name).Select(pair => pair.Key).ToArray())
        {
            _blobs.Remove(id, out var blob);
            blob!.Handle.Dispose();
        }
        foreach (var key in _collations.Keys.Where(k => k.Item1 == name).ToArray())
        {
            _collations.Remove(key, out var collation);
            collation!.Dispose();
        }
        foreach (var key in _callbacks.Keys.Where(k => k.Item1 == name).ToArray())
        {
            _callbacks.Remove(key, out var callback);
            callback!.Dispose();
        }
        if (_databases.TryGetValue(name, out var db))
        {
            foreach (var key in _statements.Where(pair => pair.Value.Database == db).Select(pair => pair.Key).ToArray())
            {
                _statements[key].Dispose();
                _statements.Remove(key);
            }
            _statementStatus.Remove(db);
            _imposterRoots.Remove(db);
            _progressHooks.Remove(db);
            _extendedResultCodes.Remove(db);
            _deferredClosing.Remove(db);
            foreach (var key in _hookScripts.Keys.Where(k => ReferenceEquals(k.Item1, db)).ToArray()) _hookScripts.Remove(key);
            try{db.Dispose();}
            finally
            {
                // A saved sqlite3_connection_pointer remains usable by the
                // xWrite callback during close-time checkpoint interruption.
                _databases.Remove(name);
                if(_corruptImages.Remove(db,out var imageStorage))imageStorage.ReleasePrivateStorage();
            }
            _traces.Remove(db);
        }
    }

    public void Dispose()
    {
        foreach (var thread in _storageThreads.Values) thread.Dispose();
        _storageThreads.Clear();
        foreach (var backup in _backups.Values) backup.Session.Dispose();
        _backups.Clear();
        _btreeCursors.Clear();
        foreach (var pager in _btrees.Values) pager.Dispose();
        _btrees.Clear();
        foreach (string name in _databases.Keys.ToArray()) Close(name);
    }
}
