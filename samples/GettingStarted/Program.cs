using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    bool rejected = false;
    using (var database = data.Open())
    {
        database.Execute("""
            CREATE TABLE IF NOT EXISTS Contacts(Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Email TEXT)
            """);
        using (var transaction = SampleTransaction.Begin(database))
        {
            database.Execute("DELETE FROM Contacts");
            using var insert = Sql.Prepare(database, "INSERT INTO Contacts(Name,Email) VALUES(?1,?2) RETURNING Id");
            Sql.Require(insert.BindText(1, "Ada"), ResultCode.Ok, database);

            Sql.Require(insert.BindNull(2), ResultCode.Ok, database);

            Sql.Require(insert.Step(), ResultCode.Row, database);

            long id = insert.GetInt64(0);

            // Consume RETURNING through DONE before committing the transaction.
            Sql.Require(insert.Step(), ResultCode.Done, database);

            Sql.Execute(
                database,
                "UPDATE Contacts SET Email=$email WHERE Id=$id",
                transaction,
                ("$email", "ada@example.test"),
                ("$id", id));
            Sql.Execute(database, "INSERT INTO Contacts(Name) VALUES($name)", transaction, ("$name", "Temporary"));
            int removed = Sql.Execute(
                database,
                "DELETE FROM Contacts WHERE Name=$name",
                transaction,
                ("$name", "Temporary"));
            transaction.Commit();
            Console.Error.WriteLine($"Inserted contact {id}; removed {removed} temporary row.");
        }

        try
        {
            database.Execute("INSERT INTO Contacts(Name) VALUES(NULL)");
        }
        catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.Constraint))
        {
            rejected = true;
        }
    }

    // Open returns a new owned connection; it is not an ADO.NET Open/Close toggle.
    using var reopened = data.Open();

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        contacts = Sql.Rows(reopened, "SELECT Id,Name,Email FROM Contacts ORDER BY Id"),
        rejected,
        synchronous = Sql.Scalar(reopened, "PRAGMA synchronous")
    }));
});
