using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.SqliteParity;

namespace PumaDB.SqliteParityTests;

internal static class AdmissionLanes
{
    internal static readonly Dictionary<string,string> Skipped = JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/SkippedTests.json")))!;
    private static readonly Dictionary<string, (string Category, int Shards, string Family)> Owners = Load();
    private static Dictionary<string, (string, int, string)> Load()
    {
        string folder = Path.Combine(Oracle.Root, "tests/PumaDB.SqliteParityTests/Upstream");
        using var policy = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "admission-policy.json")));
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "cases.json")));
        var owners = new Dictionary<string, (string, int, string)>(StringComparer.Ordinal);
        foreach (var port in ledger.RootElement.GetProperty("cases").EnumerateArray())
        {
            string lane = policy.RootElement.GetProperty("aliases").GetProperty(port.GetProperty("lane").GetString()!).GetString()!;
            var limits = policy.RootElement.GetProperty("lanes").GetProperty(lane);
            owners.Add(port.GetProperty("managedTest").GetString()!, (limits.GetProperty("category").GetString()!, limits.GetProperty("shards").GetInt32(), Path.GetFileNameWithoutExtension(port.GetProperty("managedFile").GetString()!)));
        }
        return owners;
    }
    internal static TestCaseData Case(TestCaseData data, string name, Scenario? scenario = null)
    {
        var (category, shards, family) = Owners[name];
        data.SetCategory(family);
        if (Skipped.TryGetValue(name, out var reason)) data.Ignore(reason);
        if (scenario is not null && (scenario.Backend == "macos") != (category == "SqliteMac"))
            throw new InvalidDataException("Scenario backend disagrees with admission lane: " + name);
        uint shard = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(name))) % (uint)shards;
        if (category == "SqliteMac" && OperatingSystem.IsLinux())
            data.SetCategory("SqliteLinux").SetCategory("SqliteLinuxShard" + shard.ToString("D2"));
        return data.SetName(name).SetCategory(category).SetCategory(category + "Shard" + shard.ToString("D2"));
    }
}
