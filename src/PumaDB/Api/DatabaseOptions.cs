using PumaDB.Core;
using PumaDB.Platform;
using PumaDB.Storage;

namespace PumaDB.Api;

public sealed record DatabaseOptions
{
    public PagerOptions Storage { get; init; } = new(){CachePages=483};
    public IVfs? Vfs { get; init; }
    /// <summary>Clock used by date/time functions, cached within each Step call.</summary>
    public Func<DateTimeOffset>? Clock { get; init; }
    /// <summary>Timezone for localtime/utc modifiers; defaults to the local OS timezone.</summary>
    public TimeZoneInfo? TimeZone { get; init; }
    /// <summary>Working memory per query sorter or ephemeral key set before temporary-file spill.</summary>
    public long QueryMemoryBytes { get; init; } = 2 * 1024 * 1024;
    public bool ForeignKeys { get; init; }
    public bool Defensive { get; init; }
    public bool TrustedSchema { get; init; } = true;
    public bool RecursiveTriggers { get; init; }
    public bool Uri { get; init; }
    public Action<int,string>? Log { get; init; }
    public int ProgressInterval { get; init; } = 1000;
    public Func<bool>? Progress { get; init; }
    public Func<AuthorizationRequest, AuthorizationResult>? Authorizer { get; init; }
}
public readonly record struct PrepareOptions(bool Persistent = false, bool NoVirtualTables = false, bool DontLog = false, bool FromDdl = false);
public readonly record struct ErrorInfo(ResultCode Code, string Message, int SqlByteOffset = -1, int? NativeError = null);
public readonly record struct OpenResult(ResultCode Code, Database? Database, ErrorInfo? Error);
public readonly record struct PrepareResult(ResultCode Code, Statement? Statement, int ConsumedUtf8Bytes);
public enum TransactionState { None, Read, Write }
public enum ColumnType { Integer = 1, Real = 2, Text = 3, Blob = 4, Null = 5 }
public enum AuthorizationResult { Allow, Deny, Ignore }
public readonly record struct AuthorizationRequest(string Action, string? Object = null, string? Column = null, string Schema = "main", string? Context = null);
