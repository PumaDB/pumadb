using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    long privateAfterReopen, isolatedTables;
    using (var owner = Database.Open(":memory:"))
    {
        owner.Execute("CREATE TABLE Ephemeral(Value); INSERT INTO Ephemeral VALUES(42)");
        using var independent = Database.Open(":memory:");
        isolatedTables = (long)Sql.Scalar(independent, "SELECT count(*) FROM sqlite_schema WHERE type='table'")!;
    }

    using (var reopened = Database.Open(":memory:"))
    {
        privateAfterReopen = (long)Sql.Scalar(reopened, "SELECT count(*) FROM sqlite_schema WHERE type='table'")!;
    }    // Shared-cache memory is outside PumaDB's scope. Share data with files/backup instead.
    using var database = data.Open();
    database.Execute("PRAGMA temp_store=MEMORY; CREATE TEMP TABLE Stage(Value); INSERT INTO Stage VALUES(7),(8)");
    Sql.Execute(
        database,
        "ATTACH DATABASE $path AS incoming",
        null,
        ("$path", Path.Combine(
            data.Folder,
            "import.db")));

    // WAL provides crash atomicity per database, not across all attached database files.
    using (var transaction = SampleTransaction.Begin(database))
    {
        database.Execute("""
            CREATE TABLE IF NOT EXISTS incoming.Items(Value INTEGER PRIMARY KEY);
            DELETE FROM incoming.Items; INSERT INTO incoming.Items SELECT Value FROM temp.Stage;
            CREATE TABLE IF NOT EXISTS Items(Value INTEGER PRIMARY KEY);
            DELETE FROM Items; INSERT INTO Items SELECT Value FROM incoming.Items;
            """);
        transaction.Commit();
    }

    database.Execute("""
        DETACH incoming;
        PRAGMA temp_store=FILE;
        CREATE TEMP TABLE DiskStage(Value);
        INSERT INTO DiskStage VALUES(9)
        """);

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        privateAfterReopen,
        isolatedTables,
        items = Sql.Rows(database, "SELECT Value FROM main.Items ORDER BY Value"),
        tempValue = Sql.Scalar(
            database,
            "SELECT Value FROM temp.DiskStage")
    }));
});
