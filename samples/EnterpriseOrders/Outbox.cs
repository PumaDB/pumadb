internal static class Outbox
{
    public static void Deliver(Database connection, bool simulateFailure = false)
    {
        foreach (var row in Sql.Rows(connection, "SELECT Id,Kind FROM Outbox WHERE Delivered=0 ORDER BY Id"))
        {
            using var transaction = SampleTransaction.Begin(connection);

            // The local inbox makes retry idempotent. A real remote consumer needs its own durable deduplication.
            Sql.Execute(
                connection,
                "INSERT OR IGNORE INTO Inbox VALUES($id,$kind)",
                transaction,
                ("$id", row[0]),
                ("$kind", row[1]));
            if (simulateFailure)
            {
                throw new BusinessRuleException("Simulated consumer failure before acknowledgement.");
            }

            Sql.Execute(connection, "UPDATE Outbox SET Delivered=1 WHERE Id=$id", transaction, ("$id", row[0]));
            transaction.Commit();
        }
    }
}
