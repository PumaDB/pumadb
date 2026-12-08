using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var source = data.Open();
    source.Execute("""
        CREATE TABLE IF NOT EXISTS Items(Id INTEGER PRIMARY KEY,Name TEXT);
        DELETE FROM Items;
        INSERT INTO Items VALUES(1,'original')
        """);
    byte[] image = source.Serialize(maximumBytes: 1024 * 1024);
    using var copy = Database.Deserialize(image);
    using var readOnly = Database.Deserialize(image, readOnly: true);
    Array.Clear(image); // Deserialize made an independent owned copy.
    copy.Execute("UPDATE Items SET Name='copy' WHERE Id=1");
    bool readOnlyRejected = false;
    try
    {
        readOnly.Execute("DELETE FROM Items");
    }
    catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.ReadOnly))
    {
        readOnlyRejected = true;
    }

    bool bounded = false;
    try
    {
        source.Serialize(maximumBytes: 1);
    }
    catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.TooBig))
    {
        bounded = true;
    }

    using var destination = data.Open(path: Path.Combine(data.Folder, "backup.db"));
    copy.BackupTo(destination);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        original = Sql.Scalar(source, "SELECT Name FROM Items"),
        modified = Sql.Scalar(copy, "SELECT Name FROM Items"),
        backup = Sql.Scalar(
            destination,
            "SELECT Name FROM Items"),
        readOnlyRejected,
        bounded,
        integrity = Sql.Scalar(destination, "PRAGMA integrity_check")
    }));
});
