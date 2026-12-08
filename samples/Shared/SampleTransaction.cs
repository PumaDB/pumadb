namespace PumaDB.Samples;

// Convenience for these synchronous samples only: the real API uses SQL transaction commands.
// A connection cannot be shared with unrelated work while this scope owns its transaction.
internal sealed class SampleTransaction : IDisposable
{
    private readonly Database database;
    private bool ended;

    private SampleTransaction(Database database, bool deferred)
    {
        this.database = database;
        if (!database.AutoCommit)
        {
            throw new InvalidOperationException("Use a savepoint inside an existing transaction.");
        }

        database.Execute(deferred ? "BEGIN DEFERRED" : "BEGIN IMMEDIATE");
    }

    public static SampleTransaction Begin(Database database, bool deferred = false) => new(database, deferred);

    public void Check(Database expected)
    {
        if (ended || !ReferenceEquals(database, expected))
        {
            throw new InvalidOperationException("Transaction is not active on this connection.");
        }
    }

    public void Commit()
    {
        Check(database);
        database.Execute("COMMIT");
        ended = true;
    }

    public void Rollback()
    {
        Check(database);
        database.Execute("ROLLBACK");
        ended = true;
    }

    public void Save(string name)
    {
        Check(database);
        database.Execute("SAVEPOINT " + Quote(name));
    }

    public void Rollback(string name)
    {
        Check(database);
        database.Execute("ROLLBACK TO " + Quote(name));
    }

    public void Release(string name)
    {
        Check(database);
        database.Execute("RELEASE " + Quote(name));
    }

    private static string Quote(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    public void Dispose()
    {
        // Some engine errors already roll back the transaction; do not issue a second ROLLBACK.
        if (!ended && !database.AutoCommit)
        {
            database.Execute("ROLLBACK");
        }

        ended = true;
    }
}
