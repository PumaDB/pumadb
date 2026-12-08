using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.Api;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SamplesTests;

[TestFixture, NonParallelizable]
public sealed class SampleTests
{
    private static string Root
    {
        get
        {
            for (var path = new DirectoryInfo(AppContext.BaseDirectory); path is not null; path = path.Parent)
                if (File.Exists(Path.Combine(path.FullName, "PumaDB.slnx"))) return path.FullName;
            throw new DirectoryNotFoundException("Run from a source checkout containing PumaDB.slnx.");
        }
    }
    private static JsonArray Catalog => JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "samples/catalog.json")))!["samples"]!.AsArray();
    private static JsonObject Sample(string id) => Catalog.Single(s => s!["id"]!.GetValue<string>() == id)!.AsObject();
    public static IEnumerable<string> All => Catalog.Select(s => s!["id"]!.GetValue<string>());
    public static IEnumerable<string> WithCli => Catalog.Where(s => s!["cli"]!.GetValue<bool>()).Select(s => s!["id"]!.GetValue<string>());
    public static IEnumerable<TestCaseData> Modes => WithCli.SelectMany(id => new[] { "normal", "full" }.Select(mode => new TestCaseData(id, mode)));
#if DEBUG
    private const string Configuration = "Debug";
#else
    private const string Configuration = "Release";
