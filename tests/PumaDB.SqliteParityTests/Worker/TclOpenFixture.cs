using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    // Historical physical WAL schedules pin their device assumption explicitly.
    // Ordinary adapter runs retain the shipping VFS policy.
    private static bool? SchedulePowerSafeOverwrite => Environment.GetEnvironmentVariable("M19_SCHEDULE_PSOW") switch
    {
        "0" => false,
        "1" => true,
        null => null,
        _ => throw new InvalidDataException("Invalid schedule powersafe-overwrite policy")
    };

    private readonly Dictionary<string, ErrorInfo> _failedOpens = [];
    private readonly HashSet<Database> _deferredClosing = [];

    private string OpenFixturePath(string decoded)
    {
        if (OperatingSystem.IsWindows())
        {
            // Match the real VFS before checking fixture ownership. SQLite's
            // /C:/ URI path is a drive path, not C:\C:\ as GetFullPath alone
            // would interpret it. Recheck ordinary absolute spelling after
            // removing Win32's extended-path prefix.
            decoded = PumaDB.Platform.WindowsVfs.NativePath(decoded);
            decoded = decoded.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)
                ? @"\\" + decoded[8..] : decoded[4..];
        }
        return Path.GetFullPath(decoded, _root);
    }

    private void RawOpen(string name, JsonElement request)
    {
        string path = request.GetProperty("path").GetString()!;
        bool uri = request.TryGetProperty("uri", out var uriOption) && uriOption.GetBoolean();
        string decoded;
        try { decoded=uri?new SqliteFilename(path).Database:path; }
        catch(EngineException error)
        {
            _failedOpens.Add(name,new(error.Code,error.Message));
            Send(new {kind="result",code=0,rc=(int)error.Code});
            return;
        }
        if(decoded is not ("" or ":memory:"))
        {
            string absolute = OpenFixturePath(decoded);
            if(!absolute.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidDataException("Raw open path escapes the owned fixture");
            if(!uri)path=absolute;
        }
        var result = Database.TryOpen(path, new DatabaseOptions
        {
            Vfs = CampaignVfs(),
            ForeignKeys = false, RecursiveTriggers = false, Uri = uri,
            Storage = new DatabaseOptions().Storage with { PageSize = 1024,
                PowerSafeOverwrite = SchedulePowerSafeOverwrite,
                ReadOnly = request.TryGetProperty("readonly", out var readOnly) && readOnly.GetBoolean(),
                Create = !request.TryGetProperty("create", out var create) || create.GetBoolean(),
                Durability = Environment.GetEnvironmentVariable("M19_SCHEDULE_DURABILITY") is "Full"
                    ? PumaDB.Storage.Durability.Full : PumaDB.Storage.Durability.Normal }
        });
        // A failed TryOpen owns an immutable diagnostic, never a pretend
        // connection. Retaining it lets the original schedule inspect errors
        // before releasing its test-only owner.
        if(result.Database is { } db)
        {
            _databases.Add(name, db);
            InstallProgress(db);
            if(request.GetProperty("utf16").GetBoolean())db.Execute("PRAGMA encoding='UTF-16'");
        }
        else _failedOpens.Add(name, result.Error!.Value);
        Send(new {kind="result",code=0,rc=(int)result.Code});
    }

    private void RawClose(string name)
    {
        ResultCode code = _failedOpens.Remove(name) ? ResultCode.Ok : _databases[name].TryClose();
        if(code==ResultCode.Ok)Close(name);
        Send(new {kind="result",code=0,value=(int)code});
    }

    private void DeferredClose(string name)
    {
        // Dispose is the managed close_v2 equivalent. Keep the test handle
        // reachable so the original schedule can use its existing children
        // and verify rejection of new work on the closing connection.
        var db = _databases[name];
        _deferredClosing.Add(db);
        db.Dispose();
        Send(new { kind = "result", code = 0, value = (int)ResultCode.Ok });
    }

    private void TableColumnMetadata(string name, JsonElement request)
    {
        string schema = request.GetProperty("schema").GetString()!;
        string table = request.GetProperty("table").GetString()!;
        string? column = request.GetProperty("column").GetString();
        var metadata = _databases[name].GetTableColumnMetadata(table, column, schema.Length == 0 ? null : schema);
        Send(new { kind = "result", code = 0, type = metadata.DeclaredType, collation = metadata.Collation,
            notnull = metadata.NotNull ? 1 : 0, primarykey = metadata.PrimaryKey ? 1 : 0,
            autoincrement = metadata.AutoIncrement ? 1 : 0 });
    }

    private object FailedOpenProperty(string name, string property)
    {
        var error=_failedOpens[name];
        return property switch
        {
            "errorcode" => (int)error.Code & 255,
            "extended_errorcode" => (int)error.Code,
            "errmsg" => error.Message,
            "system-errno" => error.NativeError ?? 0,
            _ => throw new InvalidDataException("Failed open has no connection property: "+property)
        };
    }
}
