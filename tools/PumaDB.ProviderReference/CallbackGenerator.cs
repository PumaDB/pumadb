using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace PumaDB.ProviderReference;

internal static partial class CallbackGenerator
{
    // The two pinned MIT T4 templates use only text, C# blocks and expressions.
    // Compile those blocks with the installed SDK; no external generator package.
    internal static void Generate(string root, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        foreach (string kind in new[] { "CreateFunction", "CreateAggregate" })
        {
            string path = Path.Combine(root, "vendor/microsoft-data-sqlite/10.0.14/src/Microsoft.Data.Sqlite.Core", "SqliteConnection." + kind + ".tt");
            string template = File.ReadAllText(path);
            var code = new StringBuilder("using System; using System.Collections.Generic; using System.Linq; using System.Text; public static class Template { public static string Run() { var output = new StringBuilder();\n");
            int offset = 0;
            foreach (Match tag in Tags().Matches(template))
            {
                code.Append("output.Append(").Append(JsonSerializer.Serialize(template[offset..tag.Index])).Append(");\n");
                string content = tag.Groups[1].Value;
                if (content.StartsWith('=')) code.Append("output.Append(").Append(content[1..]).Append(");\n");
                else if (!content.StartsWith('@')) code.Append(content.Replace("WriteLine(", "output.AppendLine(", StringComparison.Ordinal)).Append('\n');
                offset = tag.Index + tag.Length;
            }
            code.Append("output.Append(").Append(JsonSerializer.Serialize(template[offset..])).Append("); return output.ToString(); } }");
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(p => MetadataReference.CreateFromFile(p));
            var compilation = CSharpCompilation.Create("CallbackTemplate" + kind, [CSharpSyntaxTree.ParseText(code.ToString())], references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var bytes = new MemoryStream(); var result = compilation.Emit(bytes);
            if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics));
            bytes.Position = 0;
            var context = new AssemblyLoadContext(kind, isCollectible: true);
            try
            {
                string generated = (string)context.LoadFromStream(bytes).GetType("Template")!.GetMethod("Run")!.Invoke(null, null)!;
                // T4 WriteLine follows the host newline; committed output uses LF on every host.
                generated = generated.ReplaceLineEndings("\n").Replace("Microsoft.Data.Sqlite", "PumaDB.Data.Sqlite", StringComparison.Ordinal);
                File.WriteAllText(Path.Combine(outputDirectory, "SqliteConnection." + kind + ".cs"), generated);
            }
            finally { context.Unload(); }
        }
    }
    [GeneratedRegex("<#([\\s\\S]*?)#>")]
    private static partial Regex Tags();
}
