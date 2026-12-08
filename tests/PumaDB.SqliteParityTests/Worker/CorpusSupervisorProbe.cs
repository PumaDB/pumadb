using System.Text.Json;

namespace PumaDB.SqliteParity;

// Intentional child-process failures exercise the supervisor itself. These
// commands are test-worker-only and can never count as corpus coverage.
internal static class CorpusSupervisorProbe
{
    internal static void Run(string behavior, string output)
    {
        Directory.CreateDirectory(output);
        if (behavior == "missing") return;
        File.WriteAllText(Path.Combine(output, "summary.json"), JsonSerializer.Serialize(new
        { complete = true, processed = behavior == "count" ? 0 : 1, clean = behavior != "leak", pid = Environment.ProcessId }));
        if (behavior == "crash") Environment.Exit(7);
        if (behavior == "hang") Thread.Sleep(Timeout.Infinite);
    }
}
