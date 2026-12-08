using System.Data.Common;

namespace PumaDB.Testing;

/// <summary>Test-only settings for disposable logical fixtures, never production defaults.</summary>
public static class TestSynchronous
{
    public const string EnvironmentVariable = "PUMADB_TEST_SYNC_MODE";
    public static string Mode => ParseMode(Environment.GetEnvironmentVariable(EnvironmentVariable));
    public static string ParseMode(string? value) => value switch
    {
        null or "default" => "default",
        "fullsync" => "fullsync",
        _ => throw new InvalidOperationException("Unknown test synchronization mode: " + value)
    };

    public static bool Apply(DbConnection connection, bool applicable, string? mode = null)
    {
        mode = mode is null ? Mode : ParseMode(mode);
        if (!applicable || mode == "fullsync") return false;
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA synchronous=NORMAL";
        command.ExecuteNonQuery();
        command.CommandText = "PRAGMA synchronous";
        if (Convert.ToInt64(command.ExecuteScalar()) != 1)
            throw new InvalidOperationException("Logical test fixture did not apply synchronous=NORMAL.");
        return true;
    }
}