#endif

    [TestCaseSource(nameof(All))]
    public async Task DefaultConsoleDemo(string id)
    {
        var output = await Run(id);
        Expect(output, Sample(id), "full");
        string deps = File.ReadAllText(Binary(id, ".deps.json"));
        Assert.That(deps, Does.Not.Contain("SQLitePCL").And.Not.Contain("Microsoft.Data.Sqlite").And.Not.Contain("EntityFrameworkCore").And.Not.Contain("Dapper/"));
    }

    [TestCaseSource(nameof(Modes))]
    public async Task PersistReopenRerunAndReset(string id, string mode)
    {
        using var directory = new TestDirectory();
        string path = Path.Combine(directory.Path, "données sample space");
        var sample = Sample(id);
        string[] options = ["--data-dir", path, "--durability", mode];
        Expect(await Run(id, options), sample, mode);
        VerifyFiles(sample, path);
        Expect(await Run(id, options), sample, mode);
        VerifyFiles(sample, path);
        string sentinel = Path.Combine(path, "keep.txt");
        File.WriteAllText(sentinel, "unrelated file in an already-owned directory");
        Expect(await Run(id, [.. options, "--reset"]), sample, mode);
        VerifyFiles(sample, path);
        Assert.That(File.ReadAllText(sentinel), Is.EqualTo("unrelated file in an already-owned directory"));
    }

    [TestCaseSource(nameof(WithCli))]
    public async Task HelpInvalidArgumentsAndDirectoryOwnership(string id)
    {
        using var directory = new TestDirectory();
        string unused = Path.Combine(directory.Path, "unused");
        var help = await Run(id, "--data-dir", unused, "--help");
        Assert.That(help.Code, Is.Zero, help.Error);
        Assert.That(help.Output, Does.Contain("Usage:").And.Contain("--durability"));
        Assert.That(Directory.Exists(unused), Is.False, "Help must not create storage.");
        foreach (string[] arguments in new[] { new[] { "--unknown" }, new[] { "--data-dir" }, new[] { "--durability", "invalid" } })
        {
            var failed = await Run(id, arguments);
            Assert.That(failed.Code, Is.EqualTo(1), failed.Output);
            Assert.That(failed.Error, Does.Contain("ArgumentException"));
        }
        string unrelated = Path.Combine(directory.Path, "unrelated");
        Directory.CreateDirectory(unrelated);
        byte[] sentinel = [1, 2, 3, 0, 255];
        File.WriteAllBytes(Path.Combine(unrelated, "main.db"), sentinel);
        var rejected = await Run(id, "--data-dir", unrelated, "--reset");
        Assert.That(rejected.Code, Is.EqualTo(1));
        Assert.That(rejected.Error, Does.Contain("not owned"));
        Assert.That(File.ReadAllBytes(Path.Combine(unrelated, "main.db")), Is.EqualTo(sentinel));
        File.WriteAllText(Path.Combine(unrelated, ".pumadb-sample"), "SomeOtherSample");
        rejected = await Run(id, "--data-dir", unrelated, "--reset");
        Assert.That(rejected.Code, Is.EqualTo(1));
        Assert.That(File.ReadAllBytes(Path.Combine(unrelated, "main.db")), Is.EqualTo(sentinel));
    }

    [TestCase("normal"), TestCase("full")]
    public async Task EnterpriseWorkflowCommandsArePersistentAndIdempotent(string mode)
    {
        using var directory = new TestDirectory();
        string[] options = ["--data-dir", directory.Path, "--durability", mode];
        async Task<JsonNode> Command(string command)
        {
            var result = await Run("EnterpriseOrders", [command, .. options]);
            Assert.That(result.Code, Is.Zero, result.Error);
            return JsonNode.Parse(result.Output)!;
        }
        await Command("migrate");
        var reserved = await Command("reserve-day");
        Assert.That(reserved["report"]!["audit"]!.GetValue<int>(), Is.EqualTo(3));
        await Command("ship-first"); await Command("pay-first"); await Command("cancel-second");
        var dispatched = await Command("dispatch");
        AssertJson(Sample("EnterpriseOrders")["expected"]!["report"], dispatched["report"], "day report");
        var replay = await Command("dispatch");
        AssertJson(dispatched["report"], replay["report"], "replayed dispatch");
        await Command("settle"); await Command("cancel-pending");
        var completed = await Command("dispatch");
        AssertJson(JsonNode.Parse("[[1,\"paid\",2500,3],[2,\"cancelled\",750,2],[3,\"cancelled\",3750,2]]"), completed["report"]!["orders"], "finished orders");
        AssertJson(JsonNode.Parse("[[1,18,0,18],[2,10,0,10]]"), completed["report"]!["stock"], "released stock");
        AssertJson(JsonNode.Parse("[[1,0,0],[2,0,0]]"), completed["report"]!["invariants"], "stock reconciliation");
        Assert.That(completed["report"]!["delivered"]!.GetValue<int>(), Is.EqualTo(8));
        await Command("settle"); await Command("cancel-pending");
        var unchanged = await Command("report");
        AssertJson(completed["report"], unchanged["report"], "idempotent payment/cancellation");
        await Command("backup");
        using var backup = Database.Open(Path.Combine(directory.Path, "backup.db"), new() { Storage = new() { ReadOnly = true, Create = false } });
        Assert.That(backup.Query("SELECT count(*) FROM Inbox")[0][0].ToInteger(), Is.EqualTo(8));
        Assert.That(backup.Query("PRAGMA integrity_check")[0][0].GetText(), Is.EqualTo("ok"));
    }

    [TestCase("normal"), TestCase("full")]
    public async Task ProjectTrackerCommandsRetainProgress(string mode)
    {
        using var directory = new TestDirectory();
        async Task<JsonNode> Command(string command)
        {
            var result = await Run("ProjectTracker", command, "--data-dir", directory.Path, "--durability", mode);
            Assert.That(result.Code, Is.Zero, result.Error);
            return JsonNode.Parse(result.Output)!;
        }
        var before = await Command("report");
        AssertJson(JsonNode.Parse("[[\"Release\",0,3]]"), before["progress"], "initial progress");
        await Command("complete"); await Command("complete");
        var report = await Command("search");
        AssertJson(Sample("ProjectTracker")["expected"]!["tasks"], report["tasks"], "completed task");
        AssertJson(JsonNode.Parse("[[\"Release\",1,3]]"), report["progress"], "progress");
        Assert.That(report["activity"]!.GetValue<int>(), Is.EqualTo(1));
    }

    [Test]
    public void CatalogAccountsForEveryProjectAndEveryAlternativeSample()
    {
        var ids = All.ToArray();
        Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
        var projects = Directory.EnumerateFiles(Path.Combine(Root, "samples"), "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension).Order().ToArray();
        Assert.That(ids.Order().ToArray(), Is.EqualTo(projects));
        foreach (string id in ids)
            Assert.That(File.Exists(Path.Combine(Root, "samples", id, "README.md")), Is.True, id);
        var review = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "samples/porting-review.json")))!["samples"]!.AsArray();
        Assert.That(review.Count, Is.EqualTo(23));
        Assert.That(review.Select(s => s!["id"]!.GetValue<string>()).Distinct().Count(), Is.EqualTo(23));
        foreach (var item in review)
        {
            string status = item!["status"]!.GetValue<string>();
            Assert.That(status, Is.AnyOf("ported", "excluded"));
            Assert.That(item["reason"]!.GetValue<string>(), Is.Not.Empty);
            Assert.That(item["sourceSha256"]!.AsObject(), Is.Not.Empty);
            if (status == "ported") Assert.That(ids, Does.Contain(item["id"]!.GetValue<string>()));
            else Assert.That(ids, Does.Not.Contain(item["id"]!.GetValue<string>()));
        }
        Assert.That(Catalog.Count(s => s!["origin"]!.GetValue<string>() == "ported"), Is.EqualTo(19));
        Assert.That(Catalog.Count(s => s!["origin"]!.GetValue<string>() == "new"), Is.EqualTo(7));
    }

    private static void Expect(ProcessResult result, JsonObject sample, string mode)
    {
        Assert.That(result.Code, Is.Zero, $"{sample["id"]}: {result.Error}\n{result.Output}");
        if (sample["text"] is { } text) { Assert.That(result.Output.Trim(), Is.EqualTo(text.GetValue<string>())); return; }
        var expected = sample["expected"]!.DeepClone();
        if (expected.AsObject().ContainsKey("synchronous")) expected["synchronous"] = mode == "full" ? 2 : 1;
        AssertJson(expected, JsonNode.Parse(result.Output), sample["id"]!.GetValue<string>());
    }

    private static void VerifyFiles(JsonObject sample, string directory)
    {
        if (sample["storage"]!.GetValue<string>() != "file") return;
        foreach (string filename in sample["checks"]!.AsArray().Select(c => c!["database"]?.GetValue<string>() ?? "main.db").Append("main.db").Distinct())
        {
            string path = Path.Combine(directory, filename);
            Assert.That(File.Exists(path), Is.True, path);
            using var database = Database.Open(path, new() { ForeignKeys = true, Storage = new() { ReadOnly = true, Create = false } });
            Assert.That(database.Query("PRAGMA integrity_check").Select(r => r[0].GetText()).ToArray(), Is.EqualTo(new[] { "ok" }), path);
            Assert.That(database.Query("PRAGMA foreign_key_check"), Is.Empty, path);
            foreach (var check in sample["checks"]!.AsArray().Where(c => (c!["database"]?.GetValue<string>() ?? "main.db") == filename))
            {
                var rows = database.Query(check!["sql"]!.GetValue<string>()).Select(r => r.Select(Value).ToArray()).ToArray();
                AssertJson(check["rows"], JsonSerializer.SerializeToNode(rows), path + ": " + check["sql"]);
            }
        }
    }
    private static object? Value(SqlValue value) => value.Type switch
    {
        StorageClass.Null => null, StorageClass.Integer => value.ToInteger(), StorageClass.Real => value.ToReal(),
        StorageClass.Text => value.GetText(), StorageClass.Blob => value.Bytes.ToArray(), _ => throw new InvalidOperationException()
    };

    private static void AssertJson(JsonNode? expected, JsonNode? actual, string context)
    {
        if (expected is JsonObject obj)
        {
            Assert.That(actual, Is.TypeOf<JsonObject>(), context);
            foreach (var (key, value) in obj)
            {
                Assert.That(actual!.AsObject().ContainsKey(key), Is.True, context + "." + key);
                AssertJson(value, actual[key], context + "." + key);
            }
        }
        else if (expected is JsonArray array)
        {
            Assert.That(actual, Is.TypeOf<JsonArray>(), context);
            Assert.That(actual!.AsArray().Count, Is.EqualTo(array.Count), context);
            for (int i = 0; i < array.Count; i++) AssertJson(array[i], actual[i], context + $"[{i}]");
        }
        else if (expected?.GetValueKind() == JsonValueKind.Number && actual?.GetValueKind() == JsonValueKind.Number)
            Assert.That(decimal.Parse(actual.ToJsonString(), CultureInfo.InvariantCulture), Is.EqualTo(decimal.Parse(expected.ToJsonString(), CultureInfo.InvariantCulture)), context);
        else Assert.That(JsonNode.DeepEquals(expected, actual), Is.True, context + $": expected {expected}, actual {actual}");
    }

    private static string Binary(string id, string extension = ".dll") => Path.Combine(Root, "samples", id, "bin", Configuration, "net10.0", id + extension);
    private static async Task<ProcessResult> Run(string id, params string[] args)
    {
        string binary = Binary(id);
        Assert.That(File.Exists(binary), Is.True, "Build the sample test project first: " + binary);
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add(binary);
        foreach (string arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(), error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true); await process.WaitForExitAsync();
            Assert.Fail($"{id} timed out.\n{await output}\n{await error}");
        }
        return new(process.ExitCode, await output, await error);
    }
    private sealed record ProcessResult(int Code, string Output, string Error);
    private sealed class TestDirectory : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "pumadb-sample-tests-" + Guid.NewGuid().ToString("N"));
        internal TestDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
