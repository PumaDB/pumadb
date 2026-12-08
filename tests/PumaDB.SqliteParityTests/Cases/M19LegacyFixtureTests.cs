extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19LegacyFixtureTests
{
    private static IEnumerable<TestCaseData> UpsertCases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/upsert1.test");
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(UpsertCases))]
    public void LegacyUpsertCountRowsKeepEveryMutationAndCounter(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-upsert-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var managed = Database.Open(Path.Combine(folder, "managed.db"), new() {Storage=new(){Durability=durability}});
            using var original = Open("original"); using var retained = Open("retained");
            string insert = item.GetProperty("insertSql").GetString()!, select = item.GetProperty("selectSql").GetString()!;
            string Retained(string sql) => sql.Replace("PRAGMA count_changes=ON;", "").Replace("PRAGMA count_changes=OFF;", "");
            Cell[][] rows = [[Cell.From("four"),Cell.From(1L)],[Cell.From("one"),Cell.From(3L)],
                [Cell.From("three"),Cell.From(2L)],[Cell.From("two"),Cell.From(1L)]];
            RunFixture();
            Both("SAVEPOINT repeated"); RunFixture(); Both("ROLLBACK TO repeated;RELEASE repeated"); Check();

            void RunFixture()
            {
                Compare.Rows([[Cell.From(1L)]], Query(original, insert), "ordered", "Original upsert1-400 legacy count row");
                Execute(retained, Retained(insert)); managed.Execute(Retained(insert));
                CheckCounters();
                Compare.Rows(rows, Query(original, select), "ordered", "Original upsert1-410 complete golden");
                Compare.Rows(rows, Query(retained, Retained(select)), "ordered");
                using var statement = managed.Prepare(Retained(select)).Statement!;
                Compare.Rows(rows, Read(statement), "ordered");
                statement.Reset(); Compare.Rows(rows, Read(statement), "ordered");
                Check();
            }
            void CheckCounters()
            {
                const string sql = "SELECT changes(),total_changes(),last_insert_rowid()";
                var expected = Query(original, sql); Compare.Rows(expected, Query(retained, sql), "ordered");
                Compare.Rows(expected, managed.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
            }
            void Check()
            {
                CheckCounters();
                foreach (string sql in new[] { "SELECT rowid,a,b FROM t2 ORDER BY rowid", "PRAGMA integrity_check" })
                {
                    var expected = Query(original, sql); Compare.Rows(expected, Query(retained, sql), "ordered");
                    Compare.Rows(expected, managed.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
                }
            }
            void Both(string sql) { Execute(original, sql); Execute(retained, sql); managed.Execute(sql); }
            NativeConnection Open(string name)
            {
                var db = new NativeConnection("Data Source=" + Path.Combine(folder,name+".db") + ";Pooling=False"); db.Open();
                Execute(db, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
                return db;
            }
        }
        finally { Directory.Delete(folder,true); }
    }

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/select7.test");
        foreach (var item in source.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void MultirowValuesRetainTheOriginalLegacyFixtureWithoutEnablingDqs(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-legacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var managed = Database.Open(Path.Combine(folder, "managed.db"), new() {Storage=new(){Durability=durability,PageSize=1024}});
            using var original = Open("original", 1);
            using var retained = Open("retained", 0);
            managed.Limits.Set(LimitCategory.CompoundSelect, 10);
            string originalSql = item.GetProperty("sql").GetString()!;
            string retainedSql = originalSql.Replace("\"\"", "''", StringComparison.Ordinal);
            Both("CREATE TABLE t1(a,b,c)");
            Insert(); Check();
            Both("SAVEPOINT repeated"); Insert(); Both("ROLLBACK TO repeated;RELEASE repeated"); Check();

            void Insert()
            {
                Execute(original, originalSql); Execute(retained, retainedSql); managed.Execute(retainedSql);
                const string counters = "SELECT changes(),total_changes(),last_insert_rowid()";
                Compare.Rows(Query(original,counters),Query(retained,counters),"ordered");
                using var statement = managed.Prepare(counters).Statement!;
                Compare.Rows(Query(retained,counters),Read(statement),"ordered");
            }
            void Check()
            {
                foreach (string sql in new[]{"SELECT rowid,a,b,c FROM t1 ORDER BY rowid","SELECT count(*) FROM t1","PRAGMA integrity_check"})
                {
                    var expected = Query(original,sql);
                    if (sql.Contains("count(*)")) Compare.Rows([[Cell.From(16L)]],expected,"ordered","Original select7-6.9 golden");
                    Compare.Rows(expected,Query(retained,sql),"ordered");
                    using var statement = managed.Prepare(sql).Statement!;
                    Compare.Rows(expected,Read(statement),"ordered");
                }
            }
            void Both(string sql) { Execute(original,sql); Execute(retained,sql); managed.Execute(sql); }
            NativeConnection Open(string name,int dqs)
            {
                var db = new NativeConnection("Data Source="+Path.Combine(folder,name+".db")+";Pooling=False");db.Open();
                Execute(db,"PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
                Assert.That(SQLitePCL.raw.sqlite3_db_config(db.Handle!,1013,dqs,out _),Is.Zero);
                SQLitePCL.raw.sqlite3_limit(db.Handle!,4,10);
                return db;
            }
        }
        finally { Directory.Delete(folder,true); }
    }
}
