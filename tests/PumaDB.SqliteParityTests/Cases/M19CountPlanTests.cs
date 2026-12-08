extern alias Native;

using System.Text.Json;
using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19CountPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,"tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source=ledger.RootElement.GetProperty("files").EnumerateArray().Single(f=>f.GetProperty("path").GetString()=="test/count.test");
        foreach(var item in source.GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!,item.GetProperty("sql").GetString()!,Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void CountShortcutRetainsNativeIndexChoiceAndActualBoundedWork(string id,string sql,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-count-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability,PageSize=1024}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA page_size=1024;PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            const string setup="CREATE TABLE t2(a,b);CREATE TABLE t1(a INTEGER PRIMARY KEY,b INT,c VARCHAR(1000));CREATE INDEX t1b ON t1(b);"+
                "INSERT INTO t1(a,b,c) VALUES(1,2,'count.test cases for NOT INDEXED');ANALYZE;UPDATE sqlite_stat1 SET stat='1000000 10' WHERE idx='t1b';ANALYZE sqlite_master;";
            db.Execute(setup);Execute(native,setup);
            Verify(id.StartsWith("count-2",StringComparison.Ordinal)?0:1);
            // Keep multiple rows on each leaf so a page walk and a row walk
            // have different observable progress bounds, even at 1 KiB.
            const string fill="WITH RECURSIVE n(x) AS(VALUES(2) UNION ALL SELECT x+1 FROM n WHERE x<2049) INSERT INTO t1 SELECT x,x,zeroblob(64) FROM n;INSERT INTO t2 SELECT a,b FROM t1;";
            db.Execute("SAVEPOINT s;"+fill);Execute(native,"SAVEPOINT s;"+fill);Verify(2049);
            db.Execute("ROLLBACK TO s;RELEASE s");Execute(native,"ROLLBACK TO s;RELEASE s");Verify(id.StartsWith("count-2",StringComparison.Ordinal)?0:1);
            void Verify(long count)
            {
                Assert.That(Query(native,"EXPLAIN "+sql).Any(r=>r[1].ToValue() as string=="Count"),Is.True,"Original Count opcode invariant");
                string scan=id=="count-7.3"?"SCAN t1 USING COVERING INDEX t1b":id=="count-7.4"?"SCAN t1":"SCAN t2";
                Assert.That(Query(native,"EXPLAIN QUERY PLAN "+sql).Select(r=>r[3].ToValue()),Is.EqualTo(new[]{scan}));
                using var statement=db.Prepare(sql).Statement!;
                Assert.That(statement.GetQueryPlan().Select(p=>p.Detail),Is.EqualTo(new[]{scan,"COUNT B-TREE CELLS"}));
                int ticks=0;db.SetProgressHandler(1,()=>{ticks++;return false;});
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Row));Assert.That(statement.GetInt64(0),Is.EqualTo(count));
                Assert.That(statement.Step(),Is.EqualTo(ResultCode.Done));db.SetProgressHandler(0,null);
                Assert.That(Query(native,sql)[0][0].ToValue(),Is.EqualTo(count));
                Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.Zero);
                Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero);
                Assert.That(ticks,Is.LessThan(count>10?count:30),"Page-cell counting must not visit every row");
            }
        }
        finally{Directory.Delete(folder,true);}
    }
    private static void Execute(NativeConnection db,string sql){using var command=db.CreateCommand();command.CommandText=sql;command.ExecuteNonQuery();}
    private static Cell[][] Query(NativeConnection db,string sql)
    {
        using var command=db.CreateCommand();command.CommandText=sql;using var reader=command.ExecuteReader();var rows=new List<Cell[]>();
        while(reader.Read())rows.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());return rows.ToArray();
    }
}
