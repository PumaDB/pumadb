using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PumaDB.ProviderReference;

var options = new JsonSerializerOptions { WriteIndented = true };
if (args is ["--api", var output])
{
    File.WriteAllText(output, JsonSerializer.Serialize(ApiContract.Capture(typeof(SqliteConnection).Assembly, "Microsoft.Data.Sqlite"), options) + "\n");
}
else if (args is ["--environment", var environmentOutput])
{
    using var connection = new SqliteConnection("Data Source=:memory:");
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = "PRAGMA compile_options";
    using var reader = command.ExecuteReader();
    var compileOptions = new List<string>();
    while (reader.Read()) compileOptions.Add(reader.GetString(0));
    reader.Close();
    command.CommandText = "SELECT sqlite_source_id()";
    var value = new
    {
        Provider = typeof(SqliteConnection).Assembly.FullName,
        Runtime = RuntimeInformation.FrameworkDescription,
        Platform = RuntimeInformation.OSDescription,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        NativeVersion = connection.ServerVersion,
        NativeSourceId = command.ExecuteScalar(),
        CompileOptions = compileOptions
    };
    File.WriteAllText(environmentOutput, JsonSerializer.Serialize(value, options) + "\n");
}
else if (args is ["--inventory", var root, var inventoryOutput])
{
    var entries = TestInventory.Capture(root);
    File.WriteAllText(inventoryOutput, JsonSerializer.Serialize(entries, options) + "\n");
    Console.WriteLine($"{entries.Length} methods / {entries.Sum(e => e.Cases.Length)} expanded cases");
}
else if (args is ["--callbacks", var callbackRoot, var callbackOutput])
{
    CallbackGenerator.Generate(callbackRoot, callbackOutput);
}
else if (args is ["--port-feature-tests", var portRoot, var portOutput])
{
    TestPorter.Port(portRoot, portOutput);
}
else if (args is ["--port-remaining-tests", var remainingRoot, var remainingOutput])
{
    TestPorter.Port(remainingRoot, remainingOutput, remaining: true);
}
else if (args is ["--name-cases", var casePath])
{
    TestPorter.NameCases(casePath);
}
else
{
    Console.Error.WriteLine("Usage: --api OUTPUT | --environment OUTPUT");
    return 2;
}
return 0;
