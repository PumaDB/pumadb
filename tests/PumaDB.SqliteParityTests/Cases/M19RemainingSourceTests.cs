extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("M19Reconciliation")]
internal sealed class M19RemainingSourceTests
{
    [TestCase("Normal"), TestCase("Full")]
    public void ApproximateMatchFileRetainsIndependentFts4AndVocabularyCases(string mode)
    {
        string original = Source("test/amatch1.test");
        var originalCases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(original, "native",
            sourceFileName: "amatch1.test", timeoutSeconds: 180));
        string modern = original[..original.IndexOf("# Load the amatch extension", StringComparison.Ordinal)];
        // The later ordinary TEMP vocabulary copy is independent of the
        // optional approximate_match module. Retain its complete Genesis input.
        string copy = Regex.Match(original, @"(?s)do_execsql_test amatch1-2\.3a \{.*?\} \{\}").Value;
        Assert.That(copy, Is.Not.Empty);
        modern += "\n" + copy + "\nfinish_test\n";
        CheckOriginalCases(originalCases, modern, "amatch1.test", mode,
            ["amatch1-1.0", "amatch1-1.1", "amatch1-1.2", "amatch1-2.3a"]);
    }

    [TestCase("Normal"), TestCase("Full")]
    public void ShellDumpFileRetainsFtsRowsAndPublicBackupRestore(string mode)
    {
        string original = Source("test/shell9.test");
        var originals = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(original, "native",
            sourceFileName: "shell9.test", timeoutSeconds: 180));
        string Block(string id)
        {
            var match = Regex.Match(original, @"(?ms)^do_execsql_test " + Regex.Escape(id) + @" \{.*?^\}[^\r\n]*");
            Assert.That(match.Success, Is.True, id);
            return match.Value + "\n";
        }
        // .dump/.read and shell safe-mode diagnostics are CLI contracts. The
        // independent library rows survive an actual public backup and reopen.
        string modern = "set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset ::testprefix shell9\n" +
            Block("1.0") + "db backup restored.db\ndb close\nforcedelete test.db\nfile rename restored.db test.db\nsqlite3 db test.db\n" +
            Block("1.1.2") + "reset_db\n" + Block("1.2.1") + "reset_db\n" + Block("2.0.1") + Block("2.1.1") + "finish_test\n";
        CheckOriginalCases(originals, modern, "shell9.test", mode,
            ["shell9-1.0", "shell9-1.1.2", "shell9-1.2.1", "shell9-2.0.1", "shell9-2.1.1"]);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void JniFts5SanityRetainsItsOriginalSqlAndGolden(Durability mode)
    {
        string original = Source("ext/jni/src/tests/900-001-fts.test");
        const string marker = "--testcase 1.0\n";
        int start = original.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        int end = original.IndexOf("--result ", start, StringComparison.Ordinal);
        Assert.That(start, Is.GreaterThanOrEqualTo(marker.Length));
        Assert.That(original[end..].Trim(), Is.EqualTo("--result barney Assistance {Dear Madam...}"));
        string sql = original[start..end];
        string folder = M19HostDatabase.DirectoryFor("jni-fts");
        try
        {
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder,"native.db") + ";Pooling=False");
            native.Open(); Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (int)mode);
            using var managed = Database.Open(Path.Combine(folder,"puma.db"),new(){Storage=new(){Durability=mode}});
            var expected = M19DeleteLegacyTests.All(native, sql);
            Compare.Rows(expected, M19DeleteLegacyTests.All(managed, sql), "ordered");
            Compare.Rows([[Cell.From("barney"), Cell.From("Assistance"), Cell.From("Dear Madam...")]], expected, "ordered");
        }
        finally { Directory.Delete(folder,true); }
    }

    private static string Source(string name) => File.ReadAllText(Path.Combine(Oracle.Root,"vendor/sqlite/source",name));

    [TestCase("Normal"), TestCase("Full")]
    public void LegacyAlterFileRetainsFts5TransactionalRename(string mode)
    {
        string original=Source("test/alterlegacy.test");
        int begin=original.IndexOf("ifcapable fts5 {",StringComparison.Ordinal);
        int end=original.IndexOf("#-------------------------------------------------------------------------",begin,StringComparison.Ordinal);
        string prefix="set testdir [file dirname $argv0]\nsource $testdir/tester.tcl\nset testprefix alterlegacy\n";
        string isolated=prefix+original[begin..end]+"\nfinish_test\n";
        var reference=M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(isolated,"native",sourceFileName:"alterlegacy.test"));
        string modern=isolated.Replace("    PRAGMA legacy_alter_table = 1;\n","",StringComparison.Ordinal);
        foreach(string backend in new[]{"native","puma"})
        {
            var cases=M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(modern,backend,sourceFileName:"alterlegacy.test",durability:mode));
            Assert.That(cases.Keys,Is.EqualTo(reference.Keys));
            Assert.That(cases,Has.Count.EqualTo(3));
            foreach(var item in cases)
            {
                string expectedCommand=reference[item.Key].GetProperty("command").ToString().Replace("    PRAGMA legacy_alter_table = 1;\n","",StringComparison.Ordinal);
                Assert.That(item.Value.GetProperty("command").ToString(),Is.EqualTo(expectedCommand));
                Assert.That(item.Value.GetProperty("expected").ToString(),Is.EqualTo(reference[item.Key].GetProperty("expected").ToString()));
            }
        }
    }

    [TestCase(0), TestCase(2), TestCase(3)]
    public void ShellHexFixturesRetainBinaryOpenAndCorruptionObservations(int fixture)
    {
        string source=Source("test/shell2.test");
        var blocks=Regex.Matches(source,@"(?ms)^\| size .*?^\| end my\.db");
        Assert.That(blocks,Has.Count.EqualTo(4));
        string block=blocks[fixture].Value;
        Assert.That(block,Does.StartWith("| size 8192 pagesize 4096"));
        byte[] image=new byte[8192];long pageOffset=0;
        foreach(string line in block.Split('\n'))
        {
            var page=Regex.Match(line,@"^\| page \d+ offset (\d+)");
            if(page.Success){pageOffset=long.Parse(page.Groups[1].Value);continue;}
            var bytes=Regex.Match(line,@"^\|\s+(\d+): ((?:[0-9a-f]{2} ){16})");
            if(!bytes.Success)continue;
            long offset=pageOffset+long.Parse(bytes.Groups[1].Value);
            // Match the shell decoder's range rejection without narrowing
            // its deliberately overflowing offset to an int first.
            if(offset>=0 && offset+16<=image.Length)
                Convert.FromHexString(bytes.Groups[2].Value.Replace(" ","",StringComparison.Ordinal)).CopyTo(image,offset);
        }
        string folder=M19HostDatabase.DirectoryFor("shell-hex");
        try
        {
            string path=Path.Combine(folder,"source.db");File.WriteAllBytes(path,image);
            using var native=new NativeConnection("Data Source="+path+";Mode=ReadOnly;Pooling=False");native.Open();
            var opened=Database.TryOpen(path,new(){Storage=new(){ReadOnly=true}});
            using var managed=opened.Database;
            int nativeCode=0,managedCode=0;Cell[][]? expected=null,actual=null;
            const string sql="SELECT * FROM t ORDER BY rowid";
            try{expected=Query(native,sql);}catch(Native::Microsoft.Data.Sqlite.SqliteException e){nativeCode=e.SqliteErrorCode;}
            try{
                // PumaDB validates the header during Open; SQLite may defer
                // that same error until the first query.
                if(managed is null)managedCode=(int)opened.Code&255;
                else actual=managed.Query(sql).Select(row=>row.Select(value=>Cell.From(ManagedConnection.Object(value))).ToArray()).ToArray();
            }catch(PumaDB.Core.EngineException e){managedCode=(int)e.Code&255;}
            Assert.That(managedCode,Is.EqualTo(nativeCode),block);
            if(nativeCode==0)Compare.Rows(expected!,actual!,"ordered");
            if(fixture==0)Compare.Rows([[Cell.From("hello")],[Cell.From("world")]],expected!,"ordered");
            else Assert.That(nativeCode,Is.AnyOf(11,26));
        }
        finally{Directory.Delete(folder,true);}
    }

    private static void CheckOriginalCases(Dictionary<(string,int),System.Text.Json.JsonElement> originals,
        string modern, string name, string mode, string[] ids)
    {
        foreach (string backend in new[]{"native","puma"})
        {
            var cases = M19OriginalSchedule.Assertions(M19TclAdapterTests.Run(modern, backend,
                sourceFileName:name,durability:mode,timeoutSeconds:180));
            Assert.That(cases.Keys, Is.EquivalentTo(ids.Select(id=>(id,1))));
            foreach (var entry in cases)
            {
                Assert.That(entry.Value.GetProperty("command").ToString(),Is.EqualTo(originals[entry.Key].GetProperty("command").ToString()));
                Assert.That(entry.Value.GetProperty("expected").ToString(),Is.EqualTo(originals[entry.Key].GetProperty("expected").ToString()));
            }
        }
    }
}
