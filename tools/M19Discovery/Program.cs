using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using NUnit.Framework.Api;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

// Use NUnit's actual builder, including every TestCaseSource expansion and
// LiteralTestCaseSourceAttribute. Stream names to a file instead of spending
// minutes rendering half a million individual VSTest console messages.
if (args.Length != 2) throw new ArgumentException("Expected test assembly and output JSONL paths.");
string assemblyPath = Path.GetFullPath(args[0]);
string outputPath = Path.GetFullPath(args[1]);
var resolver = new AssemblyDependencyResolver(assemblyPath);
AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    string? path = resolver.ResolveAssemblyToPath(name);
    return path is null ? null : AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
};
var runner = new NUnitTestAssemblyRunner(new DefaultTestAssemblyBuilder());
var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
// Match the adapter's discovery context so fixture initializers resolve their
// copied JSON expectations beside the test assembly, not beside this tool.
TestExecutionContext.CurrentContext.CurrentTest = new TestAssembly(assembly, assemblyPath);
runner.Load(assembly, new Dictionary<string, object>());
long count = 0;
List<string> invalid = [];
using (var stream = new StreamWriter(new FileStream(outputPath, FileMode.CreateNew)))
{
    void Visit(ITest test)
    {
        if (test.IsSuite)
        {
            foreach (var child in test.Tests) Visit(child);
            return;
        }
        stream.WriteLine(JsonSerializer.Serialize(new { name = test.Name, fullName = test.FullName,
            state = test.RunState.ToString(), reason = test.Properties.Get("_SKIPREASON")?.ToString(),
            categories = test.Properties["Category"].Cast<object>().Select(value => value.ToString()).ToArray() }));
        count++;
        if (test.RunState == RunState.NotRunnable) invalid.Add(test.FullName);
    }
    Visit(runner.LoadedTest!);
}
using var assemblyFile = File.OpenRead(assemblyPath);
using var outputFile = File.OpenRead(outputPath);
File.WriteAllText(outputPath + ".summary.json", JsonSerializer.Serialize(new
{
    complete = invalid.Count == 0,
    assembly = assemblyPath,
    assemblySha256 = Convert.ToHexStringLower(SHA256.HashData(assemblyFile)),
    outputSha256 = Convert.ToHexStringLower(SHA256.HashData(outputFile)),
    tests = count,
    invalid
}, new JsonSerializerOptions { WriteIndented = true }) + "\n");
Console.WriteLine($"Discovered {count} NUnit test cases; {invalid.Count} not runnable.");
return invalid.Count == 0 ? 0 : 1;
