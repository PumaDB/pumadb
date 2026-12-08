extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;
using static PumaDB.SqliteParityTests.M19PlanAssertions;
using static PumaDB.SqliteParityTests.M19CteMaterializationPlanTests;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19HavingPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/having.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalProgramComparisonsRetainGroupingWork(JsonElement item, Durability durability)
    {
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-having-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new() { Storage = new() { Durability = durability } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False"); native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (durability == Durability.Full ? "FULL" : "NORMAL"));
            void Both(string sql) { db.Execute(sql); Execute(native, sql); }
            Both(item.GetProperty("setupSql").GetString()!);
            string[] sql = item.GetProperty("sqlPair").EnumerateArray().Select(e => e.GetString()!).ToArray();
            string Program(string text) => JsonSerializer.Serialize(Query(native, "EXPLAIN " + text).Select(r => r[1..7]));
            bool equivalent = item.GetProperty("nativeProgramsEqual").GetBoolean();
            Assert.That(Program(sql[0]) == Program(sql[1]), Is.EqualTo(equivalent), "Original opcode,p1,p2,p3,p4,p5 comparison");

            int nativeArguments = 0, managedArguments = 0, nativeRandom = 0, managedRandom = 0;
            native.CreateFunction("observe", (long value) => { nativeArguments++; return value; });
            using var observe = db.RegisterScalar("observe", 1, (context, args) => { managedArguments++; context.SetResult(args[0]); });
            // Keep randomblob's nondeterministic registration and SQL spelling,
            // but control its returned bytes for repeatable typed-row comparison.
            // The unchanged native program comparison above uses the real builtin.
            bool random = item.GetProperty("id").GetString() == "having-3.2";
            if (random) native.CreateFunction("randomblob", (long _) => new byte[] { ++nativeRandom % 2 == 0 ? (byte)255 : (byte)0 });
            using var randomCallback = random ? db.RegisterScalar("randomblob", 1, (context, _) =>
                context.SetResult(SqlValue.FromBlob(new byte[] { ++managedRandom % 2 == 0 ? (byte)255 : (byte)0 }))) : null;

            void Check(bool populated)
            {
                int[] work = new int[2];
                for (int variant = 0; variant < sql.Length; variant++)
                foreach (bool measured in new[] { false, true })
                {
                    string text = measured ? sql[variant].Replace("sum(b)", "sum(observe(b))").Replace("count(*)", "sum(observe(1))") : sql[variant];
                    using var statement = db.Prepare(text).Statement!;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        nativeArguments = managedArguments = nativeRandom = managedRandom = 0;
                        statement.Reset();
                        Compare.Rows(Query(native, text), Read(statement), "multiset");
                        Assert.That(managedRandom, Is.EqualTo(nativeRandom), "Volatile predicates stay at their original evaluation frequency");
                        Assert.That(managedArguments, Is.EqualTo(nativeArguments), "Managed aggregate work matches native, including empty inputs");
                        if (measured) work[variant] = managedArguments;
                    }
                }
                if (equivalent) Assert.That(work[0], Is.EqualTo(work[1]), "HAVING and hand-written WHERE filter the same input work");
                else Assert.That(work[0], Is.GreaterThan(work[1]), "Nonbinary/volatile HAVING must retain the unfiltered aggregate input");
                if (populated) Assert.That(work[0], Is.GreaterThan(0), "Populated companion must exercise aggregation");
            }
            Check(false);
            Both("SAVEPOINT populated;DELETE FROM t1;" +
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<64) INSERT INTO t1 SELECT x%4,x FROM n;" +
                (item.GetProperty("id").GetString() == "having-2.8" ? "INSERT INTO t1 VALUES('alpha',1),('alpha',2),('beta',1);" : "") +
                "INSERT INTO t2 SELECT a,b FROM t1");
            Check(true);
            Both("ROLLBACK TO populated;RELEASE populated"); Check(false);
            foreach (string check in new[] { "PRAGMA integrity_check", "SELECT changes(),total_changes(),last_insert_rowid()" })
                Compare.Rows(Query(native, check), db.Query(check).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }
}
