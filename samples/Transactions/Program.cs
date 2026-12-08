using System.Text.Json;

return SampleDirectory.Run(args, data =>
{
    using var connection = data.Open();
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Accounts (
            Id INTEGER PRIMARY KEY,
            Balance INTEGER NOT NULL CHECK(Balance>=0)
        );
        CREATE TABLE IF NOT EXISTS Audit (
            Id INTEGER PRIMARY KEY,
            AccountId INTEGER REFERENCES Accounts(Id),
            Delta INTEGER
        );
        CREATE TRIGGER IF NOT EXISTS AccountChanged AFTER UPDATE OF Balance ON Accounts
        BEGIN INSERT INTO Audit(AccountId,Delta) VALUES(new.Id,new.Balance-old.Balance); END;
        DELETE FROM Audit; DELETE FROM Accounts;
        INSERT INTO Accounts VALUES(1,10000),(2,2000);
        """);
    bool insufficient = false;
    using (var transfer = SampleTransaction.Begin(connection))
    {
        Sql.Execute(connection, "UPDATE Accounts SET Balance=Balance-2500 WHERE Id=1", transfer);
        Sql.Execute(connection, "UPDATE Accounts SET Balance=Balance+2500 WHERE Id=2", transfer);

        // ROLLBACK TO discards only this optional work; RELEASE then closes the savepoint.
        transfer.Save("optional");
        try
        {
            Sql.Execute(connection, "UPDATE Accounts SET Balance=Balance-99999 WHERE Id=1", transfer);
        }
        catch (EngineException error) when (Sql.IsPrimary(error, ResultCode.Constraint))
        {
            transfer.Rollback("optional");
            insufficient = true;
        }

        transfer.Release("optional");
        transfer.Commit();
    }

    using (var discarded = SampleTransaction.Begin(connection))
    {
        Sql.Execute(connection, "UPDATE Accounts SET Balance=0", discarded);
        discarded.Rollback();
    }

    object? returned = Sql.Scalar(connection, """
        INSERT INTO Accounts VALUES(3,0) ON CONFLICT(Id) DO UPDATE SET Balance=excluded.Balance RETURNING Id
        """);
    Sql.Execute(connection, """
        CREATE TABLE IF NOT EXISTS Parent(Id INTEGER PRIMARY KEY);
        CREATE TABLE IF NOT EXISTS Child (
            Id INTEGER PRIMARY KEY,
            ParentId INTEGER REFERENCES Parent(Id) DEFERRABLE INITIALLY DEFERRED
        );
        DELETE FROM Child; DELETE FROM Parent;
        """);

    // This foreign key is checked at COMMIT, allowing the child to be inserted first.
    using (var deferred = SampleTransaction.Begin(connection))
    {
        Sql.Execute(connection, "INSERT INTO Child VALUES(1,1); INSERT INTO Parent VALUES(1)", deferred);
        deferred.Commit();
    }

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        balances = Sql.Rows(connection, "SELECT Id,Balance FROM Accounts ORDER BY Id"),
        audit = Sql.Rows(connection, "SELECT AccountId,Delta FROM Audit ORDER BY Id"),
        insufficient,
        returned
    }));
});
