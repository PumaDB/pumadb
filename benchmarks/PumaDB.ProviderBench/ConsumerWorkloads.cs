using System.Data;
using System.Data.Common;
using Dapper;

internal static class ConsumerWorkloads
{
    internal static void Run(DbConnection connection, Action<string, int, Func<long>> measure)
    {
        measure("consumer-dapper-point", 1000, () => connection.QuerySingle<long>("SELECT id FROM t WHERE id=@id", new { id = 500 }));
        measure("consumer-dapper-stream-1000", 50, () =>
        {
            long sum = 0;
            foreach (long value in connection.Query<long>("SELECT id FROM t ORDER BY id", buffered: false)) sum += value;
            if (sum != 500500) throw new InvalidOperationException("Dapper result mismatch");
            return sum;
        });
        using var command = connection.CreateCommand(); command.CommandText = "SELECT id,v FROM t ORDER BY id";
        measure("consumer-datatable-1000", 20, () =>
        {
            using var reader = command.ExecuteReader();
            using var table = new DataTable(); table.Load(reader);
            if (table.Rows.Count != 1000) throw new InvalidOperationException("DataTable result mismatch");
            return (long)table.Rows[999][0];
        });
    }

    internal static void RunAsync(string engine, Action<string, int, Func<long>> measure)
    {
        if (engine == "direct") return; // No equivalent task-shaped direct engine API.
        DbConnection New() => engine == "reference" ? new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            : new PumaDB.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        using var connection = New(); connection.Open();
        using var command = connection.CreateCommand(); command.CommandText = "SELECT 42"; command.Prepare();
        measure("async-control-scalar-sync", 5000, () => (long)command.ExecuteScalar()!);
        measure("async-scalar", 5000, () => (long)command.ExecuteScalarAsync().GetAwaiter().GetResult()!);
        measure("async-reader-base", 5000, () =>
        {
            using var reader = command.ExecuteReaderAsync().GetAwaiter().GetResult();
            if (!reader.ReadAsync().GetAwaiter().GetResult()) throw new InvalidOperationException();
            return reader.GetFieldValueAsync<long>(0).GetAwaiter().GetResult();
        });
        measure("async-reader-typed", 5000, () =>
        {
            using DbDataReader reader = engine == "reference"
                ? ((Microsoft.Data.Sqlite.SqliteCommand)command).ExecuteReaderAsync().GetAwaiter().GetResult()
                : ((PumaDB.Data.Sqlite.SqliteCommand)command).ExecuteReaderAsync().GetAwaiter().GetResult();
            if (!reader.ReadAsync().GetAwaiter().GetResult()) throw new InvalidOperationException();
            return reader.GetInt64(0);
        });
        measure("async-open-memory", 250, () =>
        {
            using var opened = New(); opened.OpenAsync().GetAwaiter().GetResult();
            opened.DisposeAsync().GetAwaiter().GetResult(); return 1;
        });
    }
}
