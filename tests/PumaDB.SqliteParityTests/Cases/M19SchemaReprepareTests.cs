using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.SqliteParity;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19SchemaReprepareTests
{
    private static readonly Lazy<JsonElement> Review=new(()=>
    {
        using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        return doc.RootElement.GetProperty("files").EnumerateArray().Single(f=>
            f.GetProperty("owner").GetString()!.EndsWith("/M19SchemaReprepareTests.cs",StringComparison.Ordinal)).Clone();
    });
    private static readonly Lazy<JsonElement[]> Original=new(()=>Run(Source(),"native",sourceFileName:"schema.test"));
    private readonly HashSet<string> _completed=[];
    private static string Source()=>File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source/test/schema.test"));
    private static IEnumerable<TestCaseData> Cases()
    {
        foreach(var item in Review.Value.GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(),parameter.GetProperty("durability").GetString()!)
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalInvalidationKeepsModernReprepareAndMutationContracts(JsonElement item,string mode)
    {
        string id=item.GetProperty("id").GetString()!;
        var originals=Original.Value.Where(e=>e.GetProperty("kind").GetString()=="assertion-end").ToArray();
        Assert.That(originals,Has.Length.EqualTo(51));
        Assert.That(originals.All(e=>e.GetProperty("status").GetString()=="passed"),Is.True);
        using var detail=JsonDocument.Parse(originals.Single(e=>e.GetProperty("id").GetString()==id).GetProperty("detail").GetString()!);
        Assert.That(detail.RootElement.GetProperty("expected").GetString(),Is.EqualTo(item.GetProperty("originalExpected").GetString()));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        if(_completed.Contains(mode))return;

        string[] lines=Source().Split('\n');
        foreach(var change in Review.Value.GetProperty("cases").EnumerateArray())
        {
            int end=change.GetProperty("span").GetProperty("endLine").GetInt32()-1;
            Assert.That(lines[end],Is.EqualTo(change.GetProperty("originalClosingLine").GetString()));
            string expected=change.GetProperty("originalExpected").GetString()!;
            lines[end]=lines[end].Replace("{"+expected+"}","{"+change.GetProperty("modernExpected").GetString()+"}",StringComparison.Ordinal);
        }
        // This is an explicit API equivalent: all original SQL, statement
        // lifetimes, resets, callbacks and DDL remain in the same sequence.
        string script=string.Join('\n',lines).Replace("sqlite3_prepare ","sqlite3_prepare_v2 ",StringComparison.Ordinal);
        string sync="\ndb eval {PRAGMA synchronous="+mode.ToUpperInvariant()+"}\n";
        script=script.Replace("source $testdir/tester.tcl","source $testdir/tester.tcl"+sync,StringComparison.Ordinal)
            .Replace("sqlite3 db2 test.db","sqlite3 db2 test.db\ndb2 eval {PRAGMA synchronous="+mode.ToUpperInvariant()+"}",StringComparison.Ordinal);
        var native=Run(script,"native",sourceFileName:"schema.test");
        var managed=Run(script,"puma",sourceFileName:"schema.test");
        foreach(var events in new[]{native,managed})
        {
            var assertions=events.Where(e=>e.GetProperty("kind").GetString()=="assertion-end").ToArray();
            Assert.That(assertions,Has.Length.EqualTo(51));
            Assert.That(assertions.All(e=>e.GetProperty("status").GetString()=="passed"),Is.True);
        }
        CompareTrace(native,managed);
        _completed.Add(mode);
    }

    private static void CompareTrace(JsonElement[] native,JsonElement[] managed)
    {
        static IEnumerable<string> Trace(JsonElement[] events)=>events
            .Where(e=>e.GetProperty("kind").GetString()!="adaptation").Select(Observation);
        Assert.That(Trace(managed),Is.EqualTo(Trace(native)),
            "All original typed rows, callback observations, errors, SQL and connection counters must match prepare_v2");
    }

    [TestCase(false),TestCase(true)]
    public void DeniedColumnDiagnosticsRetainMainTempAndAttachedQualification(bool attached)
    {
        string fixture="db eval {CREATE TABLE t(x);CREATE TEMP TABLE u(x);"+
            (attached?"ATTACH 'aux.db' AS aux;CREATE TABLE aux.v(x);":"")+"}\n"+"""
            proc deny_read {action args} {
              if {$action eq "SQLITE_READ"} {return SQLITE_DENY}
              return SQLITE_OK
            }
            db auth deny_read
            """+"\ndo_catchsql_test main {SELECT x FROM t} {1 {access to "+(attached?"main.":"")+"t.x is prohibited}}\n"+
            "do_catchsql_test temp {SELECT x FROM temp.u} {1 {access to temp.u.x is prohibited}}\n"+
            "do_catchsql_test catalog {SELECT type FROM sqlite_schema} {1 {access to "+(attached?"main.":"")+"sqlite_master.type is prohibited}}\n"+
            "do_catchsql_test temp_catalog {SELECT type FROM temp.sqlite_schema} {1 {access to temp.sqlite_temp_master.type is prohibited}}\n"+
            (attached?"do_catchsql_test aux {SELECT x FROM aux.v} {1 {access to aux.v.x is prohibited}}\n":"")+"finish_test\n";
        var native=Run(fixture,"native");var managed=Run(fixture,"puma");
        CompareTrace(native,managed);
    }
}
