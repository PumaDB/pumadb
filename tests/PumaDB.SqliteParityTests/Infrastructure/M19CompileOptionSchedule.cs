using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PumaDB.Api;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19OriginalSchedule;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

// Build capabilities are intentionally different. Preserve both complete
// generated populations instead of padding the shorter one with fake cases.
internal sealed class M19CompileOptionSchedule
{
    private Dictionary<(string, int), JsonElement>? _original;
    private string[]? _nativeOptions;
    private JsonElement? _nativePopulation;
    private readonly HashSet<string> _qualifiedModes = [];

    internal void Verify(JsonElement source, JsonElement item, string mode)
    {
        Assert.That(source.GetProperty("populationContract").GetString(), Is.EqualTo("compile-options"));
        string script = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/ctime.test"));
        Assert.That(Hash(script), Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        string[] canonicalOptions = source.GetProperty("nativeCompileOptions").EnumerateArray().Select(x => x.GetString()!).ToArray();
        string[] nativeOptions = _nativeOptions ??= NativeOptions(canonicalOptions);
        var nativePopulation = _nativePopulation ??= NativePopulation(source.GetProperty("cases"), canonicalOptions.Length, nativeOptions.Length);
        string id = item.GetProperty("id").GetString()!;
        string nativeId = id;
        if (id.StartsWith("ctime-2.5.", StringComparison.Ordinal))
        {
            int index = int.Parse(id[10..]) - 1;
            if (index < canonicalOptions.Length)
            {
                string option = HostOption(canonicalOptions[index], nativeOptions);
                if (OperatingSystem.IsWindows() && option == "HAVE_ISNAN")
                    Assert.Ignore("The actual Windows fixture omits HAVE_ISNAN; the original ctime loop has no assertion for this Unix build option.");
                int actualIndex = Array.IndexOf(nativeOptions, option);
                Assert.That(actualIndex, Is.GreaterThanOrEqualTo(0), "Unowned host compile option");
                nativeId = "ctime-2.5." + (actualIndex + 1);
            }
            else nativeId = "ctime-2.5." + (nativeOptions.Length + index - canonicalOptions.Length + 1);
        }
        _original ??= Assertions(Run(script, "native", sourceFileName: "ctime.test", timeoutSeconds: 120));
        AssertPopulation(_original, nativePopulation, "originalExpected", "commandSha256");
        Assert.That(_original, Has.Count.EqualTo(source.GetProperty("originalCount").GetInt32() + nativeOptions.Length - canonicalOptions.Length));
        Check(_original[(nativeId, item.GetProperty("occurrence").GetInt32())], item,
            "originalExpected", "commandSha256");
        if (_qualifiedModes.Contains(mode)) return;
        string modern = Patch(script, source.GetProperty("patches"));
        Assert.That(Hash(modern), Is.EqualTo(source.GetProperty("modernSourceSha256").GetString()));
        var native = Run(modern, "native", sourceFileName: "ctime.test", timeoutSeconds: 120, durability: mode);
        var managed = Run(modern, "puma", sourceFileName: "ctime.test", timeoutSeconds: 120, durability: mode);
        var nativeCases = Assertions(native);
        var managedCases = Assertions(managed);
        AssertPopulation(nativeCases, nativePopulation, "modernExpected", "modernCommandSha256");
        AssertPopulation(managedCases, source.GetProperty("ownedPopulation"), "modernExpected", "modernCommandSha256");
        Assert.That(nativeCases, Has.Count.EqualTo(source.GetProperty("retainedCount").GetInt32() + nativeOptions.Length - canonicalOptions.Length));
        Assert.That(managedCases, Has.Count.EqualTo(source.GetProperty("managedRetainedCount").GetInt32()));
        string[] managedOptions = source.GetProperty("managedCompileOptions").EnumerateArray().Select(x => x.GetString()!).ToArray();
        Assert.That(EngineInfo.CompileOptions, Is.EqualTo(managedOptions));
        Assert.That(nativeOptions, Does.Contain("DIRECT_OVERFLOW_READ"));
        Assert.That(managedOptions, Does.Not.Contain("DIRECT_OVERFLOW_READ"));
        Assert.That(CanonicalTrace(managed, managedOptions), Is.EqualTo(CanonicalTrace(native, nativeOptions)));
        _qualifiedModes.Add(mode);
    }

    private static string HostOption(string option, string[] actual)
    {
        if (option.StartsWith("COMPILER=", StringComparison.Ordinal))
            return actual.Single(o => o.StartsWith("COMPILER=", StringComparison.Ordinal));
        if (!OperatingSystem.IsWindows()) return option;
        return option switch { "ATOMIC_INTRINSICS=1" => "ATOMIC_INTRINSICS=0", "MUTEX_PTHREADS" => "MUTEX_W32", _ => option };
    }

    private static string[] NativeOptions(string[] canonical)
    {
        string folder = Path.Combine(Oracle.Root, "artifacts/native/m19-testfixture");
        using var metadata = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "metadata.json")));
        Assert.That(FileHash(Path.Combine(folder, OperatingSystem.IsWindows() ? "testfixture.exe" : "testfixture")),
            Is.EqualTo(metadata.RootElement.GetProperty("binarySha256").GetString()));
        string[] actual = metadata.RootElement.GetProperty("options").EnumerateArray().Select(o => o.GetString()!).ToArray();
        Assert.That(actual, Is.Ordered.Using<string>(StringComparer.Ordinal).And.Unique);
        Assert.That(actual, Is.EquivalentTo(canonical.Where(o => !OperatingSystem.IsWindows() || o != "HAVE_ISNAN")
            .Select(o => HostOption(o, actual))), "Only reviewed compiler/Win32 ABI options may differ");
        return actual;
    }

    private static JsonElement NativePopulation(JsonElement declared, int canonicalCount, int actualCount)
    {
        var result = new List<JsonNode>();
        var entries = declared.EnumerateArray().ToDictionary(c => c.GetProperty("id").GetString()!);
        foreach (var (id, entry) in entries)
            if (!id.StartsWith("ctime-2.5.", StringComparison.Ordinal)) result.Add(JsonNode.Parse(entry.GetRawText())!);
        for (int index = 1; index <= actualCount + 2; index++)
        {
            int template = index <= actualCount ? 1 : canonicalCount + index - actualCount;
            var entry = JsonNode.Parse(entries["ctime-2.5." + template].GetRawText())!;
            entry["id"] = "ctime-2.5." + index;
            result.Add(entry);
        }
        return JsonSerializer.SerializeToElement(result);
    }

    private static void AssertPopulation(Dictionary<(string, int), JsonElement> actual, JsonElement declared,
        string expected, string command)
    {
        var cases = declared.EnumerateArray().ToDictionary(
            c => (c.GetProperty("id").GetString()!, c.GetProperty("occurrence").GetInt32()));
        Assert.That(actual.Keys, Is.EquivalentTo(cases.Keys), "Every actual generated assertion must have an owner");
        foreach (var (key, value) in cases) Check(actual[key], value, expected, command);
    }

    private static string[] CanonicalTrace(JsonElement[] events, string[] options)
    {
        Assert.That(options, Is.Ordered.Using<string>(StringComparer.Ordinal).And.Unique);
        var common = new List<string>();
        var starts = new Dictionary<int, (string Sql, string Id, JsonNode Detail)>();
        var rows = new Dictionary<int, int>();
        var catalogCalls = new List<int>();
        var getIndices = new List<int>();
        var usedNames = new List<string>();
        int loopEnds = 0;
        foreach (var entry in events)
        {
            string kind = entry.GetProperty("kind").GetString()!;
            if (kind is not ("sql-start" or "typed-row" or "sql-end")) continue;
            string id = entry.GetProperty("id").GetString()!;
            var detail = JsonNode.Parse(entry.GetProperty("detail").GetString()!)!;
            int call = detail["call"]!.GetValue<int>();
            detail.AsObject().Remove("call");
            bool loop = id.StartsWith("ctime-2.5.", StringComparison.Ordinal);
            if (kind == "sql-start")
            {
                string sql = detail["sql"]!.GetValue<string>().Trim().TrimEnd(';');
                starts.Add(call, (sql, id, detail));
                rows.Add(call, 0);
                if (sql == "PRAGMA compile_options") catalogCalls.Add(call);
                if (loop)
                {
                    var parameters = detail["parameters"]!.AsArray();
                    Assert.That(parameters, Has.Count.EqualTo(1));
                    var parameter = parameters[0]!;
                    if (sql == "SELECT sqlite_compileoption_get($N)")
                    {
                        Assert.That(parameter["Name"]!.GetValue<string>(), Is.EqualTo("$N"));
                        getIndices.Add(OptionIndex(parameter["Value"]!));
                    }
                    else
                    {
                        Assert.That(sql, Is.EqualTo("SELECT sqlite_compileoption_used($opt)"));
                        Assert.That(parameter["Name"]!.GetValue<string>(), Is.EqualTo("$opt"));
                        Assert.That(parameter["Value"]!["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                        usedNames.Add(Text(parameter["Value"]!));
                    }
                    continue;
                }
            }
            else if (kind == "typed-row")
            {
                var start = starts[call];
                Assert.That(start.Id, Is.EqualTo(id));
                var cells = detail["row"]!.AsArray();
                Assert.That(cells, Has.Count.EqualTo(1));
                var cell = cells[0]!;
                cell.AsObject().Remove("Bytes");
                int index = rows[call]++;
                if (start.Sql == "PRAGMA compile_options")
                {
                    Assert.That(detail["columns"]!.AsArray().Select(x => x!.GetValue<string>()), Is.EqualTo(new[] { "compile_options" }));
                    Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                    Assert.That(index, Is.LessThan(options.Length));
                    Assert.That(Text(cell), Is.EqualTo(options[index]));
                    if (index == 0) common.Add("checked-full-capability-catalog|" + id);
                    continue;
                }
                if (loop)
                {
                    Assert.That(index, Is.Zero);
                    string column = start.Sql[7..];
                    Assert.That(detail["columns"]!.AsArray().Select(x => x!.GetValue<string>()), Is.EqualTo(new[] { column }));
                    if (start.Sql == "SELECT sqlite_compileoption_get($N)")
                    {
                        int n = OptionIndex(start.Detail["parameters"]![0]!["Value"]!);
                        Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo(n < 0 || n >= options.Length ? "null" : "text-utf8"));
                        Assert.That(cell["Value"]!.GetValue<string>(), Is.EqualTo(n < 0 || n >= options.Length ? "" : Convert.ToHexString(Encoding.UTF8.GetBytes(options[n]))));
                    }
                    else
                    {
                        Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
                        Assert.That(cell["Value"]!.GetValue<string>(), Is.EqualTo("1"));
                    }
                    continue;
                }
                if (start.Sql == "SELECT sqlite_compileoption_get(0)")
                {
                    Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo("text-utf8"));
                    Assert.That(Text(cell), Is.EqualTo(options[0]));
                    cell["Value"] = "${CHECKED_FIRST_CAPABILITY}";
                }
            }
            else
            {
                detail["extended"] = int.Parse(detail["extended"]!.ToString(), CultureInfo.InvariantCulture);
                foreach (string key in new[] { "changes", "totalChanges", "lastInsertRowId" })
                    Assert.That(detail[key]!.GetValue<long>(), Is.Zero);
                if (loop)
                {
                    Assert.That(detail["tclCode"]!.GetValue<int>(), Is.Zero);
                    Assert.That(detail["extended"]!.GetValue<int>(), Is.Zero);
                    Assert.That(detail["error"]!.GetValue<string>(), Is.Empty);
                    Assert.That(rows[call], Is.EqualTo(1));
                    loopEnds++;
                    continue;
                }
            }
            common.Add(kind + "|" + id + "|" + detail.ToJsonString());
        }
        Assert.That(catalogCalls, Has.Count.EqualTo(4));
        foreach (int call in catalogCalls) Assert.That(rows[call], Is.EqualTo(options.Length));
        Assert.That(getIndices, Is.EqualTo(Enumerable.Range(0, options.Length + 1).Append(-1)));
        Assert.That(usedNames, Is.EqualTo(options));
        Assert.That(loopEnds, Is.EqualTo(options.Length * 2 + 2));
        return common.ToArray();
    }

    private static string Text(JsonNode cell) => Encoding.UTF8.GetString(Convert.FromHexString(cell["Value"]!.GetValue<string>()));

    private static int OptionIndex(JsonNode cell)
    {
        // Tcl's literal `set N -1` remains TEXT; expr-generated nonnegative
        // indices are INTEGER. Preserve and check both actual binding types.
        if (cell["Type"]!.GetValue<string>() == "text-utf8")
        {
            Assert.That(Text(cell), Is.EqualTo("-1"));
            return -1;
        }
        Assert.That(cell["Type"]!.GetValue<string>(), Is.EqualTo("integer"));
        int index = int.Parse(cell["Value"]!.GetValue<string>(), CultureInfo.InvariantCulture);
        Assert.That(index, Is.GreaterThanOrEqualTo(0));
        return index;
    }
}
