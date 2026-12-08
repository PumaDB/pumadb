using System.Data.Common;
using System.Text.Json;
using PumaDB.Data.Sqlite;

return SampleDirectory.Run(args, data =>
{
    var builder = new SqliteConnectionStringBuilder
    {
        DataSource = data.DatabasePath,
        Pooling = true,
        ForeignKeys = true
    };

    try
    {
        using var connection = new SqliteConnection(builder.ConnectionString);
        connection.Open();
        Execute(connection, "PRAGMA synchronous=" + (int)data.Durability);
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS Documents(Id INTEGER PRIMARY KEY, Name TEXT, Content BLOB);
            DELETE FROM Documents;
            """);

        using (var transaction = connection.BeginTransaction())
        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO Documents VALUES($id,$name,zeroblob(4096))";
            insert.Parameters.AddWithValue("$id", 1L);
            insert.Parameters.AddWithValue("$name", "provider guide");
            insert.Prepare();
            insert.ExecuteNonQuery();
            transaction.Commit();
        }

        // Fixed-size BLOB streams update a range without replacing the value.
        using (var content = new SqliteBlob(connection, "Documents", "Content", 1))
        {
            content.Write("PumaDB"u8);
        }

        connection.CreateFunction<string, string>("label", value => value.ToUpperInvariant());
        string name;
        using (var query = connection.CreateCommand())
        {
            query.CommandText = "SELECT label(Name) FROM Documents ORDER BY Id";
            using var reader = query.ExecuteReader();
            if (!reader.Read()) throw new InvalidOperationException("Missing document");
            name = reader.GetString(0);
        }

        int duplicateCode;
        try
        {
            Execute(connection, "INSERT INTO Documents(Id) VALUES(1)");
            throw new InvalidOperationException("Expected a duplicate-key error");
        }
        catch (SqliteException error) when (error.SqliteErrorCode == 19)
        {
            duplicateCode = error.SqliteExtendedErrorCode;
        }

        // Generic ADO.NET clients change the factory registration, then keep
        // using DbConnection/DbCommand. Microsoft-specific binaries need rebuilding.
        DbProviderFactories.RegisterFactory("PumaDB.Data.Sqlite", SqliteFactory.Instance);
        using DbConnection generic = DbProviderFactories.GetFactory("PumaDB.Data.Sqlite").CreateConnection()!;
        generic.ConnectionString = builder.ConnectionString;
        generic.Open();
        using DbCommand count = generic.CreateCommand();
        count.CommandText = "SELECT count(*) FROM Documents";

        Console.WriteLine(JsonSerializer.Serialize(new
        {
            name,
            documents = (long)count.ExecuteScalar()!,
            duplicateCode,
            synchronous = (int)data.Durability
        }));
    }
    finally
    {
        // A real application normally leaves pools alive. This console sample
        // releases them before its temporary directory is removed.
        SqliteConnection.ClearAllPools();
    }
});

static void Execute(DbConnection connection, string sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    command.ExecuteNonQuery();
}
