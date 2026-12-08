extern alias Native;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19DeleteLegacyTests;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19")]
internal sealed class M19MixedSourceTests
{
    private static readonly Lazy<JsonElement[]> Sources = new(() =>
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return ledger.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19MixedSourceTests.cs", StringComparison.Ordinal)).Select(f=>f.Clone()).ToArray();
    });
    private readonly Dictionary<string,Dictionary<(string,int),JsonElement>> _originals=[];
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (var source in Sources.Value)
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(source.Clone(),item.Clone(),Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }
    [TestCaseSource(nameof(Cases))]
    public void OriginalMixedSourceKeepsItsIndependentSqlContract(JsonElement source,JsonElement item,Durability mode)
    {
        string path=source.GetProperty("path").GetString()!;
        string original=File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source",path));
        Assert.That(Hash(original),Is.EqualTo(source.GetProperty("sourceSha256").GetString()));
        if (source.GetProperty("nativeKind").GetString()=="tcl")
        {
            if (!_originals.TryGetValue(path,out var assertions))
            {
                assertions=[];var counts=new Dictionary<string,int>();
                var events=M19TclAdapterTests.Run(original,"native",sourceFileName:Path.GetFileName(path),timeoutSeconds:180,
                    until:source.TryGetProperty("until",out var until)?until.GetString()!:"");
                Assert.That(events.Select(e=>e.GetProperty("sequence").GetInt32()),Is.EqualTo(Enumerable.Range(1,events.Length)),"Complete native trace sequence");
                foreach(var e in events.Where(e=>e.GetProperty("kind").GetString()=="assertion-end"))
                {
                    Assert.That(e.GetProperty("status").GetString(),Is.EqualTo("passed"));
                    string id=e.GetProperty("id").GetString()!;int occurrence=counts.GetValueOrDefault(id)+1;counts[id]=occurrence;
                    using var detail=JsonDocument.Parse(e.GetProperty("detail").GetString()!);
                    assertions.Add((id,occurrence),detail.RootElement.Clone());
                }
                int count = OriginalHostCount(path, source.GetProperty("originalCount").GetInt32(), OperatingSystem.IsWindows());
                Assert.That(assertions,Has.Count.EqualTo(count));
                if (OperatingSystem.IsWindows() && path == "test/shell5.test")
                    Assert.That(assertions.ContainsKey(("shell5-1.8", 1)), Is.False,
                        "The original awk pipe-import assertion is Unix-only");
                _originals.Add(path,assertions);
            }
            // shell3 explicitly returns on Windows because native CLI argument
            // quoting varies by compiler. Its complete paired SQL replay below
            // still runs for every owner; the guarded CLI contributes no pass.
            if (!(OperatingSystem.IsWindows() && path == "test/shell3.test"))
            {
                var assertion=assertions[(item.GetProperty("id").GetString()!,item.GetProperty("occurrence").GetInt32())];
                Assert.That(Hash(assertion.GetProperty("command").GetString()!),Is.EqualTo(item.GetProperty("commandSha256").GetString()));
                Assert.That(assertion.GetProperty("expected").GetString(),Is.EqualTo(item.GetProperty("originalExpected").GetString()));
            }
        }
        Replay(item,mode);
    }
    internal static int OriginalHostCount(string source, int canonical, bool windows)
    {
        if (!windows) return canonical;
        if (source == "test/shell3.test")
        {
            Assert.That(canonical, Is.EqualTo(16));
            return 0;
        }
        if (source == "test/shell5.test")
        {
            Assert.That(canonical, Is.EqualTo(52));
            return 51;
        }
        return canonical;
    }
    private static void Replay(JsonElement item,Durability mode)
    {
        string root=Path.Combine(Oracle.Root,"artifacts/m19-implementation/mixed-sql",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        var connections=new Dictionary<string,Pair>();
        Pair Open(string name, string? sameAs = null)
        {
            if(connections.TryGetValue(name,out var found))return found;
            var pair=new Pair(root,sameAs ?? name,mode);connections.Add(name,pair);return pair;
        }
        try
        {
            foreach(var step in item.GetProperty("steps").EnumerateArray())
            {
                if(step.TryGetProperty("open",out var opened))
                {
                    Open(opened.GetString()!,step.TryGetProperty("sameAs",out var shared)?shared.GetString():null);
                    continue;
                }
                var pair=Open(step.TryGetProperty("connection",out var name)?name.GetString()!:"main");
                if(step.TryGetProperty("backup",out var backup))
                {
                    var destination=Open(backup.GetString()!);
                    pair.Native.BackupDatabase(destination.Native);pair.Managed.BackupTo(destination.Managed);continue;
                }
                string sql=step.GetProperty("sql").GetString()!,nativeSql=sql,managedSql=sql;
                foreach(var other in connections)
                {
                    nativeSql=nativeSql.Replace("${"+other.Key+"}",other.Value.NativePath.Replace("'","''"),StringComparison.Ordinal);
                    managedSql=managedSql.Replace("${"+other.Key+"}",other.Value.ManagedPath.Replace("'","''"),StringComparison.Ordinal);
                }
                if(step.TryGetProperty("error",out var error) && error.GetBoolean())
                {
                    var failure=Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>All(pair.Native,nativeSql));
                    string message=SQLitePCL.raw.sqlite3_errmsg(pair.Native.Handle!).utf8_to_string();
                    if(step.TryGetProperty("expectedError",out var expectedError))
                        Assert.That(message,Is.EqualTo(expectedError.GetString()));
                    var actual=Assert.Throws<EngineException>(()=>All(pair.Managed,managedSql));
                    Assert.That((int)actual!.Code&255,Is.EqualTo(failure!.SqliteErrorCode));
                    Assert.That(actual.Message,Is.EqualTo(message));
                }
                else
                {
                    var expected=All(pair.Native,nativeSql);var actual=All(pair.Managed,managedSql);
                    Compare.Rows(expected,actual,"ordered",sql);
                    if(step.TryGetProperty("golden",out var golden))
                        Compare.Rows(JsonSerializer.Deserialize<Cell[][]>(golden.GetRawText())!,expected,"ordered","Original retained row golden");
                    if(step.TryGetProperty("labels",out var labels))
                    {
                        string[] names=labels.EnumerateArray().Select(n=>n.GetString()!).ToArray();
                        using var statement=pair.Managed.Prepare(managedSql).Statement!;
                        Assert.That(Enumerable.Range(0,statement.ColumnCount).Select(statement.GetColumnName),Is.EqualTo(names));
                        using var command=pair.Native.CreateCommand();command.CommandText=nativeSql;using var reader=command.ExecuteReader();
                        Assert.That(Enumerable.Range(0,reader.FieldCount).Select(reader.GetName),Is.EqualTo(names));
                    }
                    if(step.TryGetProperty("matches",out var other))
                    {
                        var reference=Open(other.GetString()!);
                        Compare.Rows(All(reference.Native,sql),expected,"ordered","Original generated SQL content");
                        Compare.Rows(All(reference.Managed,sql),actual,"ordered","Managed generated SQL content");
                    }
                }
                const string counters="SELECT changes(),total_changes(),last_insert_rowid()";
                Compare.Rows(All(pair.Native,counters),All(pair.Managed,counters),"ordered","Statement counters after "+sql);
            }
            foreach(var pair in connections.Values)
                Compare.Rows(All(pair.Native,"PRAGMA integrity_check"),All(pair.Managed,"PRAGMA integrity_check"),"ordered");
        }
        finally
        {
            foreach(var pair in connections.Values)pair.Dispose();
            Directory.Delete(root,true);
        }
    }
    private sealed class Pair:IDisposable
    {
        internal readonly string NativePath,ManagedPath;
        internal readonly NativeConnection Native;
        internal readonly Database Managed;
        internal Pair(string root,string name,Durability mode)
        {
            NativePath=Path.Combine(root,name+"-native.db");ManagedPath=Path.Combine(root,name+"-managed.db");
            Native=new NativeConnection("Data Source="+NativePath+";Pooling=False");Native.Open();
            Execute(Native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+mode.ToString().ToUpperInvariant());
            Managed=Database.Open(ManagedPath,new(){Storage=new(){Durability=mode}});
        }
        public void Dispose(){Managed.Dispose();Native.Dispose();}
    }
    private static string Hash(string value)=>Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
