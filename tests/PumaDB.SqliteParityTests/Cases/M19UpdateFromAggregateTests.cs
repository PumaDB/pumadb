extern alias Native;

using NativeConnection = Native::Microsoft.Data.Sqlite.SqliteConnection;
using PumaDB.Api;
using PumaDB.Core;
using PumaDB.SqliteParity;
using PumaDB.Storage;
using PumaDB.Values;

namespace PumaDB.SqliteParityTests;

[TestFixture, NonParallelizable, Category("SqliteParity"), Category("SqliteFast"), Category("M19")]
internal sealed class M19UpdateFromAggregateTests
{
    [TestCase(false,Durability.Normal)]
    [TestCase(true,Durability.Normal)]
    [TestCase(false,Durability.Full)]
    [TestCase(true,Durability.Full)]
    public void AggregateUpdateFromRetainsTargetIdentityAndStatementRollback(bool withoutRowid,Durability durability)
    {
        string folder=Path.Combine(Path.GetTempPath(),"pumadb-m19-update-aggregate-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        try
        {
            using var db=Database.Open(Path.Combine(folder,"managed.db"),new(){Storage=new(){Durability=durability}});
            using var native=new NativeConnection("Data Source="+Path.Combine(folder,"native.db")+";Pooling=False");native.Open();
            Execute(native,"PRAGMA journal_mode=WAL;PRAGMA synchronous="+(durability==Durability.Full?"FULL":"NORMAL"));
            // Shadow every SQL rowid alias. The update must retain its internal
            // target identity, including the real rowid 0 and composite PKs.
            Both("CREATE TABLE t("+(withoutRowid?"id INTEGER,k TEXT,a,b,rowid,oid,_rowid_,PRIMARY KEY(id,k)) WITHOUT ROWID":"id INTEGER PRIMARY KEY,k TEXT,a,b,rowid,oid,_rowid_)")+";"+
                "CREATE TABLE s(x,y);INSERT INTO t VALUES(0,'a',10,20,'r','o','u'),(1,'b',30,40,'s','p','v');"+
                "INSERT INTO s VALUES(1000,2000),(3000,4000);SAVEPOINT original");
            foreach(string sql in new[]{
                "UPDATE t AS target SET (a,b)=(SELECT max(s.x) OVER(PARTITION BY sum((SELECT s.y))),2) FROM s",
                "UPDATE t SET a=sum(s.x),b=s.y FROM s",
                "UPDATE t SET a=max(s.x),b=s.y FROM s WHERE id>=1",
                "UPDATE t SET a=sum(s.x),b=99 FROM s WHERE 0",
                "DELETE FROM s",
                "UPDATE t SET a=sum(s.x),b=98 FROM s",
                "ROLLBACK TO original",
                "DELETE FROM t",
                "UPDATE t SET a=sum(s.x) FROM s",
                "ROLLBACK TO original"})
            {Both(sql);Observe();}
            Both("DELETE FROM s;INSERT INTO s VALUES(9223372036854775807,1),(2,2)");
            const string overflow="UPDATE t SET a=sum(s.x),b=97 FROM s";
            Assert.Throws<Native::Microsoft.Data.Sqlite.SqliteException>(()=>Execute(native,overflow));
            Assert.That(Assert.Throws<EngineException>(()=>db.Execute(overflow))!.Message,Is.EqualTo("integer overflow"));Observe();
            Both("ROLLBACK TO original;RELEASE original");Observe();
            void Both(string sql){Execute(native,sql);db.Execute(sql);}
            void Observe()
            {
                foreach(string sql in new[]{"SELECT * FROM t ORDER BY id,k","SELECT changes(),total_changes(),last_insert_rowid()","PRAGMA integrity_check"})
                    Compare.Rows(Query(native,sql),db.Query(sql).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            }
        }
        finally{Directory.Delete(folder,true);}
    }

    [Test]
    public void AggregateUpdateFromVirtualTablePreservesEmptyInputInsertion()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE VIRTUAL TABLE r USING rtree(id,x1,x2);CREATE TABLE s(x);INSERT INTO s VALUES(2),(3)";
        Execute(native,setup);db.Execute(setup);
        long[] nativeTotals=[7,10,15,19],managedTotals=[6,9,13,16],nativeRowids=[1,2,1,1];int step=0;
        foreach(string sql in new[]{"UPDATE r SET x1=sum(s.x),x2=100 FROM s","INSERT INTO r VALUES(2,0,100)",
            "UPDATE r SET x1=sum(s.x),x2=200 FROM s","UPDATE r SET x1=sum(s.x),x2=300 FROM s WHERE 0"})
        {
            Execute(native,sql);db.Execute(sql);
            foreach(string query in new[]{"SELECT * FROM r ORDER BY id","SELECT changes()","PRAGMA integrity_check"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
            // Retain the established module-logical boundary explicitly:
            // native reserves implicit rowids and flushes delete/insert nodes
            // separately; Puma coalesces node writes. Successful virtual-table
            // callbacks now expose their rowid like SQLite, including an
            // aggregate update's synthetic insertion into an empty table.
            const string counters="SELECT total_changes(),last_insert_rowid()";
            Compare.Rows([[Cell.From(nativeTotals[step]),Cell.From(nativeRowids[step])]],Query(native,counters),"ordered");
            Compare.Rows([[Cell.From(managedTotals[step]),Cell.From(nativeRowids[step])]],db.Query(counters).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");step++;
        }
    }

    [Test]
    public void AggregateUpdateFromViewRunsInsteadOfTriggerForItsSyntheticEmptyRow()
    {
        using var db=Database.Open(":memory:");using var native=new NativeConnection("Data Source=:memory:");native.Open();
        string setup="CREATE TABLE t(a,b);CREATE TABLE s(x);CREATE TABLE log(a,b,c);CREATE VIEW v AS SELECT * FROM t;"+
            "CREATE TRIGGER vu INSTEAD OF UPDATE ON v BEGIN INSERT INTO log VALUES(old.a,new.a,new.b);END;INSERT INTO s VALUES(2),(3)";
        Execute(native,setup);db.Execute(setup);
        foreach(string sql in new[]{"UPDATE v SET a=sum(s.x),b=7 FROM s","INSERT INTO t VALUES(10,20),(30,40)","UPDATE v SET a=sum(s.x),b=8 FROM s"})
        {
            Execute(native,sql);db.Execute(sql);
            foreach(string query in new[]{"SELECT * FROM log ORDER BY rowid","SELECT changes(),total_changes(),last_insert_rowid()"})
                Compare.Rows(Query(native,query),db.Query(query).Select(r=>r.Select(CellValue).ToArray()).ToArray(),"ordered");
        }
    }

    private static void Execute(NativeConnection db,string sql){using var command=db.CreateCommand();command.CommandText=sql;command.ExecuteNonQuery();}
    private static Cell[][] Query(NativeConnection db,string sql)
    {
        using var command=db.CreateCommand();command.CommandText=sql;using var reader=command.ExecuteReader();var rows=new List<Cell[]>();
        while(reader.Read())rows.Add(Enumerable.Range(0,reader.FieldCount).Select(i=>Cell.From(reader.GetValue(i))).ToArray());return rows.ToArray();
    }
    private static Cell CellValue(SqlValue value)=>value.Type switch
    {StorageClass.Null=>Cell.From(null),StorageClass.Integer=>Cell.From(value.Integer),StorageClass.Real=>Cell.From(value.Real),StorageClass.Blob=>Cell.From(value.Bytes.ToArray()),_=>Cell.From(value.GetText())};
}
