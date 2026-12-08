extern alias Native;

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19DeleteLegacyTests;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19TclAdapterTests;

namespace PumaDB.SqliteParityTests;

// These are public API counterparts of retained mixed-source branches. They
// do not claim to implement the shell's renderer, CSV parser or native ABI.
[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteSlow"), Category("M19"), Category("M19BuiltinsApi")]
internal sealed class M19MixedApiTests
{
    private static string Source(string name)
    {
        using var pins = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/mixed-api-inputs.json")));
        string source = File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test", name));
        Assert.That(M19OriginalSchedule.Hash(source), Is.EqualTo(pins.RootElement.GetProperty(name).GetString()));
        return source;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate long Incomplete([MarshalAs(UnmanagedType.LPUTF8Str)] string sql);

    [Test]
    public void EveryShellCompletionInputUsesThePublicLexicalContracts()
    {
        string source = Source("complete_sql.sql");
        var inputs = Regex.Matches(source, @"shell_complete_sql\('((?:[^']|'')*)'(?:,[13])?\)")
            .Select(m => m.Groups[1].Value.Replace("''", "'", StringComparison.Ordinal)).ToArray();
        Assert.That(inputs, Has.Length.EqualTo(16));
        Oracle.Load();
        string library = Path.Combine(Oracle.Root, "artifacts/native/enabled", OperatingSystem.IsWindows() ? "sqlite3.dll" : OperatingSystem.IsLinux() ? "libsqlite3.so" : "libsqlite3.dylib");
        nint handle = NativeLibrary.Load(library);
        try
        {
            var incomplete = Marshal.GetDelegateForFunctionPointer<Incomplete>(NativeLibrary.GetExport(handle, "sqlite3_incomplete"));
            foreach (string sql in inputs)
            {
                Assert.That(SqliteUtilities.Incomplete(sql), Is.EqualTo(incomplete(sql)), sql);
                Assert.That(SqliteUtilities.Complete(sql), Is.EqualTo(SQLitePCL.raw.sqlite3_complete(sql) != 0), sql);
            }
        }
        finally { NativeLibrary.Free(handle); }
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void OriginalByteAndUnicodeIdentifierInputsSurvivePublicValueOwnership(Durability mode)
    {
        Source("shell1.test");
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            // The disabled shell loop omits bytes that its command transport
            // cannot carry. Direct value APIs can check all 256 without loss.
            using var statement = db.Prepare("SELECT ?1,hex(?1)").Statement!;
            for (int i = 0; i < 256; i++)
            {
                byte[] input = [(byte)i];
                statement.BindText(1, input);
                input[0] ^= 255;
                Assert.That(statement.Step(), Is.EqualTo(ResultCode.Row));
                SqlValue retained = statement.CopyValue(0);
                string hex = i.ToString("X2", CultureInfo.InvariantCulture);
                Assert.That(statement.GetText(1), Is.EqualTo(Query(native, "SELECT hex(CAST(x'" + hex + "' AS TEXT))")[0][0].ToValue()));
                statement.Reset();
                Assert.That(retained.Bytes.ToArray(), Is.EqualTo(new byte[] { (byte)i }));
            }
            const string sql = "CREATE TABLE 测试(x); SELECT sql FROM sqlite_schema WHERE name='测试'";
            Compare.Rows(All(native, sql), All(db, sql), "ordered");
            string[] originalSql =
            [
                "CREATE TABLE t1(x);INSERT INTO t1 VALUES(null),(''),(1),(2.25),('hello'),(x'807f');SELECT * FROM t1",
                "CREATE TABLE t2(x,y);INSERT INTO t2 VALUES(null,''),(1,2.25),('hello',x'807f');SELECT * FROM t2",
                "SELECT * FROM t2",
                "CREATE TABLE tcl1(x);INSERT INTO tcl1 VALUES('\"'),('['),(']'),('\\{'),('\\}'),(';'),('$');SELECT * FROM tcl1",
                "SELECT x'0123456789ABCDEF'",
                "CREATE TABLE t(a text,b int);INSERT INTO t VALUES('too long for one line',1),('shorter',NULL);SELECT * FROM t",
                "SELECT jsonb(1234) AS x", "SELECT jsonb(1234) AS x"
            ];
            foreach (string text in originalSql) Compare.Rows(All(native, text), All(db, text), "ordered");
        });
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-unicode-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string filename = Path.Combine(folder, "测试.db");
            using (var db = Database.Open(filename, new() { Storage = new() { Durability = mode } })) db.Execute("CREATE TABLE t1(x)");
            Assert.That(File.Exists(filename), Is.True);
            using var reopened = Database.Open(filename);
            Assert.That(reopened.Query("SELECT sql FROM sqlite_schema")[0][0].GetText(), Is.EqualTo("CREATE TABLE t1(x)"));
        }
        finally { Directory.Delete(folder, true); }
    }

    [TestCase("Normal"), TestCase("Full"), Category("SqliteGenerated")]
    public void AllShellFloatingConversionQueriesRetainTheirCompletePopulations(string mode)
    {
        string source = Source("fptest01.sql");
        var queries = Regex.Matches(source, @"\.testcase (\d+)\n(?:\.mode list\n)?(WITH.*?;)\n\.check ''", RegexOptions.Singleline);
        Assert.That(queries, Has.Count.EqualTo(13));
        var fixture = new StringBuilder("sqlite3_create_function db\nload_static_extension db ieee754\nset N [expr 50000]\nm19_numeric_random db 81985529216486895\n");
        foreach (Match match in queries)
            fixture.Append("do_execsql_test fptest01-").Append(match.Groups[1].Value).Append(" {\n")
                .Append(match.Groups[2].Value.Replace("random()", "_m19_random()", StringComparison.Ordinal)).Append("\n} {}\n");
        fixture.Append("do_execsql_test population {SELECT _m19_random_state()} {1649987:474bee2ed54ea7f4}\nfinish_test\n");
        var native = Run(fixture.ToString(), "native", sourceFileName: "fptest01.test", timeoutSeconds: 1800, durability: mode);
        var owned = Run(fixture.ToString(), "puma", sourceFileName: "fptest01.test", timeoutSeconds: 1800, durability: mode);
        Assert.That(M19OriginalSchedule.Assertions(native), Has.Count.EqualTo(14));
        Assert.That(M19OriginalSchedule.Assertions(owned), Has.Count.EqualTo(14));
        M19OriginalSchedule.CompareTrace(native, owned, "test/fptest01.sql", mode);
    }

    [TestCase("Normal"), TestCase("Full")]
    public void MiscellaneousApiAndVirtualTableBranchesRetainTheirOriginalFixtures(string mode)
    {
        string source = Source("misc7.test");
        string Block(string id) => Regex.Match(source, @"do_(?:catchsql_)?test " + Regex.Escape(id) + @" \{.*?\n(?:  )?\} \{[^\n]*\}", RegexOptions.Singleline).Value;
        string fixture = """
            set testprefix misc7
            set ::SETUP_SQL "PRAGMA journal_mode=WAL;PRAGMA synchronous=$::env(M19_SCHEDULE_DURABILITY)"
            db eval $::SETUP_SQL
            proc m19_open_error {rc message} {
              if {$::m19_backend eq "puma"} {
                if {$rc!=1 || [m19_field $::m19_last_result {$.code}]!=14 || [m19_field $::m19_last_result {$.nativeError}]<=0 ||
                    $message ne "unable to open database file"} {error "Actual owned open failure: $rc $message"}
                return [list 1 {unable to open database file}]
              }
              return [list $rc $message]
            }
            db eval {CREATE TABLE abc(a PRIMARY KEY,b,c);INSERT INTO abc VALUES(1,2,3),(2,3,4),(3,2,3),(4,3,4)}
            """ + "\n" + Block("misc7-4") + "\n" + Block("misc7-10") + "\n" +
            // The preceding fault loop's final successful fixture is explicit.
            "do_catchsql_test misc7-10.1 {INSERT INTO t1(a,b,c) VALUES(12345,2,3) ON CONFLICT(a) DO NOTHING;} {1 {UPSERT not implemented for virtual table \"t1\"}}\n" +
            Block("misc7-11") + "\n" +
            "db eval {DELETE FROM abc WHERE a<>1}\n" + Block("misc7-13").Replace("sqlite3 db test.db", "# Retain the existing connection to the successful fixture.", StringComparison.Ordinal) +
            "\nunset ::echo_module_cost\n" + Block("misc7-21.1") + "\nfinish_test\n";
        fixture=fixture.Replace("list $rc $msg", "m19_open_error $rc $msg", StringComparison.Ordinal);
        Assert.That(fixture, Does.Contain("2.0e+99"));
        var native = Run(fixture, "native", sourceFileName: "misc7.test", durability: mode);
        var owned = Run(fixture, "puma", sourceFileName: "misc7.test", durability: mode);
        Assert.That(M19OriginalSchedule.Assertions(native), Has.Count.EqualTo(6));
        Assert.That(M19OriginalSchedule.Assertions(owned), Has.Count.EqualTo(6));
        M19OriginalSchedule.CompareTrace(native, owned, "test/misc7.test", mode);
    }

    [Test]
    public void NativeMisuseHelpersHaveExplicitManagedLifetimeAndCallbackContracts()
    {
        Source("misc7.test");
        var events = Run("do_test misuse {c_misuse_test} {}\ndo_test allocation {c_realloc_test} {}\ndo_test collation {c_collation_test} {}\nfinish_test\n", "native");
        Assert.That(M19OriginalSchedule.Assertions(events), Has.Count.EqualTo(3));
        using var db = Database.Open(":memory:");
        Assert.Throws<ArgumentNullException>(() => db.RegisterCollation("collate", null!));
        db.Dispose();
        foreach (var result in new[] { db.Prepare("SELECT 1"), db.Prepare("SELECT 1"u8) })
        {
            Assert.That(result.Code, Is.EqualTo(ResultCode.Misuse));
            Assert.That(result.Statement, Is.Null);
            Assert.That(result.ConsumedUtf8Bytes, Is.Zero);
        }
        // realloc/free, arbitrary native collation encodings, a null database
        // pointer and sqlite3_global_recover have no managed instance operation.
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ImportCounterpartsKeepEveryRetainedValueAndFullWideAndTallPopulations(Durability mode)
    {
        Source("shell5.test"); Source("import01.sql");
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            void Rows(string name, string[] columns, string?[][] rows, bool temporary = false, bool integerAffinity = false)
            {
                string Quote(string text) => '"' + text.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
                string create = (temporary ? "CREATE TEMP TABLE " : "CREATE TABLE ") + Quote(name) + "(" + string.Join(',', columns.Select(c => Quote(c) + (integerAffinity ? " INT" : ""))) + ")";
                Execute(native, create); db.Execute(create);
                string sql = "INSERT INTO " + Quote(name) + " VALUES(" + string.Join(',', Enumerable.Range(1, columns.Length).Select(i => "@p" + i)) + ")";
                Execute(native, "BEGIN"); db.Execute("BEGIN");
                using (var command = native.CreateCommand())
                using (var statement = db.Prepare(sql).Statement!)
                {
                    command.CommandText = sql;
                    for (int i = 0; i < columns.Length; i++) command.Parameters.AddWithValue("@p" + (i + 1), DBNull.Value);
                    command.Prepare();
                    foreach (string?[] row in rows)
                    {
                        Assert.That(row, Has.Length.EqualTo(columns.Length));
                        for (int i = 0; i < row.Length; i++)
                        {
                            command.Parameters[i].Value = (object?)row[i] ?? DBNull.Value;
                            Assert.That(row[i] is { } value ? statement.BindText(i + 1, value) : statement.BindNull(i + 1), Is.EqualTo(ResultCode.Ok));
                        }
                        Assert.That(command.ExecuteNonQuery(), Is.EqualTo(1));
                        Assert.That(statement.Step(), Is.EqualTo(ResultCode.Done), db.LastError?.Message);
                        Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
                    }
                }
                Execute(native, "COMMIT"); db.Execute("COMMIT");
                var golden = rows.Select(r => r.Select(v => integerAffinity && long.TryParse(v, CultureInfo.InvariantCulture, out long number)
                    ? Cell.From(number) : Cell.From(v)).ToArray()).ToArray();
                string read = "SELECT * FROM " + Quote(name) + " ORDER BY rowid";
                Compare.Rows(golden, Query(native, read), "ordered", name);
                Compare.Rows(golden, All(db, read), "ordered", name);
            }
            const string sentence = "Now is the time for all good men to come to the aid of their country.";
            Rows("ordinary", ["a", "b"], [["1",null],["1","2"],["2","3"],["3","4"],["4","5"],["5",sentence],["6","'"+sentence+"'"],["7",sentence],["8",new string('X',999)]]);
            Rows("bom", ["x", "y"], [["2","3"],["4","5"],["two","3"],["4","5"]], integerAffinity:true);
            Rows("wide", Enumerable.Range(1,999).Select(i=>"c"+i).ToArray(), [Enumerable.Range(1,999).Select(i=>i.ToString(CultureInfo.InvariantCulture)).ToArray()]);
            Rows("tall", ["a"], Enumerable.Range(1,9999).Select(i=>new string?[]{i.ToString(CultureInfo.InvariantCulture)}).ToArray());
            Rows("pipe", ["x","y"], Enumerable.Range(1,5).Select(i=>new string?[]{i.ToString(CultureInfo.InvariantCulture),"this is "+i}).ToArray());
            Rows("quoted", ["a","b","c"], [["1","","11"],["2","x","22"],["3","\"","33"],["4","hello","44"],["5","55",""],["6","66","x"],["7","77","\""],["8","88","hello"],["","9","99"],["x","10","110"],["\"","11","121"],["hello","12","132"]]);
            Rows("newlines", ["a","b","c","d"], [["column1","column2","column3","column4"],["field1","field2","x3 \"\r\ndata\" 3","field4"],["x1","x2","x3 \"\ndata\" 3","x4"],["x1","x2\"x3","x3\"data\"3","x4"]]);
            Rows("blank", ["column1","column2","column3"], [["a","b"," "],["x","y",""],["p","q","r"]]);
            Rows("escape", ["a","b"], [["","hello"],["","hello"],["x\"y","hello"],["xy\"","hello"],["one","2"],["",null],["\"test 1\"",",test 2\r\n"],["test 3","test 4\n"]]);
            Rows("missing", ["a","b","c"], [["1","2","3"],["4","5",null],["6","7","8"]]);
            Rows("renamed", ["?","x_02","x_03","y","z_05","z_0","z_5","z_08"], [["0","x2","x3","y4","z5","z6","z7","z8"]]);
            Rows("case_names", ["COW_1","cow_2","CoW_3","cOw_4"], [["uuu","lll","ulu","lul"]]);
            Rows("unicode_names", ["あい","うえお"], [["1","2"]]);
            Rows("unicode_values", ["1","2"], [["あい","うえお"]]);
            Rows("child_csv", ["a","b","c"], [["111","222","333"],["abc","def","ghi"],["this","is a","test"],["one","two","three"],["this","is a","test"],["one","two","three"],["this","is a","test \"with quotes\""],["second","","line"],["this","\"is a\"","\"test \"\"with quotes\"\"\""],["\"second\"","","\"line\""]]);
            Rows("child_headers", ["abc","def","xy z"], [["This","is","a"],["test","...",""]]);
            Rows("child_skip", ["g","h","i"], [["j","k","l"],["m","n","o"]]);
            Rows("child_skipped_all", ["g","h","i"], []);
            Rows("child_temp", ["x"], [["abcdef"]], temporary:true);
            Rows("temp_import", ["a","b","c"], [["1","2","3"]], temporary:true);
            string quotedName=Regex.Match(Source("shell5.test"),"\\.import --csv shell5.csv '([^']+)'\\}").Groups[1].Value;
            Assert.That(quotedName.Length,Is.GreaterThan(40));
            Rows(quotedName,["x"],[]);
            Compare.Rows(Query(native,"PRAGMA integrity_check"), All(db,"PRAGMA integrity_check"), "ordered");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void FileBlobInputsKeepEmbeddedNullsAcrossBindingAndFinalization(Durability mode)
    {
        Source("shell7.test");
        M19UnusedJoinTests.WithDatabases(mode, (db, native) =>
        {
            byte[][] inputs = [[1,2,3,4],[1,0,3,4],(byte[])Query(native,"SELECT randomblob(200)")[0][0].ToValue()!];
            Execute(native,"CREATE TABLE f1(tn INTEGER PRIMARY KEY,x BLOB);CREATE TABLE f2(tn INTEGER PRIMARY KEY,x BLOB)");
            db.Execute("CREATE TABLE f1(tn INTEGER PRIMARY KEY,x BLOB);CREATE TABLE f2(tn INTEGER PRIMARY KEY,x BLOB)");
            for (int i=0;i<inputs.Length;i++)
            {
                string file=Path.GetTempFileName();
                try
                {
                    File.WriteAllBytes(file,inputs[i]);
                    byte[] bytes=File.ReadAllBytes(file);
                    Assert.That(new FileInfo(file).Length,Is.EqualTo(inputs[i].Length));
                    foreach(string table in new[]{"f1","f2"})
                    {
                        string sql=$"INSERT INTO {table} VALUES(@n,@x)";
                        using var command=native.CreateCommand();command.CommandText=sql;
                        command.Parameters.AddWithValue("@n",i+1);command.Parameters.AddWithValue("@x",bytes.ToArray());command.ExecuteNonQuery();
                        using var statement=db.Prepare(sql).Statement!;
                        statement.Bind(1,i+1);statement.BindBlob(2,bytes);
                        bytes.AsSpan().Fill(0x55);
                        Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));
                        bytes=inputs[i].ToArray();
                    }
                }
                finally {File.Delete(file);}
            }
            const string read="SELECT f1.tn,f1.x,f2.x,f1.x=f2.x FROM f1 JOIN f2 USING(tn) ORDER BY tn";
            Compare.Rows(Query(native,read),All(db,read),"ordered");
            Assert.That(db.Query(read).Select(r=>r[3].Integer),Is.EqualTo(new long[]{1,1,1}));
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ShellControlCharactersAndGeneratedInsertSqlRetainAllValues(Durability mode)
    {
        string source=Source("shellA.test");
        M19UnusedJoinTests.WithDatabases(mode,(db,native)=>
        {
            string setup=Regex.Match(source,@"do_execsql_test shellA-1.0 \{(.*?)\n\} \{\}",RegexOptions.Singleline).Groups[1].Value;
            Assert.That(setup,Does.Contain("unistr"));Execute(native,setup);db.Execute(setup);
            var queries=Regex.Matches(source,@"\{(SELECT[^{}]+)\}").Select(m=>m.Groups[1].Value).ToArray();
            Assert.That(queries.Length,Is.GreaterThanOrEqualTo(20));
            string t2=Regex.Match(source,@"db eval \{(\s*CREATE TABLE t2.*?);\s*\}",RegexOptions.Singleline).Groups[1].Value;
            Execute(native,t2);db.Execute(t2);
            foreach(string sql in queries)Compare.Rows(Query(native,sql),All(db,sql),"ordered",sql);
            var inserts=Regex.Matches(source,@"\} \{\n(INSERT INTO t1 VALUES.*?);\n\}",RegexOptions.Singleline);
            Assert.That(inserts,Has.Count.EqualTo(2));
            var golden=Query(native,"SELECT a,x FROM t1 WHERE a IN(1,2,6,7,8)");
            foreach(Match match in inserts)
            {
                string sql="DELETE FROM t1;"+match.Groups[1].Value;
                Execute(native,sql);db.Execute(sql);
                Compare.Rows(golden,Query(native,"SELECT a,x FROM t1"),"ordered");
                Compare.Rows(golden,All(db,"SELECT a,x FROM t1"),"ordered");
            }
            // The third original INSERT golden disables shell escaping. Its
            // actual ESC, LF and CR bytes must also survive SQL preparation.
            const string raw = "DELETE FROM t1;INSERT INTO t1 VALUES(1,'line with '' single quote');" +
                "INSERT INTO t1 VALUES(2,'\u001b[31mVT-100 codes\u001b[0m');" +
                "INSERT INTO t1 VALUES(6,'new\nline');INSERT INTO t1 VALUES(7,'carriage\rreturn');INSERT INTO t1 VALUES(8,'last line');";
            Execute(native,raw);db.Execute(raw);
            Compare.Rows(golden,Query(native,"SELECT a,x FROM t1"),"ordered");
            Compare.Rows(golden,All(db,"SELECT a,x FROM t1"),"ordered");
        });
    }

    [TestCase("Normal"), TestCase("Full")]
    public void ShellTraceAndUtf8ValueBranchesUseActualCallbacks(string mode)
    {
        Source("shell4.test");
        const string fixture="""
            proc trace {sql} {lappend ::observed $sql}
            set ::observed {}
            db trace trace
            do_test shell4-2.4 {db eval {CREATE TABLE t1(x);SELECT * FROM t1;};set ::observed} {{CREATE TABLE t1(x);} {SELECT * FROM t1;}}
            set ::observed {}
            do_test shell4-2.5 {db eval {SELECT * FROM t1;};set ::observed} {{SELECT * FROM t1;}}
            set ::observed {}
            do_test shell4-2.6 {db eval {SELECT * FROM t1;};set ::observed} {{SELECT * FROM t1;}}
            db trace {}
            do_execsql_test shell4-3.1 {SELECT 'squirrel'} squirrel
            do_execsql_test shell4-3.2 {SELECT 'pound: £'} {{pound: £}}
            finish_test
            """;
        var native=Run(fixture,"native",sourceFileName:"trace.test",durability:mode);
        var owned=Run(fixture,"puma",sourceFileName:"trace.test",durability:mode);
        Assert.That(M19OriginalSchedule.Assertions(native),Has.Count.EqualTo(5));
        M19OriginalSchedule.CompareTrace(native,owned,"test/shell4.test",mode);
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void CloneSequenceVacuumAndAnalyzeCounterpartsKeepCompleteFixtures(Durability mode)
    {
        Source("shell2.test");Source("multiplex.test");string child=Source("dotcmd01.sql");
        M19UnusedJoinTests.WithDatabases(mode,(db,native)=>
        {
            const string setup="CREATE TABLE t(id INTEGER PRIMARY KEY AUTOINCREMENT);INSERT INTO t VALUES(1),(2)";
            Execute(native,setup);db.Execute(setup);
            using var ownedCopy=Database.Open(":memory:");
            using var nativeCopy=new Native::Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");nativeCopy.Open();
            db.BackupTo(ownedCopy);native.BackupDatabase(nativeCopy);
            Compare.Rows(Query(nativeCopy,"SELECT max(seq) FROM sqlite_sequence"),All(ownedCopy,"SELECT max(seq) FROM sqlite_sequence"),"ordered");
            Assert.That(ownedCopy.Query("SELECT max(seq) FROM sqlite_sequence")[0][0].Integer,Is.EqualTo(2));
            // multiplex_set rounds the requested 4096 up to MAX_PAGE_SIZE=65536.
            // Keep both original 64 KiB inputs; VFS chunk names are not emulated.
            byte[] payload=(byte[])Query(native,"SELECT randomblob(65536)")[0][0].ToValue()!;
            const string create="CREATE TABLE t1(a,b)";Execute(native,create);db.Execute(create);
            for(int i=1;i<=2;i++)
            {
                Query(native,"INSERT INTO t1 VALUES(@a,@b)",new Dictionary<string,object>{{"@a",i},{"@b",payload}});
                db.Query("INSERT INTO t1 VALUES(?1,?2)",SqlValue.FromInteger(i),SqlValue.FromBlob(payload));
            }
            Execute(native,"VACUUM");db.Execute("VACUUM");
            Compare.Rows(Query(native,"SELECT * FROM t1"),All(db,"SELECT * FROM t1"),"ordered");
            Execute(native,"DROP TABLE t1");db.Execute("DROP TABLE t1");
            int start=child.IndexOf("CREATE TABLE t1",StringComparison.Ordinal);
            string sql=child[start..child.IndexOf(".eqp on",start,StringComparison.Ordinal)];
            Execute(native,sql);db.Execute(sql);
            Compare.Rows(Query(native,"SELECT * FROM sqlite_stat1 ORDER BY idx"),All(db,"SELECT * FROM sqlite_stat1 ORDER BY idx"),"ordered");
            Compare.Rows(Query(native,"SELECT * FROM t1 ORDER BY rowid"),All(db,"SELECT * FROM t1 ORDER BY rowid"),"ordered");
        });
    }

    [TestCase(Durability.Normal), TestCase(Durability.Full)]
    public void ImposterFixtureRetainsItsPublicIndexedReadContract(Durability mode)
    {
        string source=Source("imposter1.sql");
        string sql=source[source.IndexOf("CREATE TABLE t1",StringComparison.Ordinal)..source.IndexOf(".imposter T1BC",StringComparison.Ordinal)];
        M19UnusedJoinTests.WithDatabases(mode,(db,native)=>
        {
            Execute(native,sql);db.Execute(sql);
            const string read="SELECT b,c,rowid FROM t1 INDEXED BY t1bc ORDER BY b,c,rowid";
            Cell[][] golden=[[Cell.From("five"),Cell.From(6L),Cell.From(4L)],[Cell.From("two"),Cell.From(3L),Cell.From(1L)]];
            Compare.Rows(golden,Query(native,read),"ordered");Compare.Rows(golden,All(db,read),"ordered");
        });
    }
}
