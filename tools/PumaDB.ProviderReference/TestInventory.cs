using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PumaDB.ProviderReference;

public static class TestInventory
{
    private static readonly string[] Framework = ["NET10_0", "NET10_0_OR_GREATER", "NET8_0_OR_GREATER", "NET6_0_OR_GREATER", "NET5_0_OR_GREATER", "NETCOREAPP"];
    private static readonly string[] Backends = ["E_SQLITE3", "E_SQLCIPHER", "E_SQLITE3MC", "WINSQLITE3", "SQLITE3"];
    public sealed record Entry(string Id, string Source, int Line, string MethodSha256, string Owner, string Disposition,
        string[] Profiles, string[] Attributes, string[] Cases);

    public static Entry[] Capture(string root)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        string testRoot = Path.Combine(root, "vendor/microsoft-data-sqlite/10.0.14/test/Microsoft.Data.Sqlite.Tests");
        foreach (var path in Directory.GetFiles(testRoot, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        foreach (var backend in Backends)
        {
            var source = File.ReadAllText(path);
            var tree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp14, preprocessorSymbols: [.. Framework, backend]));
            var syntax = tree.GetRoot();
            foreach (var method in syntax.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var attributes = method.AttributeLists.SelectMany(a => a.Attributes).ToArray();
                if (!attributes.Any(a => a.Name.ToString() is "Fact" or "Theory" or "Test" or "TestCase" or "TestCaseSource")) continue;
                var parent = method.Ancestors().OfType<TypeDeclarationSyntax>().First();
                string id = "upstream/" + parent.Identifier.ValueText + "." + method.Identifier.ValueText;
                if (entries.TryGetValue(id, out var existing))
                {
                    entries[id] = existing with { Profiles = [.. existing.Profiles, backend] };
                    continue;
                }
                var cases = new List<string>();
                foreach (var attr in attributes)
                {
                    if (attr.Name.ToString() is "InlineData" or "TestCase") cases.Add(attr.ArgumentList!.ToString());
                    if (attr.Name.ToString() is "MemberData" or "TestCaseSource")
                    {
                        string member = attr.ArgumentList!.Arguments[0].Expression.ToString().Replace("nameof(", "").TrimEnd(')').Trim('"');
                        cases.AddRange(Expand(parent, member));
                    }
                }
                if (cases.Count == 0) cases.Add("()");
                var (owner, disposition) = Classify(parent.Identifier.ValueText, method.Identifier.ValueText, method.ToString());
                entries.Add(id, new(id, Path.GetRelativePath(root, path).Replace('\\', '/'), method.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(method.ToFullString()))).ToLowerInvariant(), owner, disposition,
                    [backend], attributes.Select(a => a.ToString()).ToArray(), cases.Select((value, index) => $"{id}#{index:D4}:{value}").ToArray()));
            }
        }
        var result = entries.Values.OrderBy(e => e.Id, StringComparer.Ordinal).ToArray();
        if (result.Length == 0 || result.Any(e => e.Cases.Length == 0 || e.Owner.Length == 0 || e.Disposition.Length == 0)
            || result.SelectMany(e => e.Cases).Distinct(StringComparer.Ordinal).Count() != result.Sum(e => e.Cases.Length))
            throw new InvalidOperationException("Missing, duplicate, or unclassified inventory entry.");
        return result;
    }

    private static IEnumerable<string> Expand(TypeDeclarationSyntax parent, string member)
    {
        var declaration = parent.Members.Single(m => m is MethodDeclarationSyntax method && method.Identifier.ValueText == member
            || m is PropertyDeclarationSyntax property && property.Identifier.ValueText == member);
        string body = declaration.ToString().Replace("private static", "public static");
        string source = "using System; using System.Collections.Generic; using Microsoft.Data.Sqlite; public static class DataRows { " + body + " }";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(Microsoft.Data.Sqlite.SqliteConnection).Assembly.Location).Distinct(StringComparer.Ordinal).Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create("ProviderDataRows" + Guid.NewGuid().ToString("N"),
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp14, preprocessorSymbols: Framework))], references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var bytes = new MemoryStream();
        var emit = compilation.Emit(bytes);
        if (!emit.Success) throw new InvalidOperationException(string.Join("\n", emit.Diagnostics));
        bytes.Position = 0;
        var context = new AssemblyLoadContext("provider inventory", isCollectible: true);
        try
        {
            var type = context.LoadFromStream(bytes).GetType("DataRows")!;
            var value = (IEnumerable)(type.GetMethod(member)?.Invoke(null, null) ?? type.GetProperty(member)!.GetValue(null))!;
            return value.Cast<object?[]>().Select(row => string.Join("|", row.Select(Describe))).ToArray();
        }
        finally { context.Unload(); }
    }
    private static string Describe(object? value) => value switch
    {
        null => "null", DBNull => "DBNull", Type t => "typeof(" + t.FullName + ")", byte[] bytes => "bytes:" + Convert.ToHexString(bytes),
        DateTime date => "DateTime:" + date.ToString("O"), DateTimeOffset date => "DateTimeOffset:" + date.ToString("O"),
        IFormattable formattable => value.GetType().FullName + ":" + formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
        _ => value.GetType().FullName + ":" + JsonSerializer.Serialize(value)
    };

    private static (string Owner, string Disposition) Classify(string type, string method, string body)
    {
        string owner = type switch
        {
            "SqliteConnectionStringBuilderTest" => "M20.2", "SqliteConnectionFactoryTest" => "M20.3", "SqliteCommandTest" => "M20.4",
            "SqliteParameterTest" => "M20.5", "SqliteDataReaderTest" => "M20.6", "SqliteExceptionTest" => "M20.10",
            "SqliteTransactionTest" => "M20.7", "SqliteBlobTest" => "M20.9", "SqliteFactoryTest" => "M20.1",
            "SqliteConnectionTest" => method.Contains("Function") || method.Contains("Aggregate") || method.Contains("Collation") ? "M20.8"
                : method.Contains("Backup") ? "M20.9" : method.Contains("Schema") ? "M20.6"
                : method.Contains("Transaction") ? "M20.7" : method.Contains("pool", StringComparison.OrdinalIgnoreCase) ? "M20.3" : "M20.2",
            _ => throw new InvalidOperationException("Unclassified test owner: " + type)
        };
        string disposition = "provider-parity";
        if (body.Contains("Cache=Shared") || body.Contains("Cache = SqliteCacheMode.Shared")) disposition = "shared-cache-boundary";
        if (method.StartsWith("Handle_") || method.Contains("ThrowExceptionForRC") || method.Contains("Extension") || method.Contains("Password") || method.Contains("Encryption") || method.Contains("Vfs")) disposition = "native-runtime-boundary";
        return (owner, disposition);
    }
}
