using PumaDB.Core;
using PumaDB.Schema;
using PumaDB.Vm;

namespace PumaDB.Api;

public sealed partial class Database
{
    // SQLite build.c and trigger.c authorize both the named schema operation
    // and the catalog mutation it requires. This path runs only when an
    // application authorizer is installed; ordinary preparation stays cheap.
    internal ControlCommand AuthorizeSchemaCommand(ControlCommand command)
    {
        var tokens = new CommandTokens(command.Tokens);
        bool create = tokens.Take("CREATE");
        if (!create) tokens.Expect("DROP");
        bool temporary = tokens.Take("TEMP") || tokens.Take("TEMPORARY");
        tokens.Take("UNIQUE");
        bool virtualTable = tokens.Take("VIRTUAL");
        string type = tokens.Identifier().ToUpperInvariant();
        if (tokens.Take("IF")) { if (create) tokens.Expect("NOT"); tokens.Expect("EXISTS"); }
        var name = tokens.Name();
        string schema;
        string? target = null;
        if (create)
        {
            schema = name.Schema ?? (temporary ? "temp" : "main");
            if (type is "INDEX" or "TRIGGER")
            {
                var probe = tokens;
                while (!probe.End && !probe.Take("ON")) probe.Position++;
                var table = ResolveTable(probe.Name());
                target = table.Table.Name;
                if (name.Schema is null && !temporary) schema = table.Schema.Name;
            }
            else if (virtualTable) { tokens.Expect("USING"); target = tokens.Identifier(); }
        }
        else
        {
            var probe = new CommandTokens(command.Tokens); probe.Expect("DROP");
            var resolved = ResolveDropObject(ref probe);
            if (resolved.Entry is null) return command;
            schema = resolved.Schema!.Name;
            if (type is "INDEX" or "TRIGGER") target = resolved.Entry.TableName;
            if (resolved.Schema.Catalog.VirtualTables.TryGetValue(name.Name, out var table))
            { virtualTable = true; target = table.Module; }
        }
        string catalog = schema == "temp" ? "sqlite_temp_master" : "sqlite_master";
        string action = (create ? "CREATE_" : "DROP_") +
            (virtualTable ? "VTABLE" : (schema == "temp" ? "TEMP_" : "") + type);
        bool Allowed(string operation, string item, string? column = null)
        {
            var result = InvokeAuthorizer(new(operation, item, column, schema));
            if (result == AuthorizationResult.Deny) throw new EngineException(ResultCode.Authorization, "not authorized");
            return result == AuthorizationResult.Allow;
        }
        bool allowed = type == "TRIGGER"
            ? Allowed(action, name.Name, target) && Allowed(create ? "INSERT" : "DELETE", catalog)
            : Allowed(create ? "INSERT" : "DELETE", catalog) && Allowed(action, name.Name, target);
        if (!create && type is "TABLE" or "VIEW") allowed = allowed && Allowed("DELETE", name.Name);
        if (!create && virtualTable) allowed = allowed && Allowed("DELETE", catalog);
        if (!allowed) return command with { AuthorizationIgnored = true };
        if (create && type is "TABLE" or "VIEW")
        {
            foreach (string column in new[] { "type", "name", "tbl_name", "rootpage", "sql" })
                if (!Allowed("UPDATE", catalog, column)) return command with { AuthorizationIgnored = true };
            if (!Allowed("READ", catalog, "ROWID")) return command with { AuthorizationIgnored = true };
        }
        return command;
    }
}
