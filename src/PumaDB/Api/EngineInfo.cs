using PumaDB.Core;
using PumaDB.Memory;
using PumaDB.Sql;

namespace PumaDB.Api;

public sealed record EngineConfiguration
{
    public DatabaseOptions DefaultOptions { get; init; } = new();
    public Action<ResultCode,string>? Log { get; init; }
}
public readonly record struct EngineMemoryStatus(long TrackedBufferBytes, long TrackedBufferPeakBytes, long ProcessGcBytes,
    string Accounting = "Tracked buffers include pool capacity; peak is the sum of live owners' individual peaks, not a simultaneous process high-water. GC bytes cover the whole process. Neither is SQLite malloc usage.");

public static class EngineInfo
{
    public const string SqliteVersion = "3.54.0";
    public const int SqliteVersionNumber = 3054000;
    public const string SqliteSourceId = "2026-10-09 15:46:58 be8d059e9a49089ab2dce5ed26dd87aaf598fdc5fbe0b107c0dd758464bcd5e3";
    public static string ManagedVersion => typeof(Database).Assembly.GetName().Version!.ToString();
    public static IReadOnlyList<string> CompileOptions { get; } = Array.AsReadOnly(RuntimeCatalog.CompileOptions);
    public static bool CompileOptionUsed(string name) => RuntimeCatalog.CompileOptionUsed(name);
    public static bool ThreadSafe => true;
    private static readonly object Gate = new();
    private static EngineConfiguration _configuration = new();
    private static bool _initialized;
    private static int _connections;
    public static ResultCode Configure(EngineConfiguration configuration)
    {ArgumentNullException.ThrowIfNull(configuration);lock(Gate){if(_initialized)return ResultCode.Misuse;_configuration=configuration;return ResultCode.Ok;}}
    public static void Initialize() {lock(Gate)_initialized=true;}
    public static ResultCode Shutdown() {lock(Gate){if(_connections!=0)return ResultCode.Busy;_initialized=false;return ResultCode.Ok;}}
    internal static DatabaseOptions OpenOptions(DatabaseOptions? options)
    {lock(Gate){_initialized=true;_connections++;return options??_configuration.DefaultOptions;}}
    internal static void Closed() {lock(Gate)_connections--;}
    public static void Log(ResultCode code,string message) {Action<ResultCode,string>? log;lock(Gate)log=_configuration.Log;try{log?.Invoke(code,message);}catch{}}
    internal static void LogWalRecovery(uint frames, string path)
    {
        Action<ResultCode, string>? log;
        lock (Gate) log = _configuration.Log;
        // Recovery is observable when configured. Avoid formatting messages
        // and allocating a WAL pathname on the ordinary unobserved open path.
        if (log is null) return;
        try { log(ResultCode.NoticeRecoverWal, $"recovered {frames} frames from WAL file {path}-wal"); }
        catch { }
    }
    public static EngineMemoryStatus GetMemoryStatus() => new(ManagedBufferLimits.Used,ManagedBufferLimits.Peak,GC.GetTotalMemory(false));
    public static long SetSoftBufferLimit(long bytes) {long old=ManagedBufferLimits.Soft;ManagedBufferLimits.Configure(bytes,false);return old;}
    public static long SetHardBufferLimit(long bytes) {long old=ManagedBufferLimits.Hard;ManagedBufferLimits.SetHard(bytes);return old;}
    public static string ErrorString(ResultCode code) => ((ResultCode)((int)code&255)) switch
    {
        ResultCode.Ok=>"not an error",ResultCode.Error=>"SQL logic error",ResultCode.Abort=>"query aborted",ResultCode.Busy=>"database is locked",ResultCode.Locked=>"database table is locked",
        ResultCode.NoMemory=>"out of memory",ResultCode.ReadOnly=>"attempt to write a readonly database",ResultCode.Interrupt=>"interrupted",ResultCode.IoError=>"disk I/O error",
        ResultCode.Corrupt=>"database disk image is malformed",ResultCode.Full=>"database or disk is full",ResultCode.CannotOpen=>"unable to open database file",ResultCode.Schema=>"database schema has changed",
        ResultCode.TooBig=>"string or blob too big",ResultCode.Constraint=>"constraint failed",ResultCode.Mismatch=>"datatype mismatch",ResultCode.Misuse=>"bad parameter or other API misuse",
        ResultCode.Authorization=>"authorization denied",ResultCode.Range=>"column index out of range",ResultCode.NotADatabase=>"file is not a database",ResultCode.Row=>"another row available",ResultCode.Done=>"no more rows available",
        ResultCode.Permission=>"access permission denied",ResultCode.NotFound=>"unknown operation",ResultCode.Protocol=>"locking protocol",ResultCode.Notice=>"notification message",ResultCode.Warning=>"warning message",_=>"unknown error"
    };
}
