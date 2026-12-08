using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Managed = PumaDB.Data.Sqlite;
using Reference = Microsoft.Data.Sqlite;

if (args is ["--temporal", var temporalEngine, var compatibility, var culture, _])
{
    AppContext.SetSwitch("Microsoft.Data.Sqlite.Pre10TimeZoneHandling", bool.Parse(compatibility));
    CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
    using DbConnection connection = temporalEngine == "reference"
        ? new Reference.SqliteConnection("Data Source=:memory:")
        : new Managed.SqliteConnection("Data Source=:memory:");
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT '2024-02-03T01:04:05.1234567+03:00','2024-02-03',2451545.0";
    using var reader = command.ExecuteReader(); reader.Read();
    DateTime date = reader.GetDateTime(0);
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        date = date.ToString("O", CultureInfo.InvariantCulture), kind = date.Kind.ToString(),
        offset = reader.GetFieldValue<DateTimeOffset>(0).ToString("O", CultureInfo.InvariantCulture),
        dateOnly = reader.GetFieldValue<DateOnly>(1).ToString("O", CultureInfo.InvariantCulture),
        julian = reader.GetDateTime(2).ToString("O", CultureInfo.InvariantCulture)
    }));
    return 0;
}
if (args is ["--nul-reference", var text])
{
    using var connection = new Reference.SqliteConnection("Data Source=:memory:"); connection.Open();
    using var command = connection.CreateCommand(); command.CommandText = text.Replace("<NUL>", "\0", StringComparison.Ordinal);
    Console.WriteLine("executing");
    Console.Out.Flush();
    Console.WriteLine(command.ExecuteScalar());
    return 0;
}
if (args is ["--stream-memory", var engine, var path, var rowLimit])
{
    using DbConnection connection = engine == "reference"
        ? new Reference.SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False")
        : new Managed.SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
    connection.Open();
    using var command = connection.CreateCommand(); command.CommandText = "SELECT id,payload FROM t ORDER BY id LIMIT " + int.Parse(rowLimit, CultureInfo.InvariantCulture);
    using var reader = command.ExecuteReader();
    long before = GC.GetTotalMemory(true), checksum = 0; int count = 0;
    while (reader.Read()) { checksum += reader.GetInt64(0) + reader.GetString(1).Length; count++; }
    long after = GC.GetTotalMemory(true);
    Console.WriteLine(JsonSerializer.Serialize(new { count, checksum, retainedGrowth = after - before }));
    return 0;
}
if (args is ["--pool-resources", var poolDirectory])
{
    Directory.CreateDirectory(poolDirectory);
    using var process = Process.GetCurrentProcess();
    int Handles()
    {
        // Process.HandleCount returns zero on macOS. /dev/fd exposes this
        // process's real descriptors on macOS and Linux, including WAL files.
        if (!OperatingSystem.IsWindows()) return Directory.GetFileSystemEntries("/dev/fd").Length;
        process.Refresh();
        return process.HandleCount;
    }
    long Memory() { GC.Collect(); GC.WaitForPendingFinalizers(); return GC.GetTotalMemory(true); }
    void Churn(int start, int count)
    {
        for (int i = start; i < start + count; i++)
        {
            using var connection = new Managed.SqliteConnection($"Data Source={Path.Combine(poolDirectory, i + ".db")}");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE t(x); INSERT INTO t VALUES(1)";
            command.ExecuteNonQuery();
        }
    }

    // Load the engine/JIT paths before measuring the plateau. Each later phase
    // exceeds the 32-key limit several times and writes a real WAL database.
    Churn(0, 64);
    Managed.SqliteConnection.ClearAllPools();
    long baselineMemory = Memory();
    int baselineHandles = Handles();
    Churn(64, 128);
    long firstMemory = Memory();
    int firstHandles = Handles();
    Churn(192, 128);
    long secondMemory = Memory();
    int secondHandles = Handles();
    Managed.SqliteConnection.ClearAllPools();
    long clearedMemory = Memory();
    int clearedHandles = Handles();
    Console.WriteLine(JsonSerializer.Serialize(new
    {
        baselineMemory, baselineHandles, firstMemory, firstHandles,
        secondMemory, secondHandles, clearedMemory, clearedHandles
    }));
    return 0;
}
Console.Error.WriteLine("Usage: --nul-reference SQL-WITH-<NUL> | --stream-memory reference|provider PATH | --pool-resources DIRECTORY");
return 2;
