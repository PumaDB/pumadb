using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;

namespace PumaDB.SqliteParity;

internal sealed partial class TclWorker
{
    private sealed class BackupOwner(BackupSession session, Database destination)
    {
        internal readonly BackupSession Session = session;
        internal readonly Database Destination = destination;
    }

    private readonly Dictionary<string, BackupOwner> _backups = [];

    private void BackupFile(string name, JsonElement request)
    {
        string path = Path.GetFullPath(request.GetProperty("path").GetString()!, _root);
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Backup path escapes the owned fixture");
        bool restore = request.GetProperty("restore").GetBoolean();
        string schema = request.GetProperty("schema").GetString()!;
        var database = _databases[name];
        string operation = restore ? "restore" : "backup";
        // tclsqlite.c validates the target name before stepping the source.
        // Use actual owned schema metadata rather than a fabricated handle.
        if (!schema.Equals("temp", StringComparison.OrdinalIgnoreCase) &&
            !database.GetDatabases().Any(item => item.Schema.Equals(schema, StringComparison.OrdinalIgnoreCase)))
            throw new EngineException(ResultCode.Error, operation + " failed: unknown database " + schema);
        var opened = Database.TryOpen(path, new DatabaseOptions
        {
            Vfs = CampaignVfs(),
            Storage = new DatabaseOptions().Storage with { PageSize = 1024, ReadOnly = restore, Create = !restore,
                PowerSafeOverwrite = SchedulePowerSafeOverwrite,
                Durability = Environment.GetEnvironmentVariable("M19_SCHEDULE_DURABILITY") is "Full"
                    ? PumaDB.Storage.Durability.Full : PumaDB.Storage.Durability.Normal }
        });
        if (opened.Code != ResultCode.Ok)
        {
            string prefix = restore && opened.Code != ResultCode.NotADatabase ? "cannot open source database: " : operation + " failed: ";
            throw new EngineException(opened.Code, prefix + EngineInfo.ErrorString(opened.Code));
        }
        using (var file = opened.Database!)
        {
            var result = restore ? file.TryBeginBackup(database, destinationSchema: schema)
                : database.TryBeginBackup(file, sourceSchema: schema);
            if (result.Code != ResultCode.Ok)
                throw new EngineException(result.Code, operation + " failed: " + result.Error!.Value.Message);
            using var backup = result.Backup!;
            ResultCode step = backup.TryStep();
            ResultCode finish = backup.Finish();
            ResultCode code = step == ResultCode.Done ? finish : step;
            if (code != ResultCode.Ok)
                throw new EngineException(code, operation + " failed: " + (restore && code == ResultCode.Busy ? "source database busy" : EngineInfo.ErrorString(code)));
        }
        // The Tcl command owns this connection through close/checkpoint. Do
        // not acknowledge while its file size and sidecars can still change.
        Send(new { kind = "result", code = 0 });
    }

    private void BackupFixture(JsonElement request)
    {
        string method = request.GetProperty("method").GetString()!;
        if (method == "error")
        {
            var database = _databases[request.GetProperty("db").GetString()!];
            var error = database.LastError;
            Send(new { kind = "result", code = 0, value = error?.Message ?? "not an error", rc = (int)(error?.Code ?? ResultCode.Ok) });
            return;
        }
        string handle = request.GetProperty("handle").GetString()!;
        if (method == "init")
        {
            var destination = _databases[request.GetProperty("destination").GetString()!];
            var source = _databases[request.GetProperty("source").GetString()!];
            var result = source.TryBeginBackup(destination, request.GetProperty("sourceSchema").GetString()!,
                request.GetProperty("destinationSchema").GetString()!);
            if (result.Backup is not null) _backups.Add(handle, new(result.Backup, destination));
            Send(new { kind = "result", code = 0, success = result.Code == ResultCode.Ok });
            return;
        }
        var owner = _backups[handle];
        switch (method)
        {
            case "step":
                Send(new { kind = "result", code = 0, value = (int)owner.Session.TryStep(request.GetProperty("pages").GetInt32()) });
                break;
            case "pagecount":
                Send(new { kind = "result", code = 0, value = owner.Session.PageCount });
                break;
            case "remaining":
                Send(new { kind = "result", code = 0, value = owner.Session.RemainingPages });
                break;
            case "finish":
                _backups.Remove(handle);
                Send(new { kind = "result", code = 0, value = (int)owner.Session.Finish() });
                break;
            default: throw new InvalidDataException("Unmapped backup operation: " + method);
        }
    }
}
