using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var database = data.Open();
    database.Execute("""
        CREATE TABLE IF NOT EXISTS Documents(Id INTEGER PRIMARY KEY,Body TEXT);
        CREATE VIRTUAL TABLE IF NOT EXISTS Search USING fts5(Body);
        DELETE FROM Documents; DELETE FROM Search;
        INSERT INTO Documents VALUES(1,'local archive'),(2,'backup guide');
        INSERT INTO Search(rowid,Body) SELECT Id,Body FROM Documents;
        ANALYZE; VACUUM;
        """);
    string path = Path.Combine(data.Folder, "backup.db");
    using (var destination = data.Open(path: path))
    using (var backup = database.BeginBackup(destination))
    {
        // OK means more pages remain; DONE completes the copy, and Finish releases the backup.
        ResultCode code;
        do
        {
            code = backup.Step(2);
        } while (code == ResultCode.Ok);
        Sql.Require(code, ResultCode.Done, destination);

        Sql.Require(backup.Finish(), ResultCode.Ok, destination);

    }

    using var readOnly = data.Open(readOnly: true, path: path);
    bool readOnlyRejected = false;
    try
    {
        readOnly.Execute("DELETE FROM Documents");
    }
    catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.ReadOnly))
    {
        readOnlyRejected = true;
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        documents = Sql.Rows(readOnly, "SELECT Id,Body FROM Documents ORDER BY Id"),
        search = Sql.Rows(readOnly, "SELECT rowid FROM Search WHERE Search MATCH 'archive' ORDER BY rowid"),
        integrity = Sql.Scalar(readOnly, "PRAGMA integrity_check"),
        foreignKeys = Sql.Rows(
            database,
            "PRAGMA foreign_key_check"),
        readOnlyRejected,
        originalCount = Sql.Scalar(database, "SELECT count(*) FROM Documents")
    }));
});
