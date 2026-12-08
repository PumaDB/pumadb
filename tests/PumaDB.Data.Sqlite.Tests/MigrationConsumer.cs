using System.Data;
using System.Data.Common;
#if REFERENCE_CONSUMER
using Provider = Microsoft.Data.Sqlite;
namespace PumaDB.ProviderMigration.Reference;
#else
using Provider = PumaDB.Data.Sqlite;
namespace PumaDB.ProviderMigration.Managed;
#endif

// This consumer body is compiled unchanged against both packages. Only the
// namespace alias and target assembly differ; neither side can resolve the other.
public static class Consumer
{
    public static async Task<string> Run()
    {
        var builder = new Provider.SqliteConnectionStringBuilder { DataSource = ":memory:", Pooling = false, DefaultTimeout = 7 };
        using var connection = new Provider.SqliteConnection(builder.ConnectionString);
        await connection.OpenAsync();
        connection.CreateFunction<long, long>("twice", value => value * 2, isDeterministic: true);
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);
        using var command = new Provider.SqliteCommand("SELECT twice($value)", connection, transaction);
        Provider.SqliteParameter parameter = command.Parameters.Add("$value", Provider.SqliteType.Integer);
        parameter.Value = 21L;
        command.Prepare();
        using Provider.SqliteDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.Default, CancellationToken.None);
        if (!await reader.ReadAsync()) throw new InvalidOperationException("Missing row");
        string result = reader.GetInt64(0).ToString();
        reader.Close(); transaction.Commit();
        DbProviderFactory factory = Provider.SqliteFactory.Instance;
        using DbConnection baseConnection = factory.CreateConnection()!;
        baseConnection.ConnectionString = builder.ConnectionString; baseConnection.Open();
        using DbCommand baseCommand = baseConnection.CreateCommand(); baseCommand.CommandText = "SELECT 1";
        using DbDataReader baseReader = baseCommand.ExecuteReader();
        if (!baseReader.Read() || baseReader.GetInt64(0) != 1) throw new InvalidOperationException("Base dispatch failed");
        return result;
    }
}
