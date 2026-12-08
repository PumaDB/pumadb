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
internal sealed class M19ExplainValueTests
{
    private const string Setup = """
        CREATE TABLE ex1(
          a INTEGER DEFAULT 54321,
          b TEXT DEFAULT "hello",
          c REAL DEFAULT 3.1415926
        );
        CREATE UNIQUE INDEX ex1i1 ON ex1(a);
        """;
    private const string Select = "SELECT a+528280977864, b*1.00001, c FROM ex1 ORDER BY +a, b DESC";

    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        foreach (var file in ledger.RootElement.GetProperty("files").EnumerateArray()
            .Where(f => f.GetProperty("owner").GetString()!.EndsWith("/M19ExplainValueTests.cs", StringComparison.Ordinal)))
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!,
                Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalExplainProgramsKeepConstantsDefaultsAndUniqueRebuilds(string id, Durability mode)
    {
        Oracle.Load();
        string folder = Path.Combine(Path.GetTempPath(), "pumadb-m19-explain-values-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db = Database.Open(Path.Combine(folder, "managed.db"), new()
            { QueryMemoryBytes = 1024, Storage = new() { Durability = mode } });
            using var native = new NativeConnection("Data Source=" + Path.Combine(folder, "native.db") + ";Pooling=False");
            native.Open();
            Execute(native, "PRAGMA journal_mode=WAL;PRAGMA synchronous=" + (mode == Durability.Full ? "FULL" : "NORMAL"));
            Both(Setup);
            if (id == "misc3-6.10")
            {
                Assert.That(Query(native, "EXPLAIN REINDEX").Any(r => r[1].ToValue() as string == "SorterCompare"), Is.True);
                Both("REINDEX");
            }
            else
            {
                var program = Query(native, "EXPLAIN " + Select);
                // vdbeaux.c AddInt64/AddReal stores these constants as two
                // 32-bit operands. Preserve the native golden independently.
                Assert.That(program.Any(r => r[1].ToValue() as string == "Int64" &&
                    (long)r[2].ToValue() == 456 && (long)r[4].ToValue() == 123), Is.True);
                Assert.That(program.Any(r => r[1].ToValue() as string == "Real" &&
                    (long)r[2].ToValue() == 2086323314 && (long)r[4].ToValue() == 1072693258), Is.True);
                Assert.That(program.Any(r => r[5].ToValue() as string == "hello"), Is.True);
                Assert.That(program.Any(r => (r[5].ToValue() as string)?.Contains(",-B", StringComparison.Ordinal) == true), Is.True);
            }
            Check(Select); // Keep the original empty input before adding companions.
            Both("INSERT INTO ex1 DEFAULT VALUES;INSERT INTO ex1 VALUES(NULL,'2',NULL),(NULL,'10',2.5)," +
                "(-528280977864,'abc',-0.125),(9223372036854775807,'3.5',4.25)," +
                "(-9223372036854775808,x'3132',3.5),(1,CAST(x'310032' AS TEXT),1);");
            Check(Select);
            Both("WITH RECURSIVE n(x) AS(VALUES(2) UNION ALL SELECT x+1 FROM n WHERE x<130) " +
                "INSERT INTO ex1 SELECT x,printf('%04d',130-x),x/3.0 FROM n");
            using var statement = db.Prepare(Select).Statement!;
            for (int repeat = 0; repeat < 2; repeat++)
            {
                Compare.Rows(Query(native, Select), Read(statement), "ordered");
                Assert.That(statement.GetStatus(StatementStatus.Sorts, reset: true), Is.EqualTo(1));
                Assert.That(statement.GetStatus(StatementStatus.SpillBytes, reset: true), Is.GreaterThan(0));
                statement.Reset();
                Both("REINDEX");
                Check("SELECT rowid,a,b,c FROM ex1 INDEXED BY ex1i1 ORDER BY a,rowid");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
            }
            // Rebuilding must not lose the unique constraint or its rollback.
            Both("SAVEPOINT s");
            Assert.That(db.TryExecute("INSERT INTO ex1 VALUES(2,'duplicate',0)"), Is.EqualTo(ResultCode.ConstraintUnique));
            Assert.That(Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(() =>
                Execute(native, "INSERT INTO ex1 VALUES(2,'duplicate',0)"))!.SqliteExtendedErrorCode, Is.EqualTo(2067));
            Both("ROLLBACK TO s;RELEASE s");
            Check(Select);
            Check("PRAGMA integrity_check");

            void Both(string sql) { Execute(native, sql); db.Execute(sql); }
            void Check(string sql) => Compare.Rows(Query(native, sql),
                db.Query(sql).Select(r => r.Select(CellValue).ToArray()).ToArray(), "ordered");
        }
        finally { Directory.Delete(folder, true); }
    }
}
