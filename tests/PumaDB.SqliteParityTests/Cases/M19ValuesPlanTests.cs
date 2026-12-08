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
internal sealed class M19ValuesPlanTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger=JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var source=ledger.RootElement.GetProperty("files").EnumerateArray().Single(f=>f.GetProperty("path").GetString()=="test/values.test");
        foreach(var item in source.GetProperty("cases").EnumerateArray())
        foreach(var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.GetProperty("id").GetString()!,item.GetProperty("sql").GetString()!,
                item.GetProperty("originalPlan").GetString()!,Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalValuesPlansRetainCompactSegmentsWindowsAndCompleteResults(string id,string sql,string originalPlan,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-values-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            const string setup="CREATE TABLE t1(a,b);CREATE TABLE t2(x,y);BEGIN";
            db.Execute(setup);Execute(native,setup);
            // Keep the original native tree assertion independently of the
            // managed plan's vocabulary and hierarchy.
            Assert.That(Words(NativeGraph(native,sql)),Is.EqualTo(Words(originalPlan)),id+" original EQP golden");
            using var statement=db.Prepare(sql).Statement!;
            var plan=statement.GetQueryPlan().Select(p=>p.Detail).ToArray();
            int[] groups=id switch
            {
                "values-15.4"=>[3],"values-15.5"=>[6,3],"values-15.7"=>[4],
                "values-16.3"=>[3,4],"values-16.5"=>[3],"values-16.7"=>[2,3,4],
                _=>throw new InvalidDataException(id)
            };
            Assert.That(plan.Where(p=>p.EndsWith("-ROW VALUES CLAUSE",StringComparison.Ordinal)),
                Is.EqualTo(groups.Select(n=>$"SCAN {n}-ROW VALUES CLAUSE")));
            int windows=id is "values-15.5" or "values-15.7"?0:id=="values-16.7"?2:1;
            Assert.That(plan.Count(p=>p=="WINDOW PARTITION"),Is.EqualTo(windows));
            var actual=new List<Cell[]>();ResultCode result;
            while((result=statement.Step())==ResultCode.Row)
                actual.Add(Enumerable.Range(0,statement.ColumnCount).Select(i=>CellValue(statement.CopyValue(i))).ToArray());
            Assert.That(result,Is.EqualTo(ResultCode.Done),db.LastError?.Message);
            Compare.Rows(Query(native,sql),actual.ToArray(),"ordered");
            Assert.That(statement.GetStatus(StatementStatus.Sorts),Is.Zero);
            Assert.That(statement.GetStatus(StatementStatus.SpillBytes),Is.Zero);
            // A VALUES cross product visits six outer rows and three inner
            // rows per outer row. The other fixtures have no scanned input.
            Assert.That(statement.GetStatus(StatementStatus.FullScanSteps),Is.EqualTo(id=="values-15.5"?24:0));
            foreach(string query in new[]{"SELECT * FROM t1 ORDER BY rowid","SELECT changes(),total_changes(),last_insert_rowid()","PRAGMA integrity_check"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            db.Execute("ROLLBACK");Execute(native,"ROLLBACK");
            Assert.That(db.Query("SELECT count(*) FROM t1")[0][0].Integer,Is.Zero);
        }
        finally{Directory.Delete(folder,true);}
    }

    [Test]
    public void RetainedFts4ModuleAcceptsTheOriginalMultiRowValuesFixture()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        const string sql="CREATE VIRTUAL TABLE ft USING fts4(x);INSERT INTO ft VALUES('one'),('two')";
        db.Execute(sql);Execute(native,sql);
        const string query="SELECT rowid,x FROM ft ORDER BY rowid";
        Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        Assert.That(db.Query(query).Select(r=>r[1].GetText()),Is.EqualTo(new[]{"one","two"}));
    }

}
