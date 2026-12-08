using System.Text.Json;

namespace PumaDB.SqliteParityTests;

internal sealed class M19CrashProcessIdentity
{
    private readonly HashSet<(int Pid, long Started)> _instances = [];

    internal void Add(int pid, long started)
    {
        Assert.That(pid, Is.Positive);
        Assert.That(started, Is.Positive, "Missing OS process creation time");
        Assert.That(_instances.Add((pid, started)), Is.True, "Reused process instance");
    }

    internal void AddManaged(JsonElement receipt) => Add(receipt.GetProperty("ProcessId").GetInt32(),
        receipt.GetProperty("ProcessStartTimeUtcTicks").GetInt64());

    internal void AddWindowsNative(JsonElement receipt) => Add(receipt.GetProperty("pid").GetInt32(),
        receipt.GetProperty("creationTime100ns").GetInt64());
}
