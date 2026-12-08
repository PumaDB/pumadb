extern alias Native;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Vm;
using SQLitePCL;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;
using static PumaDB.SqliteParityTests.M19UnusedJoinTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19DistinctPlanTests
{
    internal static readonly Lazy<JsonElement[]> Original = new(() => M19TclAdapterTests.Run(
        File.ReadAllText(Path.Combine(Oracle.Root, "vendor/sqlite/source/test/distinct.test")),
        "native", sourceFileName: "distinct.test"));

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f =>
            f.GetProperty("owner").GetString()!.EndsWith("/M19DistinctPlanTests.cs", StringComparison.Ordinal));
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalDistinctProgramsRetainUniquenessAndTemporaryWork(JsonElement item, Durability mode)
    {
        string id = item.GetProperty("id").GetString()!;
        var assertions = Original.Value.Where(e => e.GetProperty("kind").GetString() == "assertion-end").ToArray();
        Assert.That(assertions, Has.Length.EqualTo(86));
        Assert.That(assertions.All(e => e.GetProperty("status").GetString() == "passed"), Is.True);
        var original = assertions.Single(e => e.GetProperty("id").GetString() == id);
        using var detail = JsonDocument.Parse(original.GetProperty("detail").GetString()!);
        string expected = item.GetProperty("originalExpected").GetString()!;
        Assert.That(detail.RootElement.GetProperty("expected").GetString(), Is.EqualTo(expected));
        Assert.That(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(detail.RootElement.GetProperty("command").GetString()!))),
            Is.EqualTo(item.GetProperty("commandSha256").GetString()));
        var originalSql = Original.Value.Where(e => e.GetProperty("kind").GetString() == "sql-start" && e.GetProperty("id").GetString() == id)
            .Select(e => { using var d = JsonDocument.Parse(e.GetProperty("detail").GetString()!); return d.RootElement.GetProperty("sql").GetString(); });
        Assert.That(originalSql, Is.EqualTo(item.GetProperty("explainSql").EnumerateArray().Select(e => e.GetString())));

        WithDatabases(mode, (db, native) =>
        {
            string setup=item.GetProperty("setupSql").GetString()!;
            if(setup.Length!=0)Both(setup);
            string sql = item.GetProperty("sql").GetString()!;
            int group = item.GetProperty("group").GetInt32();
            if(group==4)
            {
                string explain=item.GetProperty("explainSql")[0].GetString()!;
                using(var program=db.Prepare(explain).Statement!)
                {
                    var rows=Read(program);
                    Assert.That(rows[0][1].ToValue(),Is.EqualTo("Init"));
                    Assert.That(rows.Any(r=>Equals(r[1].ToValue(),"Halt")),Is.True);
                    Assert.That(program.Reset(),Is.EqualTo(ResultCode.Ok));
                    Compare.Rows(rows,Read(program),"ordered");
                }
                // The original >64-column regression must compile without
                // performing CREATE's side effects, then execute successfully.
                Compare.Rows(Query(native,"SELECT count(*) FROM sqlite_schema"),
                    M19DeleteLegacyTests.All(db,"SELECT count(*) FROM sqlite_schema"),"ordered");
                Compare.Rows(M19DeleteLegacyTests.All(native,sql),M19DeleteLegacyTests.All(db,sql),"ordered");
                if(sql.TrimStart().StartsWith("CREATE",StringComparison.OrdinalIgnoreCase))
                    Compare.Rows(Query(native,"SELECT * FROM t2"),M19DeleteLegacyTests.All(db,"SELECT * FROM t2"),"ordered");
                return;
            }
            using var statement = db.Prepare(sql).Statement!;
            Assert.That(statement, Is.Not.Null, db.LastError?.Message);
            var plan = ((SelectCommand)statement.Program.Command).Plan;
            var strategy = plan.BindingState?.Properties?.Distinct ?? Database.DistinctStrategy.Unordered;
            if (group == 1)
                Assert.That(strategy == Database.DistinctStrategy.Unique, Is.EqualTo(expected == "1"),
                    "The actual executor must omit duplicate work only when uniqueness is proved");
            else
            {
                var descriptions = statement.GetQueryPlan().Select(p => p.Detail).ToArray();
                Assert.That(descriptions.Contains("USE TEMP B-TREE FOR DISTINCT"), Is.EqualTo(group == 2 && expected.Contains("hash")),
                    "Unordered duplicate storage must match the original positive/negative invariant");
                if (group == 2)
                    Assert.That(descriptions.Any(p => p.Contains("ORDER BY", StringComparison.Ordinal)), Is.EqualTo(expected.Contains("btree")),
                        "The original temporary sorter remains independently observable");
            }
            // First preserve the original empty or fully populated fixture.
            Check(null); Check(null);
            Both("SAVEPOINT populated");
            if (group == 1)
                Both("INSERT INTO t1 VALUES('a',NULL,NULL,NULL),('a',NULL,NULL,NULL),('x',1,2,'x'),('y',1,3,'y'),('y',2,3,'z');" +
                    "INSERT INTO t2 VALUES(1,'a'),(2,'a'),(3,'b');INSERT INTO t3 VALUES('a','same'),('b','same');" +
                    "INSERT INTO t4 VALUES('a',1,2,'x'),('a',1,3,'y'),('b',2,3,'z')");
            else if (group == 2) Both("INSERT INTO t1 VALUES('q','r','s'),('q','r','s')");
            else Both("INSERT INTO t3 VALUES(NULL,3,6),(NULL,3,7)");
            Check(1); Check(2); Check(null);
            Both("ROLLBACK TO populated;RELEASE populated"); Check(null);
            Compare.Rows(Query(native, "SELECT changes(),total_changes(),last_insert_rowid()"),
                [[Cell.From(db.Changes), Cell.From(db.TotalChanges), Cell.From(db.LastInsertRowId)]], "ordered");
            Compare.Rows(Query(native, "PRAGMA integrity_check"), M19DeleteLegacyTests.All(db, "PRAGMA integrity_check"), "ordered");
            void Both(string text) { Execute(native, text); db.Execute(text); }
            void Check(long? binding)
            {
                if (statement.ParameterCount != 0)
                    Assert.That(binding is { } n ? statement.Bind(1,n) : statement.BindNull(1), Is.EqualTo(ResultCode.Ok));
                Compare.Rows(NativeRows(native, sql, binding), Read(statement), "multiset");
                Assert.That(statement.Reset(), Is.EqualTo(ResultCode.Ok));
            }
        });
    }

    [Test]
    public void SortedDistinctAppliesLimitsAfterDuplicateRemovalAndCanSpill(
        [Values(Durability.Normal,Durability.Full)] Durability mode,
        [Values("UTF-8","UTF-16le","UTF-16be")] string encoding)
    {
        WithDatabases(mode,(db,native)=>
        {
            Both("PRAGMA encoding='"+encoding+"';CREATE TABLE t(a TEXT,b);"+
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<4096) "+
                "INSERT INTO t SELECT CASE WHEN x%17=0 THEN NULL ELSE printf('%03d',x%64) END,x%64 FROM n");
            foreach(string order in new[]{"a,b","a DESC NULLS LAST,b DESC","a,b DESC"})
            {
                string sql="SELECT DISTINCT a,b FROM t NOT INDEXED ORDER BY "+order+" LIMIT ?1 OFFSET ?2";
                using var statement=db.Prepare(sql).Statement!;
                Assert.That(statement.GetQueryPlan().Any(p=>p.Detail=="USE TEMP B-TREE FOR DISTINCT"),Is.True,
                    "LIMIT keeps early duplicate removal before bounded top-N admission");
                foreach(var limits in new[]{(1,0),(10,7),(-1,0),(20,200),(0,0),(10,7)})
                {
                    statement.Bind(1,limits.Item1);statement.Bind(2,limits.Item2);
                    Compare.Rows(Query(native,sql,new Dictionary<string,object>{{"?1",limits.Item1},{"?2",limits.Item2}}),
                        Read(statement),"ordered");
                    Assert.That(statement.GetStatus(StatementStatus.SpillBytes,true),
                        limits.Item1==0?Is.Zero:Is.GreaterThan(0),"Observe the actual bounded sorter, not a top-N prefix of duplicate input");
                    Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
                }
            }
            const string shared="SELECT DISTINCT a,b FROM t NOT INDEXED ORDER BY a,b";
            using var full=db.Prepare(shared).Statement!;
            if(encoding=="UTF-8")
                Assert.That(((SelectCommand)full.Program.Command).Plan.BindingState?.Properties?.Distinct,
                    Is.EqualTo(Database.DistinctStrategy.OrderedSet));
            Compare.Rows(Query(native,shared),Read(full),"ordered");
            Assert.That(full.GetStatus(StatementStatus.SpillBytes,true),Is.GreaterThan(0));
            // A different order expression keeps the separate duplicate set.
            const string fallback="SELECT DISTINCT a,b FROM t NOT INDEXED ORDER BY +a,b LIMIT 10 OFFSET 7";
            using var control=db.Prepare(fallback).Statement!;
            Assert.That(control.GetQueryPlan().Any(p=>p.Detail=="USE TEMP B-TREE FOR DISTINCT"),Is.True);
            Compare.Rows(Query(native,fallback),Read(control),"ordered");
            void Both(string text){Execute(native,text);db.Execute(text);}
        },queryMemoryBytes:4096);
    }

    [Test]
    public void FixedUniqueKeysRetainNullAndRowDependentNegativeControls(
        [Values(Durability.Normal,Durability.Full)] Durability mode)
    {
        WithDatabases(mode,(db,native)=>
        {
            const string setup="CREATE TABLE t(a,b,c,UNIQUE(a,b));"+
                "INSERT INTO t VALUES(1,NULL,1),(1,NULL,1),(NULL,2,NULL),(NULL,2,NULL),(1,2,1),(2,2,2);"+
                "CREATE TABLE n(a,b NOT NULL,c,UNIQUE(a,b));"+
                "INSERT INTO n VALUES(NULL,2,NULL),(NULL,2,NULL),(1,2,1),(2,2,2)";
            Execute(native,setup);db.Execute(setup);
            foreach(string sql in new[]{"SELECT DISTINCT b FROM t WHERE a=1",
                "SELECT DISTINCT b FROM n WHERE a IS NULL","SELECT DISTINCT b FROM n WHERE a=c",
                "SELECT DISTINCT b FROM n WHERE a IN(1,2)","SELECT DISTINCT b FROM n WHERE a=1"})
            {
                using var statement=db.Prepare(sql).Statement!;
                Compare.Rows(Query(native,sql),Read(statement),"multiset");
                Assert.That(statement.Reset(),Is.EqualTo(ResultCode.Ok));
                Compare.Rows(Query(native,sql),Read(statement),"multiset");
            }
        });
    }

    private static Cell[][] NativeRows(NativeConnection db, string sql, long? binding)
    {
        Assert.That(raw.sqlite3_prepare_v2(db.Handle!, sql, out var statement), Is.Zero);
        using (statement)
        {
            if (raw.sqlite3_bind_parameter_count(statement) != 0)
                Assert.That(binding is { } n ? raw.sqlite3_bind_int64(statement,1,n) : raw.sqlite3_bind_null(statement,1), Is.Zero);
            var rows = new List<Cell[]>(); int code;
            while ((code = raw.sqlite3_step(statement)) == raw.SQLITE_ROW)
            {
                var row = new Cell[raw.sqlite3_column_count(statement)];
                for (int i=0;i<row.Length;i++) row[i]=Cell.From(raw.sqlite3_column_type(statement,i) switch
                {
                    raw.SQLITE_INTEGER => (object)raw.sqlite3_column_int64(statement,i),
                    raw.SQLITE_FLOAT => raw.sqlite3_column_double(statement,i),
                    raw.SQLITE_TEXT => raw.sqlite3_column_text(statement,i).utf8_to_string(),
                    raw.SQLITE_BLOB => raw.sqlite3_column_blob(statement,i).ToArray(),
                    _ => null
                });
                rows.Add(row);
            }
            Assert.That(code, Is.EqualTo(raw.SQLITE_DONE)); return rows.ToArray();
        }
    }
}
