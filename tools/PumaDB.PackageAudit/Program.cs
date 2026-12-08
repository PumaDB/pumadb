using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;

if (args.Length != 1) throw new ArgumentException("Pass the packaged PumaDB.dll path.");
using var stream = File.OpenRead(args[0]);
using var image = new PEReader(stream);
var metadata = image.GetMetadataReader();
if (metadata.GetString(metadata.GetAssemblyDefinition().Name) != "PumaDB")
    throw new InvalidDataException("Expected PumaDB assembly.");
string[] references = metadata.AssemblyReferences.Select(h => metadata.GetString(metadata.GetAssemblyReference(h).Name)).Order().ToArray();
if (references.Any(n => !n.StartsWith("System.", StringComparison.Ordinal) && n != "System"))
    throw new InvalidDataException("Unexpected non-framework assembly dependency.");
List<object> imports = [];
foreach (var handle in metadata.MethodDefinitions)
{
    var method = metadata.GetMethodDefinition(handle);
    if ((method.Attributes & System.Reflection.MethodAttributes.PinvokeImpl) == 0) continue;
    var import = method.GetImport();
    string library = metadata.GetString(metadata.GetModuleReference(import.Module).Name);
    string symbol = metadata.GetString(import.Name);
    if (library is not ("libc" or "/usr/lib/libSystem.B.dylib" or "kernel32.dll" or "pumadb_vfs"))
        throw new InvalidDataException("Unexpected native dependency: " + library);
    if (symbol.Contains("sqlite", StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Native SQLite engine import: " + symbol);
    imports.Add(new { library, symbol });
}
if (imports.Count == 0) throw new InvalidDataException("No OS bindings found; wrong assembly?");
Console.WriteLine(JsonSerializer.Serialize(new { frameworkReferences = references, imports, nativeSqliteBackend = false },
    new JsonSerializerOptions { WriteIndented = true }));
