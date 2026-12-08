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
internal sealed class M19AttachmentFixtureTests
{
    private static IEnumerable<TestCaseData> Cases()
    {
        using var ledger = JsonDocument.Parse(File.ReadAllText(Path.Combine(Oracle.Root,
            "tests/PumaDB.SqliteParityTests/UpstreamM19/manual-equivalents.json")));
        var file = ledger.RootElement.GetProperty("files").EnumerateArray().Single(f => f.GetProperty("path").GetString() == "test/attach.test");
        foreach (var item in file.GetProperty("cases").EnumerateArray())
        foreach (var parameter in item.GetProperty("parameters").EnumerateArray())
            yield return new TestCaseData(item.Clone(), Enum.Parse<Durability>(parameter.GetProperty("durability").GetString()!))
                .SetName(parameter.GetProperty("managedTest").GetString()!);
    }

    [TestCaseSource(nameof(Cases))]
    public void OriginalLockAndUriFixturesRetainSupportedContracts(JsonElement item, Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-attach-fixture-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
        try
        {
            if(item.GetProperty("id").GetString()=="attach-11.1") CheckLongUri(item,durability);
            else CheckLocking(folder,durability);
        }
        finally { Directory.Delete(folder,true); }
    }

    private static void CheckLongUri(JsonElement item,Durability durability)
    {
        using var original=new NativeConnection("Data Source=file::memory:;Pooling=False");original.Open();
        using var retained=new NativeConnection("Data Source=file::memory:;Pooling=False");retained.Open();
        using var managed=Database.Open(":memory:",new(){Uri=true,Storage=new(){Durability=durability}});
        string sql=item.GetProperty("sql").GetString()!, privateSql=sql.Replace("cache=shared","cache=private",StringComparison.Ordinal);
        Cell[][] golden=[[Cell.From(1L),Cell.From(2L)],[Cell.From(3L),Cell.From(4L)]];
        Compare.Rows(golden,Query(original,sql),"ordered","Original 9000-character URI golden");
        Compare.Rows(golden,Query(retained,privateSql),"ordered");
        managed.Execute(privateSql);
        Compare.Rows(golden,managed.Query("SELECT * FROM aux1.t1").Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        foreach(string mutate in new[]{"SAVEPOINT change;UPDATE aux1.t1 SET y=y+10", "ROLLBACK TO change;RELEASE change"})
        {
            Execute(original,mutate);Execute(retained,mutate);managed.Execute(mutate);
            foreach(string check in new[]{"SELECT x,y FROM aux1.t1 ORDER BY x","SELECT changes(),total_changes(),last_insert_rowid()","PRAGMA aux1.integrity_check"})
            {
                var expected=Query(original,check);Compare.Rows(expected,Query(retained,check),"ordered");
                using var statement=managed.Prepare(check).Statement!;
                Compare.Rows(expected,Read(statement),"ordered");statement.Reset();Compare.Rows(expected,Read(statement),"ordered");
            }
        }
    }

    private static void CheckLocking(string folder,Durability durability)
    {
        // Preserve the original rollback-journal assertion on native SQLite.
        // Its EXCLUSIVE lock excludes readers; WAL intentionally does not.
        string originalPath=Path.Combine(folder,"original.db");
        using var originalOwner=new NativeConnection("Data Source="+originalPath+";Pooling=False");originalOwner.Open();
        using var originalReader=new NativeConnection("Data Source=:memory:");originalReader.Open();
        Execute(originalOwner,"PRAGMA journal_mode=DELETE;CREATE TABLE t1(x);BEGIN EXCLUSIVE");
        Assert.That(SQLitePCL.raw.sqlite3_prepare_v2(originalReader.Handle!,"ATTACH '"+originalPath+"' AS t2",out var ns),Is.Zero);
        using(ns)
        {
            Assert.That(SQLitePCL.raw.sqlite3_step(ns),Is.EqualTo(5));
            Assert.That(SQLitePCL.raw.sqlite3_errmsg(originalReader.Handle!).utf8_to_string(),Is.EqualTo("database is locked"));
            Assert.That(SQLitePCL.raw.sqlite3_errcode(originalReader.Handle!),Is.EqualTo(5),"Original attach-8.4 error code");
        }
        Execute(originalOwner,"ROLLBACK");

        string nativePath=Path.Combine(folder,"native-wal.db"),managedPath=Path.Combine(folder,"managed-wal.db");
        using var nativeOwner=new NativeConnection("Data Source="+nativePath+";Pooling=False");nativeOwner.Open();
        using var nativeReader=new NativeConnection("Data Source=:memory:");nativeReader.Open();
        using var owner=Database.Open(managedPath,new(){Storage=new(){Durability=durability}});
        using var reader=Database.Open(":memory:",new(){Storage=new(){Durability=durability}});
        Execute(nativeOwner,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
        const string setup="CREATE TABLE t1(x);INSERT INTO t1 VALUES(1);BEGIN EXCLUSIVE;UPDATE t1 SET x=2";
        Execute(nativeOwner,setup);owner.Execute(setup);
        Execute(nativeReader,"ATTACH '"+nativePath+"' AS t2");reader.Execute("ATTACH '"+managedPath+"' AS t2");
        void Check(long value)
        {
            const string sql="SELECT x FROM t2.t1";var expected=Query(nativeReader,sql);
            Compare.Rows([[Cell.From(value)]],expected,"ordered");
            Compare.Rows(expected,reader.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        }
        Check(1);Execute(nativeOwner,"ROLLBACK");owner.Execute("ROLLBACK");Check(1);
        Execute(nativeOwner,"BEGIN EXCLUSIVE;UPDATE t1 SET x=2;COMMIT");owner.Execute("BEGIN EXCLUSIVE;UPDATE t1 SET x=2;COMMIT");Check(2);
        Execute(nativeReader,"DETACH t2");reader.Execute("DETACH t2");
        Assert.That(reader.GetDatabases().Any(d=>d.Schema=="t2"),Is.False);
    }
}
