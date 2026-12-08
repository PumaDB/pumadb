extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using static PumaDB.SqliteParityTests.M19PlanAssertions;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19TransferPlanTests
{
    private static IEnumerable<TestCaseData> OriginalCases()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file=ledger.RootElement.GetProperty("files").EnumerateArray().Single(f=>f.GetProperty("path").GetString()=="test/with2.test");
        foreach(var item in file.GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(),Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(OriginalCases))]
    public void WithTransferCasesRetainOriginalMutationsAndLinearSourceWork(JsonElement item,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-transfer-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            void Both(string sql){db.Execute(sql);Execute(native,sql);}
            void Check(string sql)=>Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            Both("CREATE TABLE t1(a,b);CREATE TABLE t2(a,b)");
            string original=item.GetProperty("sql").GetString()!;
            // The original testfixture separately asserts its xfer counter.
            // RowCell/RowData perform the raw-record copy in native builds.
            bool rawCopy=Query(native,"EXPLAIN "+original).Any(r=>r[1].ToValue() as string is "RowData" or "RowCell");
            Assert.That(rawCopy,Is.EqualTo(item.GetProperty("nativeTransferCount").GetInt32()!=0));
            Both(original);Check("SELECT changes(),total_changes(),last_insert_rowid()");
            Check("SELECT * FROM t1");
            Both("INSERT INTO t2 VALUES(1,'one'),(NULL,x'0102'),(2.5,NULL),(1,'one');"+
                "WITH RECURSIVE n(x) AS(VALUES(1) UNION ALL SELECT x+1 FROM n WHERE x<257) INSERT INTO t2 SELECT x,x||'!' FROM n");
            using var statement=db.Prepare(original).Statement!;
            for(int pass=0;pass<2;pass++)
            {
                Both("SAVEPOINT s");
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done),db.LastError?.Message);
                Execute(native,original);
                Check("SELECT rowid,a,b FROM t1 ORDER BY rowid");
                Check("SELECT changes(),total_changes(),last_insert_rowid()");
                Assert.That(db.Changes,Is.EqualTo(261));
                // The managed counter includes both base and derived CTE rows.
                bool derived=item.GetProperty("id").GetString() is "with2-5.5" or "with2-5.7" or "with2-5.8";
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps,reset:true),Is.LessThanOrEqualTo(derived?522:261));
                Both("ROLLBACK TO s;RELEASE s");
                Check("SELECT count(*) FROM t1");Check("PRAGMA integrity_check");
                statement.Reset();
            }
            int managedCalls=0,nativeCalls=0;
            using var callback=db.RegisterScalar("observe",1,(context,args)=>{managedCalls++;context.SetResult(args[0]);});
            native.CreateFunction("observe",(object? value)=>{nativeCalls++;return value;});
            Both("ALTER TABLE t2 RENAME TO inputs;CREATE VIEW t2 AS SELECT observe(a) AS a,b FROM inputs");
            Both(original);Check("SELECT rowid,a,b FROM t1 ORDER BY rowid");
            Assert.That(nativeCalls,Is.EqualTo(261));Assert.That(managedCalls,Is.EqualTo(261));
        }
        finally{Directory.Delete(folder,true);}
    }
}
