using System.Data.Common;
using PumaDB.Data.Sqlite;

// Copied unchanged into an isolated package-only project for JIT, trimming,
// single-file and NativeAOT qualification on each supported host.
string directory = Path.Combine(Path.GetTempPath(), "pumadb-provider-package-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var builder = new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, "main.db"), Pooling = true };
    using var connection = new SqliteConnection(builder.ToString());
    await connection.OpenAsync();
    void Execute(string sql)
    {
        using var command = connection.CreateCommand(); command.CommandText = sql; command.ExecuteNonQuery();
    }
    object? Scalar(string sql)
    {
        using var command = connection.CreateCommand(); command.CommandText = sql; return command.ExecuteScalar();
    }
    Execute("PRAGMA synchronous=FULL;CREATE TABLE t(id INTEGER PRIMARY KEY,v TEXT,b BLOB);INSERT INTO t VALUES(1,'initial',zeroblob(65536))");
    using (var transaction = await connection.BeginTransactionAsync())
    {
        await transaction.SaveAsync("s");
        using var update = connection.CreateCommand(); update.Transaction = (SqliteTransaction)transaction;
        update.CommandText = "UPDATE t SET v=$v WHERE id=$id";
        update.Parameters.AddWithValue("$v", "hé😀"); update.Parameters.AddWithValue("$id", 1L); update.Prepare();
        if (await update.ExecuteNonQueryAsync() != 1) throw new Exception("Update failed");
        await transaction.ReleaseAsync("s"); await transaction.CommitAsync();
    }
    connection.CreateFunction<long, long>("twice", value => value * 2, isDeterministic: true);
    connection.CreateFunction("sum_args", (object?[] values) => values.Sum(value => Convert.ToInt64(value)));
    connection.CreateFunction("stateful", 7L, (long state, long value) => state + value);
    connection.CreateAggregate<long, long>("total", 0L, (sum, value) => sum + value);
    connection.CreateAggregate<long, long, string>("total_text", 0L, (sum, value) => sum + value, sum => sum.ToString());
    connection.CreateCollation("APP_ORDER", StringComparer.Ordinal.Compare);
    if ((long)Scalar("SELECT twice(21)")! != 42 || (long)Scalar("SELECT stateful(35)")! != 42
        || (long)Scalar("SELECT sum_args(20,22)")! != 42 || (long)Scalar("SELECT total(id) FROM t")! != 1
        || (string)Scalar("SELECT total_text(id) FROM t")! != "1"
        || (string)Scalar("SELECT v FROM t ORDER BY v COLLATE APP_ORDER")! != "hé😀") throw new Exception("Callback mismatch");
    using (var blob = new SqliteBlob(connection, "t", "b", 1))
    {
        blob.Position = 32768; blob.Write(new byte[] { 1, 2, 3 }); blob.Reopen(1);
        blob.Position = 32768; if (blob.ReadByte() != 1) throw new Exception("BLOB mismatch");
    }
    using (var command = connection.CreateCommand())
    {
        command.CommandText = "SELECT $g,$d,$t,v,b FROM t;SELECT 43";
        Guid guid = Guid.Parse("00000000-0000-0000-0000-000000000042");
        command.Parameters.AddWithValue("$g", guid);
        command.Parameters.AddWithValue("$d", new DateOnly(2026, 11, 2));
        command.Parameters.AddWithValue("$t", 1.25m);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync() || reader.GetFieldValue<Guid>(0) != guid
            || reader.GetFieldValue<DateOnly>(1) != new DateOnly(2026, 11, 2)
            || reader.GetDecimal(2) != 1.25m || reader.GetString(3) != "hé😀") throw new Exception("Conversion mismatch");
        using var stream = reader.GetStream(4);
        var bytes = new byte[4096]; long count = 0;
        for (int read; (read = stream.Read(bytes)) != 0;) count += read;
        if (count != 65536 || !await reader.NextResultAsync() || !await reader.ReadAsync()
            || await reader.GetFieldValueAsync<long>(0) != 43) throw new Exception("Reader mismatch");
    }
    using (var destination = new SqliteConnection($"Data Source={directory}/backup.db;Pooling=False"))
    {
        destination.Open(); connection.BackupDatabase(destination);
        using var check = destination.CreateCommand(); check.CommandText = "PRAGMA integrity_check";
        if ((string)check.ExecuteScalar()! != "ok") throw new Exception("Backup integrity");
    }
    DbProviderFactories.RegisterFactory("PumaDB", SqliteFactory.Instance);
    using DbConnection generic = DbProviderFactories.GetFactory("PumaDB").CreateConnection()!;
    generic.ConnectionString = builder.ToString(); generic.Open();
    using DbCommand query = generic.CreateCommand(); query.CommandText = "SELECT count(*) FROM t";
    if ((long)query.ExecuteScalar()! != 1) throw new Exception("Factory mismatch");
    Console.WriteLine("Provider package: value=42; callbacks=6; bytes=65536");
}
finally
{
    SqliteConnection.ClearAllPools();
    Directory.Delete(directory, true);
}
