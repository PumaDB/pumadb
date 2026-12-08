using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace PumaDB.ProviderReference;

// Mechanical source/test-framework translation. Engine-specific fixtures and
// explicit compatibility boundaries are reviewed separately after generation.
internal static class TestPorter
{
    internal static void NameCases(string path)
    {
        var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(path)).GetRoot();
        File.WriteAllText(path, new UniqueNames().Visit(tree)!.ToFullString());
    }

    private sealed class UniqueNames : CSharpSyntaxRewriter
    {
        public override SyntaxNode? VisitAttribute(AttributeSyntax node)
        {
            if (node.Name.ToString() != "TestCase" || node.ArgumentList!.Arguments.Any(a => a.NameEquals?.Name.Identifier.ValueText == "TestName"))
                return base.VisitAttribute(node);
            var method = node.Ancestors().OfType<MethodDeclarationSyntax>().First();
            int ordinal = method.AttributeLists.SelectMany(a => a.Attributes).TakeWhile(a => a.SpanStart != node.SpanStart).Count(a => a.Name.ToString() == "TestCase");
            string name = method.Identifier.ValueText + "#" + ordinal.ToString("D4");
            return node.AddArgumentListArguments(SyntaxFactory.AttributeArgument(SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(name)))
                .WithNameEquals(SyntaxFactory.NameEquals("TestName")));
        }
    }

    internal static void Port(string root, string output, bool remaining = false)
    {
        var inventory = TestInventory.Capture(root).ToDictionary(e => e.Id);
        string[] owners = ["M20.5", "M20.6", "M20.7", "M20.8", "M20.9"];
        string[] files = ["SqliteParameterTest", "SqliteDataReaderTest", "SqliteTransactionTest", "SqliteBlobTest", "SqliteConnectionTest"];
        if (remaining)
        {
            owners = ["M20.1", "M20.2", "M20.3", "M20.4", "M20.10", "M20.11", "M20.12"];
            files = ["SqliteConnectionTest", "SqliteConnectionFactoryTest", "SqliteExceptionTest", "SqliteFactoryTest"];
        }
        Directory.CreateDirectory(output);
        foreach (string name in files)
        {
            string path = Path.Combine(root, "vendor/microsoft-data-sqlite/10.0.14/test/Microsoft.Data.Sqlite.Tests", name + ".cs");
            var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(path), new CSharpParseOptions(LanguageVersion.CSharp14,
                preprocessorSymbols: ["NET10_0", "NET10_0_OR_GREATER", "NET8_0_OR_GREATER", "NET6_0_OR_GREATER", "NET5_0_OR_GREATER", "NETCOREAPP", "E_SQLITE3"])).GetRoot();
            syntax = new Translation(inventory, owners).Visit(syntax)!;
            string source = syntax.ToFullString()
                .Replace("using Xunit;", "using NUnit.Framework;\nusing Assert = PumaDB.Data.Sqlite.Tests.UpstreamAssert;")
                .Replace("using Microsoft.Data.Sqlite.TestUtilities;", "")
                .Replace("Microsoft.Data.Sqlite.Properties", "PumaDB.Data.Sqlite.Properties")
                .Replace("namespace Microsoft.Data.Sqlite;", "namespace PumaDB.Data.Sqlite.Tests.Upstream;")
                .Replace("using static SQLitePCL.raw;", "using static SQLitePCL.raw;");
            File.WriteAllText(Path.Combine(output, name + ".cs"), source);
            NameCases(Path.Combine(output, name + ".cs"));
        }
    }

    private sealed class Translation(Dictionary<string, TestInventory.Entry> inventory, string[] owners) : CSharpSyntaxRewriter
    {
        public override SyntaxTrivia VisitTrivia(SyntaxTrivia trivia)
            => trivia.IsDirective || trivia.IsKind(SyntaxKind.DisabledTextTrivia) ? default : base.VisitTrivia(trivia);

        public override SyntaxNode? VisitMethodDeclaration(MethodDeclarationSyntax node)
        {
            string type = node.Ancestors().OfType<ClassDeclarationSyntax>().First().Identifier.ValueText;
            string id = "upstream/" + type + "." + node.Identifier.ValueText;
            if (inventory.TryGetValue(id, out var entry) && !owners.Contains(entry.Owner)) return null;
            var result = (MethodDeclarationSyntax)base.VisitMethodDeclaration(node)!;
            if (entry?.Disposition == "shared-cache-boundary" || node.Identifier.ValueText == "Ctor_unsets_read_uncommitted_when_serializable")
                result = result.AddAttributeLists(Attribute("Ignore(\"PUMA_SHARED_CACHE_UNSUPPORTED: retained upstream shared-cache/read-uncommitted fixture; private-cache WAL contention is tested separately.\")"));
            return result;
        }

        public override SyntaxNode? VisitAttributeList(AttributeListSyntax node)
        {
            var attributes = new List<AttributeSyntax>();
            foreach (var attr in node.Attributes)
            {
                string name = attr.Name.ToString();
                if (name == "Theory") continue;
                attributes.Add(name switch
                {
                    "Fact" => attr.WithName(SyntaxFactory.IdentifierName("Test")),
                    "InlineData" => attr.WithName(SyntaxFactory.IdentifierName("TestCase")),
                    "MemberData" => attr.WithName(SyntaxFactory.IdentifierName("TestCaseSource")),
                    "UseCulture" => attr.WithName(SyntaxFactory.IdentifierName("SetCulture")),
                    _ => attr
                });
            }
            return attributes.Count == 0 ? null : base.VisitAttributeList(node.WithAttributes(SyntaxFactory.SeparatedList(attributes)));
        }

        public override SyntaxNode? VisitClassDeclaration(ClassDeclarationSyntax node)
        {
            var result = (ClassDeclarationSyntax)base.VisitClassDeclaration(node)!;
            if (node.Parent is FileScopedNamespaceDeclarationSyntax)
                result = result.AddAttributeLists(Attribute("NonParallelizable, FixtureLifeCycle(LifeCycle.InstancePerTestCase)"));
            return result;
        }

        private static AttributeListSyntax Attribute(string text)
            => ((ClassDeclarationSyntax)SyntaxFactory.ParseCompilationUnit("[" + text + "] class Probe {} ").Members[0])
                .AttributeLists[0].WithLeadingTrivia(SyntaxFactory.LineFeed).WithTrailingTrivia(SyntaxFactory.LineFeed);
    }
}
