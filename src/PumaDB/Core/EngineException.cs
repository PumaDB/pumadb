namespace PumaDB.Core;

/// <summary>A SQLite result code with managed exception ownership.</summary>
public sealed class EngineException : Exception
{
    public EngineException(ResultCode code, string message, Exception? inner = null) : base(message, inner)
    {
        Code = code;
    }

    public ResultCode Code { get; }
    public ResultCode PrimaryCode => (ResultCode)((int)Code & 0xff);
    // Storage callers retain the detailed corruption explanation. The SQL
    // boundary follows sqlite3_errmsg, which uses the primary-code diagnostic
    // unless a module or schema parser explicitly supplied its own message.
    internal string? SqlDiagnostic { get; init; }
    internal bool VirtualTableProhibited { get; init; }

    internal static EngineException CorruptStorage(string message) =>
        new(ResultCode.Corrupt, message) { SqlDiagnostic = "database disk image is malformed" };
}
